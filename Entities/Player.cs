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

        public Player(Vector2 startingPosition, Color color)
        {
            Position = startingPosition;
            Color = color;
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
        }

        public void Update(GameTime gameTime, Room room)
        {
            float deltaTime = (float)gameTime.ElapsedGameTime.TotalSeconds;
            KeyboardState keyboardState = Keyboard.GetState();

            Vector2 movement = Vector2.Zero;

            if (keyboardState.IsKeyDown(Keys.W) ||
                keyboardState.IsKeyDown(Keys.Up))
            {
                movement.Y -= 1;
            }

            if (keyboardState.IsKeyDown(Keys.S) ||
                keyboardState.IsKeyDown(Keys.Down))
            {
                movement.Y += 1;
            }

            if (keyboardState.IsKeyDown(Keys.A) ||
                keyboardState.IsKeyDown(Keys.Left))
            {
                movement.X -= 1;
            }

            if (keyboardState.IsKeyDown(Keys.D) ||
                keyboardState.IsKeyDown(Keys.Right))
            {
                movement.X += 1;
            }

            if (movement == Vector2.Zero || deltaTime <= 0f)
            {
                Velocity = Vector2.Zero;
                return;
            }

            movement.Normalize();

            Vector2 before = Position;
            Move(movement * Speed * deltaTime, room);
            Velocity = (Position - before) / deltaTime;
        }

        // Moves one axis at a time so the cube slides along walls instead of sticking to them.
        // Big moves (a laggy frame) are split into small steps so the cube can't skip through a wall.
        private void Move(Vector2 delta, Room room)
        {
            const float maxStep = Room.TileSize / 4f;
            int steps = Math.Max(1, (int)MathF.Ceiling(Math.Max(Math.Abs(delta.X), Math.Abs(delta.Y)) / maxStep));
            Vector2 step = delta / steps;

            Vector2 position = Position;
            for (int i = 0; i < steps; i++)
            {
                position.X = MoveAxis(position, step.X, isX: true, room);
                position.Y = MoveAxis(position, step.Y, isX: false, room);
            }

            Position = position;
        }

        // Returns the new X (or Y). On a hit, the cube is placed flush against the tile it ran into.
        private static float MoveAxis(Vector2 position, float amount, bool isX, Room room)
        {
            if (amount == 0f)
                return isX ? position.X : position.Y;

            Vector2 moved = position + (isX ? new Vector2(amount, 0f) : new Vector2(0f, amount));
            float value = isX ? moved.X : moved.Y;

            if (!room.Collides(moved, Size))
                return value;

            if (amount > 0f)
            {
                // Moving right/down: stop at the left/top edge of the tile we hit
                float edge = MathF.Floor((value + Size) / Room.TileSize) * Room.TileSize;
                return edge - Size;
            }

            // Moving left/up: stop at the right/bottom edge of the tile we hit
            return (MathF.Floor(value / Room.TileSize) + 1) * Room.TileSize;
        }

        public void Draw(SpriteBatch spriteBatch, Texture2D texture)
        {
            spriteBatch.Draw(
                texture,
                new Rectangle((int)Position.X, (int)Position.Y, Size, Size),
                Color);
        }
    }
}
