using System;
using Microsoft.Xna.Framework;

namespace Ikeya.World
{
    // Decides which part of the room is on screen. The view is the same 1920x1080 virtual screen the
    // menus use, so every player sees the same amount of the world regardless of monitor size.
    internal sealed class Camera
    {
        public static readonly Vector2 ViewSize = new Vector2(1920, 1080);

        // Top-left corner of the view, in world pixels
        public Vector2 Position { get; set; }

        // Pixel-snapped so tiles don't shimmer while moving
        private Vector2 SnappedPosition => new Vector2(MathF.Round(Position.X), MathF.Round(Position.Y));

        public Matrix Transform => Matrix.CreateTranslation(-SnappedPosition.X, -SnappedPosition.Y, 0f);

        public Rectangle VisibleArea => new Rectangle(
            (int)SnappedPosition.X, (int)SnappedPosition.Y, (int)ViewSize.X, (int)ViewSize.Y);

        // Centers on a point but never shows past the room's edge.
        // Rooms smaller than the screen are centered instead.
        public void CenterOn(Vector2 worldPoint, Vector2 roomSize)
        {
            Vector2 target = worldPoint - ViewSize / 2f;
            Position = new Vector2(
                ClampAxis(target.X, roomSize.X, ViewSize.X),
                ClampAxis(target.Y, roomSize.Y, ViewSize.Y));
        }

        // Converts a point on the virtual screen (e.g. the mouse) to a world position
        public Vector2 ScreenToWorld(Vector2 screenPoint) => screenPoint + SnappedPosition;

        private static float ClampAxis(float value, float roomSize, float viewSize)
        {
            if (roomSize <= viewSize)
                return (roomSize - viewSize) / 2f;

            return Math.Clamp(value, 0f, roomSize - viewSize);
        }
    }
}
