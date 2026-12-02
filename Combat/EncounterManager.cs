using System;
using System.Collections.Generic;
using MyKeyA.Entities;
using MyKeyA.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace MyKeyA.Combat
{
    // Runs the combat zones of the current room:
    //   1. A player steps fully inside a zone that hasn't been cleared
    //   2. Countdown: see-through furniture shows where the zone is about to close
    //   3. Every opening around the zone fills with furniture (sealed), and anyone still
    //      outside is pulled to a free tile inside, so the whole team is in the fight
    //   4. Waves spawn from the floor's enemy pool, one after another
    //   5. When the last wave is dead the furniture disappears and the zone stays cleared
    // Singleplayer only for now; in multiplayer the host will run this and tell the others.
    internal sealed class EncounterManager
    {
        private enum ZoneState { Waiting, CountingDown, Fighting, Cleared }

        private sealed class Zone
        {
            public int Id;
            public ZoneState State;
            public int WavesLeft;
            public List<Point> Openings; // where the furniture appears; previewed during the countdown
        }

        private const float CountdownSeconds = 2.5f;
        private const float WaveDelaySeconds = 1f;

        private readonly CombatData _data;
        private readonly Random _rng = new();
        private readonly List<Enemy> _enemies = new();
        private readonly List<Zone> _zones = new();

        private Room _room;
        private Zone _activeZone;
        private float _nextWaveTimer;
        private float _countdown;

        public EncounterManager(CombatData data)
        {
            _data = data;
        }

        public bool InCombat => _activeZone != null;

        // The floor whose enemy pool is used. Only one floor exists until floor progression is built.
        private FloorData Floor => _data.Floors[0];

        // Forgets all fights and enemies and reads the room's zones again (new run, room change, editor)
        public void Reset(Room room, bool enabled)
        {
            _room?.ClearBarriers();
            _room = room;
            _enemies.Clear();
            _zones.Clear();
            _activeZone = null;

            if (room == null || !enabled)
                return;

            foreach (int id in room.GetUsedZones())
                _zones.Add(new Zone { Id = id, State = ZoneState.Waiting, Openings = room.GetZoneOpenings(id) });
        }

        public void Update(float deltaTime, Player player)
        {
            if (_room == null || player == null)
                return;

            if (_activeZone == null)
            {
                TryStartCountdown(player);
                return;
            }

            if (_activeZone.State == ZoneState.CountingDown)
            {
                _countdown -= deltaTime;
                if (_countdown <= 0f)
                    StartFight(player);
                return;
            }

            foreach (Enemy enemy in _enemies)
                enemy.Update(deltaTime, _room, player.Center, Player.Size);

            SeparateEnemies();
            ApplyContactDamage(player);

            if (_enemies.Count > 0)
                return;

            // Wave beaten
            if (_activeZone.WavesLeft > 0)
            {
                _nextWaveTimer -= deltaTime;
                if (_nextWaveTimer <= 0f)
                    SpawnWave(player);
            }
            else
            {
                EndFight();
            }
        }

        // A bullet hits at most one enemy. Returns true if it hit one (the bullet should disappear).
        public bool TryHit(Projectile projectile)
        {
            foreach (Enemy enemy in _enemies)
            {
                if (enemy.IsAlive && !enemy.IsSpawning && enemy.Bounds.Intersects(projectile.Bounds))
                {
                    enemy.TakeDamage(projectile.Damage);
                    if (!enemy.IsAlive)
                        _enemies.Remove(enemy);
                    return true;
                }
            }

            return false;
        }

        public void Draw(SpriteBatch spriteBatch, Texture2D pixel)
        {
            // Countdown: ghost furniture in every opening, getting more solid as the seal gets close
            if (_activeZone != null && _activeZone.State == ZoneState.CountingDown)
            {
                float progress = 1f - MathHelper.Clamp(_countdown / CountdownSeconds, 0f, 1f);
                float pulse = 0.5f + 0.5f * MathF.Sin(progress * MathHelper.TwoPi * 4f);
                float alpha = MathHelper.Lerp(0.15f, 0.55f, progress) + pulse * 0.1f;
                Color ghost = _room.TileSet.BarrierTile.Color * alpha;

                foreach (Point tile in _activeZone.Openings)
                {
                    var rect = new Rectangle(tile.X * Room.TileSize, tile.Y * Room.TileSize, Room.TileSize, Room.TileSize);
                    rect.Inflate(-4, -4);
                    spriteBatch.Draw(pixel, rect, ghost);
                }
            }

            foreach (Enemy enemy in _enemies)
                enemy.Draw(spriteBatch, pixel);
        }

        // Enemies stop right at the player's edge, so "touching" allows a couple of pixels of gap
        private void ApplyContactDamage(Player player)
        {
            if (player.IsDead)
                return;

            Rectangle playerBounds = player.Bounds;
            foreach (Enemy enemy in _enemies)
            {
                if (enemy.IsSpawning || enemy.Type.ContactDamage <= 0)
                    continue;

                Rectangle reach = enemy.Bounds;
                reach.Inflate(2, 2);

                if (reach.Intersects(playerBounds) && player.TakeDamage(enemy.Type.ContactDamage, enemy.Center))
                    return; // i-frames started, nothing else can hurt this frame
            }
        }

        private void TryStartCountdown(Player player)
        {
            if (player.IsDead)
                return;

            foreach (Zone zone in _zones)
            {
                if (zone.State == ZoneState.Waiting && _room.IsInsideZone(player.Position, Player.Size, zone.Id))
                {
                    _activeZone = zone;
                    zone.State = ZoneState.CountingDown;
                    _countdown = CountdownSeconds;
                    return;
                }
            }
        }

        private void StartFight(Player player)
        {
            Zone zone = _activeZone;
            zone.State = ZoneState.Fighting;
            zone.WavesLeft = Math.Clamp(_room.GetZoneSettings(zone.Id).Waves, 1, ZoneSettings.MaxWaves);

            // Pull in first: a player standing in an opening would otherwise end up stuck in the furniture.
            // In multiplayer this will run for every living player.
            PullInside(player, zone);

            _room.SetBarriers(zone.Openings);
            SpawnWave(player);
        }

        // Moves a player who isn't fully inside the zone to the nearest free zone tile
        private void PullInside(Player player, Zone zone)
        {
            if (_room.IsInsideZone(player.Position, Player.Size, zone.Id))
                return;

            List<Point> free = _room.GetZoneTiles(zone.Id, walkableOnly: true);
            if (free.Count == 0)
                return;

            Point best = free[0];
            float bestDistance = float.MaxValue;
            foreach (Point tile in free)
            {
                float distance = Vector2.DistanceSquared(SpawnPlanner.TileCenter(tile), player.Center);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = tile;
                }
            }

            player.SetPosition(SpawnPlanner.TileCenter(best) - new Vector2(Player.Size / 2f));
        }

        private void SpawnWave(Player player)
        {
            _activeZone.WavesLeft--;
            _nextWaveTimer = WaveDelaySeconds;

            var wave = SpawnPlanner.PlanWave(_room, _activeZone.Id, player.Center, Floor, _data, _rng);
            foreach ((Point tile, EnemyType type) in wave)
                _enemies.Add(new Enemy(type, SpawnPlanner.TileCenter(tile)));
        }

        private void EndFight()
        {
            _activeZone.State = ZoneState.Cleared;
            _activeZone = null;
            _room.ClearBarriers();
        }

        // Pushes overlapping enemies apart so a group doesn't merge into one square
        private void SeparateEnemies()
        {
            for (int i = 0; i < _enemies.Count; i++)
            {
                for (int j = i + 1; j < _enemies.Count; j++)
                {
                    Enemy a = _enemies[i];
                    Enemy b = _enemies[j];

                    float minDistance = (a.Size + b.Size) / 2f;
                    Vector2 diff = b.Center - a.Center;
                    float distance = diff.Length();
                    if (distance >= minDistance)
                        continue;

                    Vector2 direction = distance > 0.01f ? diff / distance : Vector2.UnitX;
                    Vector2 push = direction * (minDistance - distance) / 2f;
                    a.Nudge(-push, _room);
                    b.Nudge(push, _room);
                }
            }
        }
    }
}
