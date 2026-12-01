using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Ikeya.Entities
{
    // Another player's cube. Its position comes from the server,
    // and it glides toward the latest one so movement looks smooth between updates.
    internal class RemotePlayer
    {
        // Higher = catches up faster, lower = smoother
        private const float SmoothingSpeed = 15f;

        private Vector2 _targetPosition;

        public int Id { get; }
        public Vector2 Position { get; private set; }
        public Color Color { get; }

        public RemotePlayer(int id, Vector2 position, Color color)
        {
            Id = id;
            Position = position;
            _targetPosition = position;
            Color = color;
        }

        public void SetTargetPosition(Vector2 position)
        {
            _targetPosition = position;
        }

        public void Update(GameTime gameTime)
        {
            float deltaTime = (float)gameTime.ElapsedGameTime.TotalSeconds;
            float t = 1f - MathF.Exp(-SmoothingSpeed * deltaTime);
            Position = Vector2.Lerp(Position, _targetPosition, t);
        }

        public void Draw(SpriteBatch spriteBatch, Texture2D texture)
        {
            spriteBatch.Draw(
                texture,
                new Rectangle((int)Position.X, (int)Position.Y, Player.Size, Player.Size),
                Color);
        }
    }
}
