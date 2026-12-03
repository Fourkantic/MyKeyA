using System;
using System.Collections.Generic;
using MyKeyA.World;
using Microsoft.Xna.Framework;

namespace MyKeyA.Combat
{
    // Decides where a wave's enemies appear (a pattern, or random tiles) and which enemies they are
    internal static class SpawnPlanner
    {
        // Enemies don't appear right on top of a player when there's room elsewhere
        private const float MinDistanceFromPlayer = Room.TileSize * 3f;

        public static List<(Point Tile, EnemyType Type)> PlanWave(
            Room room, int zone, IReadOnlyList<Vector2> playerCenters, FloorData floor, CombatData data, Random rng)
        {
            var wave = new List<(Point, EnemyType)>();

            List<Point> zoneTiles = room.GetZoneTiles(zone, walkableOnly: true);
            if (zoneTiles.Count == 0)
                return wave;

            List<Point> candidates = zoneTiles.FindAll(t => IsFarFromPlayers(TileCenter(t), playerCenters));
            if (candidates.Count == 0)
                candidates = zoneTiles;

            SpawnPattern pattern = PickLayout(data, rng);
            List<Point> spots = pattern != null ? TryPattern(pattern, zoneTiles, candidates) : null;
            spots ??= PlaceRandomly(candidates, floor.EnemiesPerWave, rng);

            foreach (Point spot in spots)
                wave.Add((spot, RollEnemy(floor, data, rng)));

            return wave;
        }

        private static bool IsFarFromPlayers(Vector2 point, IReadOnlyList<Vector2> playerCenters)
        {
            foreach (Vector2 center in playerCenters)
            {
                if (Vector2.Distance(point, center) < MinDistanceFromPlayer)
                    return false;
            }

            return true;
        }

        public static Vector2 TileCenter(Point tile) =>
            new Vector2((tile.X + 0.5f) * Room.TileSize, (tile.Y + 0.5f) * Room.TileSize);

        // A pattern, or null for random placement
        private static SpawnPattern PickLayout(CombatData data, Random rng)
        {
            int total = data.RandomPlacementWeight;
            foreach (SpawnPattern pattern in data.Patterns)
                total += pattern.Weight;

            if (total <= 0)
                return null;

            int roll = rng.Next(total);
            foreach (SpawnPattern pattern in data.Patterns)
            {
                if (roll < pattern.Weight)
                    return pattern;
                roll -= pattern.Weight;
            }

            return null;
        }

        // Stretches the pattern over the zone's bounding box and snaps each point to the nearest free tile.
        // Returns null if the zone doesn't have enough free tiles for it.
        private static List<Point> TryPattern(SpawnPattern pattern, List<Point> zoneTiles, List<Point> candidates)
        {
            if (candidates.Count < pattern.Points.Count)
                return null;

            int left = int.MaxValue, top = int.MaxValue, right = int.MinValue, bottom = int.MinValue;
            foreach (Point tile in zoneTiles)
            {
                left = Math.Min(left, tile.X);
                top = Math.Min(top, tile.Y);
                right = Math.Max(right, tile.X);
                bottom = Math.Max(bottom, tile.Y);
            }

            var free = new List<Point>(candidates);
            var spots = new List<Point>();

            foreach (float[] point in pattern.Points)
            {
                var target = new Vector2(left + point[0] * (right - left), top + point[1] * (bottom - top));

                int best = 0;
                float bestDistance = float.MaxValue;
                for (int i = 0; i < free.Count; i++)
                {
                    float distance = Vector2.DistanceSquared(new Vector2(free[i].X, free[i].Y), target);
                    if (distance < bestDistance)
                    {
                        bestDistance = distance;
                        best = i;
                    }
                }

                spots.Add(free[best]);
                free.RemoveAt(best);
            }

            return spots;
        }

        private static List<Point> PlaceRandomly(List<Point> candidates, CountRange count, Random rng)
        {
            int wanted = Math.Min(rng.Next(count.Min, count.Max + 1), candidates.Count);
            var free = new List<Point>(candidates);
            var spots = new List<Point>();

            for (int i = 0; i < wanted; i++)
            {
                int index = rng.Next(free.Count);
                spots.Add(free[index]);
                free.RemoveAt(index);
            }

            return spots;
        }

        private static EnemyType RollEnemy(FloorData floor, CombatData data, Random rng)
        {
            int total = 0;
            foreach (PoolEntry entry in floor.EnemyPool)
                total += entry.Weight;

            int roll = rng.Next(total);
            foreach (PoolEntry entry in floor.EnemyPool)
            {
                if (roll < entry.Weight)
                    return data.GetEnemy(entry.Enemy);
                roll -= entry.Weight;
            }

            return data.GetEnemy(floor.EnemyPool[0].Enemy);
        }
    }
}
