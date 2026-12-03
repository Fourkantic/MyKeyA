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

        // Combat zones are numbered 1..MaxZones; 0 means "not in a zone"
        public const int MaxZones = 9;

        private TileType[,] _tiles; // [x, y]

        // Invisible combat zone layer, same size as _tiles. Painted in the editor's Zones mode.
        private byte[,] _zones;

        private readonly Dictionary<int, ZoneSettings> _zoneSettings = new();

        // Walkable tiles currently blocked by furniture because a combat zone is sealed.
        // Not part of the saved room.
        private readonly HashSet<Point> _barriers = new();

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
            _zones = new byte[Width, Height];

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
        public bool IsSolid(int x, int y) =>
            !InBounds(x, y) || _tiles[x, y].Solid || (_barriers.Count > 0 && _barriers.Contains(new Point(x, y)));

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
            var resizedZones = new byte[width, height];
            for (int x = 0; x < width; x++)
            {
                for (int y = 0; y < height; y++)
                {
                    resized[x, y] = InBounds(x, y) ? _tiles[x, y] : TileSet.Default;
                    resizedZones[x, y] = InBounds(x, y) ? _zones[x, y] : (byte)0;
                }
            }

            _tiles = resized;
            _zones = resizedZones;
        }

        // Used by the editor's undo
        public TileType[,] CloneTiles() => (TileType[,])_tiles.Clone();
        public byte[,] CloneZones() => (byte[,])_zones.Clone();

        // Both come from the same snapshot, so they always have the same size
        public void Restore(TileType[,] tiles, byte[,] zones)
        {
            _tiles = (TileType[,])tiles.Clone();
            _zones = (byte[,])zones.Clone();
        }

        // --- Combat zones --- //

        public int GetZone(int x, int y) => InBounds(x, y) ? _zones[x, y] : 0;

        public void SetZone(int x, int y, int zone)
        {
            if (InBounds(x, y) && zone >= 0 && zone <= MaxZones)
                _zones[x, y] = (byte)zone;
        }

        // Zone numbers that have at least one tile, lowest first
        public List<int> GetUsedZones()
        {
            var used = new SortedSet<int>();
            for (int x = 0; x < Width; x++)
                for (int y = 0; y < Height; y++)
                    if (_zones[x, y] != 0)
                        used.Add(_zones[x, y]);

            return new List<int>(used);
        }

        public List<Point> GetZoneTiles(int zone, bool walkableOnly)
        {
            return GetTilesWhere((x, y) => _zones[x, y] == zone && (!walkableOnly || !_tiles[x, y].Solid));
        }

        // Settings for a zone, created with defaults the first time it's asked for
        public ZoneSettings GetZoneSettings(int zone)
        {
            if (!_zoneSettings.TryGetValue(zone, out ZoneSettings settings))
            {
                settings = new ZoneSettings { Id = zone };
                _zoneSettings[zone] = settings;
            }

            return settings;
        }

        // True if a square at this position (top-left, in pixels) is completely inside the zone
        public bool IsInsideZone(Vector2 position, float size, int zone)
        {
            float right = position.X + size - 0.001f;
            float bottom = position.Y + size - 0.001f;

            return ZoneAt(position.X, position.Y) == zone && ZoneAt(right, position.Y) == zone &&
                   ZoneAt(position.X, bottom) == zone && ZoneAt(right, bottom) == zone;
        }

        private int ZoneAt(float pixelX, float pixelY) =>
            GetZone((int)MathF.Floor(pixelX / TileSize), (int)MathF.Floor(pixelY / TileSize));

        // Walkable tiles just outside the zone (touching it on a side). Filling these seals the zone.
        public List<Point> GetZoneOpenings(int zone)
        {
            var openings = new HashSet<Point>();
            Point[] sides = { new Point(1, 0), new Point(-1, 0), new Point(0, 1), new Point(0, -1) };

            foreach (Point tile in GetZoneTiles(zone, walkableOnly: false))
            {
                foreach (Point side in sides)
                {
                    Point next = tile + side;
                    if (InBounds(next.X, next.Y) && _zones[next.X, next.Y] != zone && !_tiles[next.X, next.Y].Solid)
                        openings.Add(next);
                }
            }

            return new List<Point>(openings);
        }

        // --- Barriers (sealed zone openings) --- //

        public void SetBarriers(IEnumerable<Point> tiles)
        {
            _barriers.Clear();
            _barriers.UnionWith(tiles);
        }

        public void ClearBarriers() => _barriers.Clear();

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

        // Moves a square (top-left position) by delta and returns where it ends up.
        // One axis at a time so it slides along walls instead of sticking to them.
        // Big moves (a laggy frame) are split into small steps so it can't skip through a wall.
        public Vector2 MoveBox(Vector2 position, Vector2 delta, float size)
        {
            const float maxStep = TileSize / 4f;
            int steps = Math.Max(1, (int)MathF.Ceiling(Math.Max(Math.Abs(delta.X), Math.Abs(delta.Y)) / maxStep));
            Vector2 step = delta / steps;

            for (int i = 0; i < steps; i++)
            {
                position.X = MoveAxis(position, step.X, isX: true, size);
                position.Y = MoveAxis(position, step.Y, isX: false, size);
            }

            return position;
        }

        // Returns the new X (or Y). On a hit, the square is placed flush against the tile it ran into.
        private float MoveAxis(Vector2 position, float amount, bool isX, float size)
        {
            if (amount == 0f)
                return isX ? position.X : position.Y;

            Vector2 moved = position + (isX ? new Vector2(amount, 0f) : new Vector2(0f, amount));
            float value = isX ? moved.X : moved.Y;

            if (!Collides(moved, size))
                return value;

            if (amount > 0f)
            {
                // Moving right/down: stop at the left/top edge of the tile we hit
                float edge = MathF.Floor((value + size) / TileSize) * TileSize;
                return edge - size;
            }

            // Moving left/up: stop at the right/bottom edge of the tile we hit
            return (MathF.Floor(value / TileSize) + 1) * TileSize;
        }

        // --- Spawns --- //

        // Player spawn tiles in reading order (left to right, top to bottom)
        public List<Point> GetSpawnTiles() => GetTilesWhere((x, y) => _tiles[x, y].Spawn);

        // Tiles in reading order that match
        private List<Point> GetTilesWhere(Func<int, int, bool> match)
        {
            var tiles = new List<Point>();

            for (int y = 0; y < Height; y++)
                for (int x = 0; x < Width; x++)
                    if (match(x, y))
                        tiles.Add(new Point(x, y));

            return tiles;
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
                    TileType tile = _barriers.Contains(new Point(x, y)) ? TileSet.BarrierTile : _tiles[x, y];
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

        // Zone layer as text rows: '.' = no zone, '1'..'9' = zone number. Null when the room has no zones.
        public string[] ZoneRowsOrNull()
        {
            if (GetUsedZones().Count == 0)
                return null;

            var rows = new string[Height];
            var sb = new StringBuilder(Width);

            for (int y = 0; y < Height; y++)
            {
                sb.Clear();
                for (int x = 0; x < Width; x++)
                    sb.Append(_zones[x, y] == 0 ? '.' : (char)('0' + _zones[x, y]));
                rows[y] = sb.ToString();
            }

            return rows;
        }

        // Saved settings only for zones that still have tiles
        public List<ZoneSettings> GetSavedZoneSettings()
        {
            var list = new List<ZoneSettings>();
            foreach (int zone in GetUsedZones())
                list.Add(GetZoneSettings(zone));

            return list;
        }

        // Reads what ZoneRowsOrNull / GetSavedZoneSettings wrote. Anything unexpected is ignored.
        public void LoadZones(IReadOnlyList<string> rows, IEnumerable<ZoneSettings> settings)
        {
            if (rows != null)
            {
                for (int y = 0; y < rows.Count && y < Height; y++)
                {
                    string row = rows[y] ?? "";
                    for (int x = 0; x < row.Length && x < Width; x++)
                    {
                        char c = row[x];
                        _zones[x, y] = c >= '1' && c <= (char)('0' + MaxZones) ? (byte)(c - '0') : (byte)0;
                    }
                }
            }

            if (settings != null)
            {
                foreach (ZoneSettings saved in settings)
                {
                    if (saved == null || saved.Id < 1 || saved.Id > MaxZones)
                        continue;

                    GetZoneSettings(saved.Id).Waves = Math.Clamp(saved.Waves, 1, ZoneSettings.MaxWaves);
                }
            }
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
