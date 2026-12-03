using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace MyKeyA.Entities
{
    // Another player's cube. The server sends its position and velocity; between updates we
    // predict where it is now (position + velocity * time since the update), so it doesn't lag behind.
    internal class RemotePlayer
    {
        // How far ahead we're willing to guess. Longer = less lag after hiccups, but bigger overshoot when they stop.
        private const float MaxPredictionSeconds = 0.15f;

        // How quickly the drawn cube catches up to the predicted spot (higher = snappier)
        private const float CorrectionSpeed = 30f;

        // Further away than this (teleport, long freeze) we jump instead of gliding
        private const float SnapDistance = 160f;

        private Vector2 _reportedPosition;
        private Vector2 _reportedVelocity;
        private float _secondsSinceReport;
        private ushort _lastSequence;

        public int Id { get; }
        public Vector2 Position { get; private set; }
        public Vector2 Center => Position + new Vector2(Player.Size / 2f);
        public Color Color { get; }

        public RemotePlayer(int id, ushort sequence, Vector2 position, Vector2 velocity, Color color)
        {
            Id = id;
            Color = color;
            Position = position;
            _reportedPosition = position;
            _reportedVelocity = velocity;
            _lastSequence = sequence;
        }

        // Ignores repeats of an update we already have (the server re-sends everyone when anyone moves)
        public void ApplyUpdate(ushort sequence, Vector2 position, Vector2 velocity)
        {
            if (!IsNewer(sequence, _lastSequence))
                return;

            _lastSequence = sequence;
            _reportedPosition = position;
            _reportedVelocity = velocity;
            _secondsSinceReport = 0f;
        }

        public void Update(GameTime gameTime)
        {
            float deltaTime = (float)gameTime.ElapsedGameTime.TotalSeconds;
            _secondsSinceReport += deltaTime;

            Vector2 predicted = _reportedPosition +
                _reportedVelocity * MathF.Min(_secondsSinceReport, MaxPredictionSeconds);

            if (Vector2.Distance(Position, predicted) > SnapDistance)
            {
                Position = predicted;
                return;
            }

            float t = 1f - MathF.Exp(-CorrectionSpeed * deltaTime);
            Position = Vector2.Lerp(Position, predicted, t);
        }

        // isDead: reported by that player's own game (CombatSync)
        public void Draw(SpriteBatch spriteBatch, Texture2D texture, bool isDead)
        {
            Color color = isDead ? Player.DeadTint(Color) : Color;

            spriteBatch.Draw(
                texture,
                new Rectangle((int)MathF.Round(Position.X), (int)MathF.Round(Position.Y), Player.Size, Player.Size),
                color);
        }

        // Sequence numbers wrap around at 65535, so compare by the shorter distance
        private static bool IsNewer(ushort sequence, ushort last)
        {
            return sequence != last && (ushort)(sequence - last) < 32768;
        }
    }
}
