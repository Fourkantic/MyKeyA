using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using MyKeyA.World;
using Microsoft.Xna.Framework;

namespace MyKeyA.Combat
{
    // One kind of enemy, from Data/enemies.json
    internal sealed class EnemyType
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Color { get; set; }
        public int Size { get; set; } = 36;      // pixels, kept smaller than a tile
        public float Speed { get; set; } = 120f; // pixels per second
        public int Health { get; set; } = 3;
        public int ContactDamage { get; set; } = 10; // damage when it touches a player

        [JsonIgnore]
        public Color DrawColor { get; set; }
    }

    internal sealed class PoolEntry
    {
        public string Enemy { get; set; }
        public int Weight { get; set; } = 1;
    }

    internal sealed class CountRange
    {
        public int Min { get; set; } = 3;
        public int Max { get; set; } = 5;
    }

    // One floor's enemy setup, from Data/floors.json
    internal sealed class FloorData
    {
        public string Id { get; set; }
        public string Name { get; set; }

        // How many enemies a randomly placed wave has (patterns have their own count)
        public CountRange EnemiesPerWave { get; set; } = new();

        // Which enemies can appear on this floor, and how often (higher weight = more common)
        public List<PoolEntry> EnemyPool { get; set; } = new();
    }

    // A formation, from Data/spawnpatterns.json. Each point is [x, y] from 0 to 1 across the
    // zone's bounding box: [0, 0] = top left corner, [0.5, 0.5] = middle.
    internal sealed class SpawnPattern
    {
        public string Id { get; set; }
        public int Weight { get; set; } = 1;
        public List<float[]> Points { get; set; } = new();
    }

    // All the data files combat needs, loaded once at startup
    internal sealed class CombatData
    {
        private sealed class EnemiesFile { public List<EnemyType> Enemies { get; set; } = new(); }
        private sealed class FloorsFile { public List<FloorData> Floors { get; set; } = new(); }

        private sealed class PatternsFile
        {
            // Weight of "no pattern, place them randomly" when a wave picks its layout
            public int RandomWeight { get; set; } = 1;
            public List<SpawnPattern> Patterns { get; set; } = new();
        }

        private readonly Dictionary<string, EnemyType> _enemies = new(StringComparer.OrdinalIgnoreCase);

        public IReadOnlyList<FloorData> Floors { get; private set; }
        public IReadOnlyList<SpawnPattern> Patterns { get; private set; }
        public int RandomPlacementWeight { get; private set; }

        public EnemyType GetEnemy(string id) => _enemies[id];

        public bool TryGetEnemy(string id, out EnemyType type)
        {
            type = null;
            return id != null && _enemies.TryGetValue(id, out type);
        }

        public static CombatData Load()
        {
            var data = new CombatData();

            foreach (EnemyType enemy in Read<EnemiesFile>("enemies.json").Enemies)
            {
                if (string.IsNullOrWhiteSpace(enemy.Id) || data._enemies.ContainsKey(enemy.Id))
                    throw new InvalidDataException($"Every enemy in enemies.json needs a unique Id ('{enemy.Id}').");

                enemy.Name ??= enemy.Id;
                enemy.Size = Math.Clamp(enemy.Size, 8, Room.TileSize - 4);
                enemy.Speed = Math.Max(0f, enemy.Speed);
                enemy.Health = Math.Max(1, enemy.Health);
                enemy.ContactDamage = Math.Max(0, enemy.ContactDamage);
                enemy.DrawColor = ColorParser.Parse(enemy.Color, Microsoft.Xna.Framework.Color.Red);
                data._enemies[enemy.Id] = enemy;
            }

            List<FloorData> floors = Read<FloorsFile>("floors.json").Floors;
            if (floors.Count == 0)
                throw new InvalidDataException("floors.json doesn't define any floors.");

            foreach (FloorData floor in floors)
            {
                floor.EnemyPool.RemoveAll(e => e.Weight <= 0);
                if (floor.EnemyPool.Count == 0)
                    throw new InvalidDataException($"Floor '{floor.Id}' in floors.json has an empty EnemyPool.");

                foreach (PoolEntry entry in floor.EnemyPool)
                {
                    if (entry.Enemy == null || !data._enemies.ContainsKey(entry.Enemy))
                        throw new InvalidDataException($"Floor '{floor.Id}' uses enemy '{entry.Enemy}', which isn't in enemies.json.");
                }

                floor.EnemiesPerWave ??= new CountRange();
                floor.EnemiesPerWave.Min = Math.Max(1, floor.EnemiesPerWave.Min);
                floor.EnemiesPerWave.Max = Math.Max(floor.EnemiesPerWave.Min, floor.EnemiesPerWave.Max);
            }

            PatternsFile patterns = Read<PatternsFile>("spawnpatterns.json");
            foreach (SpawnPattern pattern in patterns.Patterns)
            {
                foreach (float[] point in pattern.Points)
                {
                    if (point == null || point.Length != 2)
                        throw new InvalidDataException($"Spawn pattern '{pattern.Id}' has a point that isn't [x, y].");

                    point[0] = Math.Clamp(point[0], 0f, 1f);
                    point[1] = Math.Clamp(point[1], 0f, 1f);
                }
            }

            patterns.Patterns.RemoveAll(p => p.Weight <= 0 || p.Points.Count == 0);

            data.Floors = floors;
            data.Patterns = patterns.Patterns;
            data.RandomPlacementWeight = Math.Max(0, patterns.RandomWeight);
            return data;
        }

        private static T Read<T>(string fileName)
        {
            string path = Path.Combine(AppContext.BaseDirectory, "Data", fileName);
            return JsonSerializer.Deserialize<T>(File.ReadAllText(path))
                ?? throw new InvalidDataException($"{fileName} is empty.");
        }
    }
}
