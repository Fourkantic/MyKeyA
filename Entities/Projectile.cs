using System;
using MyKeyA.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace MyKeyA.Entities
{
    // A bullet fired by a player. Flies straight until it hits a wall or runs out of range.
    internal sealed class Projectile
    {
        public const int Size = 12;

        // Top left corner, like Player.Position
        public Vector2 Position { get; private set; }
        public Vector2 Velocity { get; }
        public Color Color { get; }
        public int Damage { get; }

        // Another player's bullet, copied from the network: drawn and stopped by walls, but never hits enemies
        // (the shooter's own game decides that)
        public bool IsCosmetic { get; init; }

        public Rectangle Bounds => new Rectangle((int)Position.X, (int)Position.Y, Size, Size);
        public Vector2 Center => Position + new Vector2(Size / 2f);

        // Total flight time in seconds (range = speed * lifetime)
        public float Lifetime { get; }

        // False once it hit a wall or flew its full range; GameManager removes it then
        public bool IsAlive { get; private set; } = true;

        private float _lifetimeLeft;

        public Projectile(Vector2 center, Vector2 velocity, float lifetime, Color color, int damage)
        {
            Damage = damage;
            Position = center - new Vector2(Size / 2f);
            Velocity = velocity;
            Color = color;
            Lifetime = lifetime;
            _lifetimeLeft = lifetime;
        }

        public void Update(float deltaTime, Room room)
        {
            if (!IsAlive)
                return;

            _lifetimeLeft -= deltaTime;
            if (_lifetimeLeft <= 0f)
            {
                IsAlive = false;
                return;
            }

            // Small steps so a fast bullet (or a laggy frame) can't skip through a thin wall
            const float maxStep = Room.TileSize / 8f;
            Vector2 delta = Velocity * deltaTime;
            int steps = Math.Max(1, (int)MathF.Ceiling(delta.Length() / maxStep));
            Vector2 step = delta / steps;

            for (int i = 0; i < steps; i++)
            {
                Position += step;
                if (room.Collides(Position, Size))
                {
                    IsAlive = false;
                    return;
                }
            }
        }

        // Called when it hits an enemy
        public void Kill()
        {
            IsAlive = false;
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
