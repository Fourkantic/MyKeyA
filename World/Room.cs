using System;
using System.Collections.Generic;
using System.Text;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace MyKeyA.World
{
    // A grid of tiles. Saved and loaded by RoomStorage.
    internal sealed class Room
    {
        public const int TileSize = 64;
        public const int MinSize = 3;
        public const int MaxSize = 200;

        private TileType[,] _tiles; // [x, y]

        public string Name { get; set; }
        public TileSet TileSet { get; }
        public int Width => _tiles.GetLength(0);
        public int Height => _tiles.GetLength(1);
        public Vector2 PixelSize => new Vector2(Width * TileSize, Height * TileSize);

        public Room(string name, int width, int height, TileSet tileSet)
        {
            Name = name;
            TileSet = tileSet;
            _tiles = new TileType[
                Math.Clamp(width, MinSize, MaxSize),
                Math.Clamp(height, MinSize, MaxSize)];

            Fill(tileSet.Default);
        }

        // --- Tiles --- //

        public bool InBounds(int x, int y) => x >= 0 && y >= 0 && x < Width && y < Height;

        public TileType GetTile(int x, int y) => InBounds(x, y) ? _tiles[x, y] : null;

        public void SetTile(int x, int y, TileType tile)
        {
            if (InBounds(x, y) && tile != null)
                _tiles[x, y] = tile;
        }

        public void Fill(TileType tile)
        {
            for (int x = 0; x < Width; x++)
                for (int y = 0; y < Height; y++)
                    _tiles[x, y] = tile;
        }

        // Outside the room counts as solid, so nobody can leave it
        public bool IsSolid(int x, int y) => !InBounds(x, y) || _tiles[x, y].Solid;

        public void FillBorder(TileType tile)
        {
            for (int x = 0; x < Width; x++)
            {
                _tiles[x, 0] = tile;
                _tiles[x, Height - 1] = tile;
            }

            for (int y = 0; y < Height; y++)
            {
                _tiles[0, y] = tile;
                _tiles[Width - 1, y] = tile;
            }
        }

        // Keeps existing tiles where they still fit, new space gets the default tile
        public void Resize(int width, int height)
        {
            width = Math.Clamp(width, MinSize, MaxSize);
            height = Math.Clamp(height, MinSize, MaxSize);

            var resized = new TileType[width, height];
            for (int x = 0; x < width; x++)
                for (int y = 0; y < height; y++)
                    resized[x, y] = InBounds(x, y) ? _tiles[x, y] : TileSet.Default;

            _tiles = resized;
        }

        // Used by the editor's undo
        public TileType[,] CloneTiles() => (TileType[,])_tiles.Clone();

        public void RestoreTiles(TileType[,] tiles) => _tiles = (TileType[,])tiles.Clone();

        // --- Collision --- //

        // True if a square at this position (top-left, in pixels) overlaps a solid tile
        public bool Collides(Vector2 position, float size)
        {
            int left = (int)MathF.Floor(position.X / TileSize);
            int right = (int)MathF.Floor((position.X + size - 0.001f) / TileSize);
            int top = (int)MathF.Floor(position.Y / TileSize);
            int bottom = (int)MathF.Floor((position.Y + size - 0.001f) / TileSize);

            for (int x = left; x <= right; x++)
                for (int y = top; y <= bottom; y++)
                    if (IsSolid(x, y))
                        return true;

            return false;
        }

        // --- Spawns --- //

        // Spawn tiles in reading order (left to right, top to bottom)
        public List<Point> GetSpawnTiles()
        {
            var spawns = new List<Point>();

            for (int y = 0; y < Height; y++)
                for (int x = 0; x < Width; x++)
                    if (_tiles[x, y].Spawn)
                        spawns.Add(new Point(x, y));

            return spawns;
        }

        // Top-left position for a square of the given size, centered on this player slot's spawn tile.
        // Players don't collide with each other, so sharing a spawn tile is fine.
        public Vector2 GetSpawnPosition(int slot, float size)
        {
            List<Point> spawns = GetSpawnTiles();

            Vector2 center = spawns.Count > 0
                ? new Vector2(
                    (spawns[slot % spawns.Count].X + 0.5f) * TileSize,
                    (spawns[slot % spawns.Count].Y + 0.5f) * TileSize)
                : PixelSize / 2f;

            return center - new Vector2(size / 2f);
        }

        // --- Drawing --- //

        public void Draw(SpriteBatch spriteBatch, Texture2D pixel, Rectangle visibleArea, bool showSpawns)
        {
            int left = Math.Max(0, visibleArea.Left / TileSize);
            int top = Math.Max(0, visibleArea.Top / TileSize);
            int right = Math.Min(Width - 1, visibleArea.Right / TileSize);
            int bottom = Math.Min(Height - 1, visibleArea.Bottom / TileSize);

            for (int x = left; x <= right; x++)
            {
                for (int y = top; y <= bottom; y++)
                {
                    TileType tile = _tiles[x, y];
                    var rect = new Rectangle(x * TileSize, y * TileSize, TileSize, TileSize);

                    // Faint checkerboard on walkable tiles so movement is easy to see
                    Color color = tile.Color;
                    if (!tile.Solid && (x + y) % 2 == 1)
                        color = Color.Lerp(color, Color.Black, 0.04f);

                    spriteBatch.Draw(pixel, rect, color);

                    if (showSpawns && tile.Spawn)
                    {
                        rect.Inflate(-TileSize / 4, -TileSize / 4);
                        spriteBatch.Draw(pixel, rect, new Color(60, 160, 90));
                    }
                }
            }
        }

        // --- Saving --- //

        public string[] ToRows()
        {
            var rows = new string[Height];
            var sb = new StringBuilder(Width);

            for (int y = 0; y < Height; y++)
            {
                sb.Clear();
                for (int x = 0; x < Width; x++)
                    sb.Append(_tiles[x, y].Symbol);
                rows[y] = sb.ToString();
            }

            return rows;
        }

        // Unknown symbols and short rows become the default tile
        public static Room FromRows(string name, IReadOnlyList<string> rows, TileSet tileSet)
        {
            int width = 0;
            foreach (string row in rows)
                width = Math.Max(width, row.Length);

            var room = new Room(name, width, rows.Count, tileSet);

            for (int y = 0; y < rows.Count && y < room.Height; y++)
            {
                for (int x = 0; x < rows[y].Length && x < room.Width; x++)
                {
                    TileType tile = tileSet.Get(rows[y][x]);
                    if (tile == null)
                        System.Diagnostics.Debug.WriteLine($"[Room] '{name}': unknown symbol '{rows[y][x]}' at {x},{y}, using default tile.");

                    room._tiles[x, y] = tile ?? tileSet.Default;
                }
            }

            return room;
        }
    }
}
