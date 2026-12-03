using MyKeyA.Combat;
using MyKeyA.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace MyKeyA.Entities
{
    // An enemy in a combat zone. Its stats come from an EnemyType (Data/enemies.json).
    // For now every type walks straight toward the player; no pathfinding, so furniture can block it.
    // In multiplayer only the host moves enemies (Update); the other players' copies glide to
    // the positions the host sends (UpdateMirror).
    internal sealed class Enemy
    {
        private const float HitFlashSeconds = 0.1f;

        // Blinks in place before it starts moving and can be hit, so spawns are never a surprise hit
        private const float SpawnSeconds = 0.6f;

        // Mirror copies: how fast the drawn enemy catches up to the host's position, and when to jump instead
        private const float MirrorCorrectionSpeed = 15f;
        private const float MirrorSnapDistance = 200f;

        // Same on every player's machine, picked by the host
        public ushort Id { get; }

        public EnemyType Type { get; }
        public int Size => Type.Size;

        // Top left corner, like Player.Position
        public Vector2 Position { get; private set; }
        public Vector2 Center => Position + new Vector2(Size / 2f);
        public Rectangle Bounds => new Rectangle((int)Position.X, (int)Position.Y, Size, Size);

        public int Health { get; private set; }
        public bool IsAlive => Health > 0;
        public bool IsSpawning => _spawnTimer > 0f;

        private float _hitFlash;
        private float _spawnTimer = SpawnSeconds;
        private Vector2 _mirrorTarget;

        public Enemy(ushort id, EnemyType type, Vector2 center)
        {
            Id = id;
            Type = type;
            Health = type.Health;
            Position = center - new Vector2(type.Size / 2f);
            _mirrorTarget = Position;
        }

        // Mirror copies only: the host's latest position and health for this enemy.
        // Health only goes down, so a slightly old message can't undo a hit we already counted.
        public void ApplyHostState(Vector2 position, int health)
        {
            _mirrorTarget = position;
            Health = System.Math.Min(Health, health);
        }

        // Mirror copies only: blink while spawning, then glide toward the host's position
        public void UpdateMirror(float deltaTime)
        {
            TickTimers(deltaTime);

            if (Vector2.DistanceSquared(Position, _mirrorTarget) > MirrorSnapDistance * MirrorSnapDistance)
            {
                Position = _mirrorTarget;
                return;
            }

            float t = 1f - System.MathF.Exp(-MirrorCorrectionSpeed * deltaTime);
            Position = Vector2.Lerp(Position, _mirrorTarget, t);
        }

        // Walks toward target (a world point), stopping once it touches a square of targetSize there
        public void Update(float deltaTime, Room room, Vector2 target, float targetSize)
        {
            bool wasSpawning = IsSpawning;
            TickTimers(deltaTime);
            if (wasSpawning)
                return;

            Vector2 toTarget = target - Center;
            float touchDistance = (Size + targetSize) / 2f;

            if (toTarget.LengthSquared() <= touchDistance * touchDistance)
                return;

            toTarget.Normalize();
            Position = room.MoveBox(Position, toTarget * Type.Speed * deltaTime, Size);
        }

        private void TickTimers(float deltaTime)
        {
            if (_spawnTimer > 0f)
                _spawnTimer -= deltaTime;

            if (_hitFlash > 0f)
                _hitFlash -= deltaTime;
        }

        // Small pushes (used to keep enemies from stacking), still blocked by walls
        public void Nudge(Vector2 delta, Room room)
        {
            Position = room.MoveBox(Position, delta, Size);
        }

        public void TakeDamage(int amount)
        {
            Health -= amount;
            _hitFlash = HitFlashSeconds;
        }

        public void Draw(SpriteBatch spriteBatch, Texture2D texture)
        {
            if (IsSpawning)
            {
                // Faint blinking outline of where it will appear
                bool blinkOn = (int)(_spawnTimer * 10f) % 2 == 0;
                spriteBatch.Draw(texture, Bounds, Type.DrawColor * (blinkOn ? 0.45f : 0.2f));
                return;
            }

            spriteBatch.Draw(texture, Bounds, _hitFlash > 0f ? Color.White : Type.DrawColor);

            // Small health bar above, only once it has been hurt
            if (Health < Type.Health)
            {
                var back = new Rectangle((int)Position.X, (int)Position.Y - 10, Size, 5);
                var fill = new Rectangle(back.X, back.Y, Size * Health / Type.Health, back.Height);
                spriteBatch.Draw(texture, back, Color.Black * 0.6f);
                spriteBatch.Draw(texture, fill, new Color(230, 70, 70));
            }
        }
    }
}
