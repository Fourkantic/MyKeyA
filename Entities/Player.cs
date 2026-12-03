using System;
using MyKeyA.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace MyKeyA.Entities
{
    // The cube controlled by this PC's keyboard
    internal class Player
    {
        public const int Size = 32;

        public Vector2 Position { get; private set; }

        // How far the cube actually moved per second last frame (zero when blocked by a wall).
        // Sent to the other players so they can predict where it's going.
        public Vector2 Velocity { get; private set; }

        public Color Color { get; }

        public float Speed { get; set; } = 250f;

        // Shooting stats. Plain numbers for now; weapons/items can change them later.
        public float FireDelay { get; set; } = 0.3f;          // seconds between shots
        public float ProjectileSpeed { get; set; } = 650f;    // pixels per second
        public float ProjectileRange { get; set; } = 700f;    // pixels before the bullet disappears
        public int ProjectileDamage { get; set; } = 1;

        public Vector2 Center => Position + new Vector2(Size / 2f);
        public Rectangle Bounds => new Rectangle((int)Position.X, (int)Position.Y, Size, Size);

        // Health. Plain numbers for now; characters/items can change them later.
        public int MaxHealth { get; set; } = 100;
        public int Health { get; private set; }
        public bool IsDead => Health <= 0;

        // After a hit the player can't be hurt again for a moment (and blinks)
        public float InvulnerabilitySeconds { get; set; } = 1f;
        public bool IsInvulnerable => _invulnerableTimer > 0f;

        // Knockback: a short shove away from whatever hit us, fading out quickly
        private const float KnockbackSpeed = 520f;        // pixels per second right after the hit
        private const float KnockbackFade = 3000f;        // pixels per second lost every second

        private float _fireCooldown;
        private float _invulnerableTimer;
        private Vector2 _knockback;

        // Arrow-key aiming: the most recently pressed arrow wins when several are held
        private Keys _lastArrowPressed = Keys.None;
        private KeyboardState _previousKeys;

        // Mouse aiming only fires after the button has been seen released, so the click that
        // started the run or pressed "Resume" doesn't shoot
        private bool _mouseFireArmed;

        private static readonly Keys[] ArrowKeys = { Keys.Up, Keys.Down, Keys.Left, Keys.Right };

        public Player(Vector2 startingPosition, Color color)
        {
            Position = startingPosition;
            Color = color;
            Health = MaxHealth;
        }

        // Returns false if the hit was ignored (already dead, or still invulnerable from the last hit).
        // source is where the hit came from, used for the knockback direction.
        public bool TakeDamage(int amount, Vector2 source)
        {
            if (IsDead || IsInvulnerable || amount <= 0)
                return false;

            Health = Math.Max(0, Health - amount);
            _invulnerableTimer = InvulnerabilitySeconds;

            Vector2 away = Center - source;
            away = away.LengthSquared() > 0.01f ? Vector2.Normalize(away) : Vector2.UnitY;
            _knockback = IsDead ? Vector2.Zero : away * KnockbackSpeed;

            if (IsDead)
                Velocity = Vector2.Zero;

            return true;
        }

        // Moves the cube straight to a position (spawning, or getting unstuck after a room edit)
        public void SetPosition(Vector2 position)
        {
            Position = position;
            Velocity = Vector2.Zero;
        }

        // Called instead of Update when the player can't move (window unfocused, editor or pause menu open)
        public void Stop()
        {
            Velocity = Vector2.Zero;
            _lastArrowPressed = Keys.None;
            _mouseFireArmed = false;
        }

        // Moves the player and returns a new bullet if one was fired this frame (null otherwise).
        // mouseWorld is the cursor's position in the world, only used with AimMode.Mouse.
        public Projectile Update(GameTime gameTime, Room room, AimMode aimMode, Vector2 mouseWorld, MouseState mouse)
        {
            float deltaTime = (float)gameTime.ElapsedGameTime.TotalSeconds;
            KeyboardState keyboardState = Keyboard.GetState();

            if (_invulnerableTimer > 0f)
                _invulnerableTimer -= deltaTime;

            if (IsDead)
            {
                Velocity = Vector2.Zero;
                _previousKeys = keyboardState;
                return null;
            }

            UpdateMovement(keyboardState, deltaTime, room, arrowsMove: aimMode == AimMode.Mouse);
            Projectile shot = UpdateShooting(keyboardState, deltaTime, aimMode, mouseWorld, mouse);

            _previousKeys = keyboardState;
            return shot;
        }

        // WASD always moves. The arrow keys also move, unless they are used for aiming.
        private void UpdateMovement(KeyboardState keys, float deltaTime, Room room, bool arrowsMove)
        {
            Vector2 movement = Vector2.Zero;

            if (keys.IsKeyDown(Keys.W) || (arrowsMove && keys.IsKeyDown(Keys.Up)))
                movement.Y -= 1;

            if (keys.IsKeyDown(Keys.S) || (arrowsMove && keys.IsKeyDown(Keys.Down)))
                movement.Y += 1;

            if (keys.IsKeyDown(Keys.A) || (arrowsMove && keys.IsKeyDown(Keys.Left)))
                movement.X -= 1;

            if (keys.IsKeyDown(Keys.D) || (arrowsMove && keys.IsKeyDown(Keys.Right)))
                movement.X += 1;

            Vector2 delta = Vector2.Zero;
            if (movement != Vector2.Zero)
                delta += Vector2.Normalize(movement) * Speed * deltaTime;

            // Knockback is added on top of the player's own movement
            if (_knockback != Vector2.Zero)
            {
                delta += _knockback * deltaTime;

                float speed = _knockback.Length() - KnockbackFade * deltaTime;
                _knockback = speed > 0f ? Vector2.Normalize(_knockback) * speed : Vector2.Zero;
            }

            if (delta == Vector2.Zero || deltaTime <= 0f)
            {
                Velocity = Vector2.Zero;
                return;
            }

            Vector2 before = Position;
            Position = room.MoveBox(Position, delta, Size);
            Velocity = (Position - before) / deltaTime;
        }

        // Holding the shoot input keeps firing, once every FireDelay seconds
        private Projectile UpdateShooting(KeyboardState keys, float deltaTime, AimMode aimMode, Vector2 mouseWorld, MouseState mouse)
        {
            if (_fireCooldown > 0f)
                _fireCooldown -= deltaTime;

            Vector2 direction = aimMode == AimMode.ArrowKeys
                ? GetArrowAim(keys)
                : GetMouseAim(mouseWorld, mouse);

            if (direction == Vector2.Zero || _fireCooldown > 0f)
                return null;

            _fireCooldown = FireDelay;

            float lifetime = ProjectileRange / ProjectileSpeed;
            return new Projectile(Center, direction * ProjectileSpeed, lifetime, Color, ProjectileDamage);
        }

        private Vector2 GetArrowAim(KeyboardState keys)
        {
            foreach (Keys arrow in ArrowKeys)
            {
                if (keys.IsKeyDown(arrow) && _previousKeys.IsKeyUp(arrow))
                    _lastArrowPressed = arrow;
            }

            // The newest arrow was let go: fall back to any other arrow still held
            if (_lastArrowPressed == Keys.None || keys.IsKeyUp(_lastArrowPressed))
            {
                _lastArrowPressed = Keys.None;
                foreach (Keys arrow in ArrowKeys)
                {
                    if (keys.IsKeyDown(arrow))
                    {
                        _lastArrowPressed = arrow;
                        break;
                    }
                }
            }

            return _lastArrowPressed switch
            {
                Keys.Up => -Vector2.UnitY,
                Keys.Down => Vector2.UnitY,
                Keys.Left => -Vector2.UnitX,
                Keys.Right => Vector2.UnitX,
                _ => Vector2.Zero,
            };
        }

        private Vector2 GetMouseAim(Vector2 mouseWorld, MouseState mouse)
        {
            if (mouse.LeftButton != ButtonState.Pressed)
            {
                _mouseFireArmed = true;
                return Vector2.Zero;
            }

            if (!_mouseFireArmed)
                return Vector2.Zero;

            Vector2 direction = mouseWorld - Center;

            // Cursor right on top of the player: no sensible direction
            if (direction.LengthSquared() < 1f)
                return Vector2.Zero;

            direction.Normalize();
            return direction;
        }

        // How a dead cube looks (ours and the other players')
        public static Color DeadTint(Color color) => Color.Lerp(color, Color.Black, 0.6f) * 0.5f;

        public void Draw(SpriteBatch spriteBatch, Texture2D texture)
        {
            Color color = Color;

            if (IsDead)
                color = DeadTint(Color);
            else if (IsInvulnerable && (int)(_invulnerableTimer * 12f) % 2 == 0)
                color = Color * 0.35f; // blink while invulnerable

            spriteBatch.Draw(texture, Bounds, color);
        }
    }
}
