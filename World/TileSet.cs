using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Microsoft.Xna.Framework;

namespace MyKeyA.World
{
    // Kind of tile, defined in Data/tiles.json
    internal sealed class TileType
    {
        public char Symbol { get; init; }
        public string Name { get; init; }
        public Color Color { get; init; }

        // Players can't walk through solid tiles
        public bool Solid { get; init; }

        // Players start the run on spawn tiles
        public bool Spawn { get; init; }

        // The tile that seals a combat zone while a fight is on (see TileSet.BarrierTile)
        public bool Barrier { get; init; }
    }

    // All tile types. The FIRST entry in tiles.json is the default tile:
    // new rooms are filled with it and the editor's eraser paints it.
    internal sealed class TileSet
    {
        private sealed class TileData
        {
            public string Symbol { get; set; }
            public string Name { get; set; }
            public string Color { get; set; }
            public bool Solid { get; set; }
            public bool Spawn { get; set; }
            public bool Barrier { get; set; }
        }

        private sealed class TileSetFile
        {
            public List<TileData> Tiles { get; set; } = new();
        }

        private readonly Dictionary<char, TileType> _bySymbol = new();
        private readonly List<TileType> _tiles = new();

        public IReadOnlyList<TileType> Tiles => _tiles;
        public TileType Default => _tiles[0];

        public static TileSet Load()
        {
            string path = Path.Combine(AppContext.BaseDirectory, "Data", "tiles.json");
            TileSetFile file = JsonSerializer.Deserialize<TileSetFile>(File.ReadAllText(path));

            var tileSet = new TileSet();

            foreach (TileData data in file.Tiles)
            {
                if (string.IsNullOrEmpty(data.Symbol) || data.Symbol.Length != 1)
                    throw new InvalidDataException($"Tile '{data.Name}' in tiles.json needs a Symbol of exactly one character.");

                char symbol = data.Symbol[0];
                if (tileSet._bySymbol.ContainsKey(symbol))
                    throw new InvalidDataException($"Symbol '{symbol}' is used by more than one tile in tiles.json.");

                var tile = new TileType
                {
                    Symbol = symbol,
                    Name = data.Name ?? symbol.ToString(),
                    Color = ColorParser.Parse(data.Color, Microsoft.Xna.Framework.Color.Magenta),
                    Solid = data.Solid,
                    Spawn = data.Spawn,
                    Barrier = data.Barrier,
                };

                tileSet._tiles.Add(tile);
                tileSet._bySymbol[symbol] = tile;
            }

            if (tileSet._tiles.Count == 0)
                throw new InvalidDataException("tiles.json doesn't define any tiles.");

            return tileSet;
        }

        public TileType Get(char symbol)
        {
            return _bySymbol.TryGetValue(symbol, out TileType tile) ? tile : null;
        }

        // Looks of the furniture that seals a combat zone: the first "Barrier" tile, or else the first solid one
        public TileType BarrierTile => _tiles.Find(t => t.Barrier) ?? FirstSolid() ?? Default;

        // First tile marked solid, used for the editor's "Walls" button
        public TileType FirstSolid()
        {
            return _tiles.Find(t => t.Solid);
        }
    }
}
