using System;
using System.Collections.Generic;
using MyKeyA.Entities;
using MyKeyA.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace MyKeyA.Combat
{
    // Who runs the fights on this machine
    internal enum EncounterRole
    {
        Off,        // no fights (no room loaded)
        Authority,  // singleplayer, or the multiplayer host: decides everything
        Mirror,     // other multiplayer players: copy what the host sends (see CombatSync)
    }

    // Runs the combat zones of the current room:
    //   1. A player steps fully inside a zone that hasn't been cleared
    //   2. Countdown: see-through furniture shows where the zone is about to close
    //   3. Every opening around the zone fills with furniture (sealed), and anyone still
    //      outside is pulled to a free tile inside, so the whole team is in the fight
    //   4. Waves spawn from the floor's enemy pool, one after another
    //   5. When the last wave is dead the furniture disappears and the zone stays cleared
    // Only the Authority decides steps 1-5. It raises the events below so CombatSync can tell the
    // other players, who apply them with the On... methods. Each player pulls themselves in and
    // checks contact damage on their own cube.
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
        private readonly List<Vector2> _targets = new(); // centers of the living players (Authority)

        private Room _room;
        private Player _localPlayer; // this machine's cube: pulled in when a zone seals, takes contact damage
        private Zone _activeZone;
        private float _nextWaveTimer;
        private float _countdown;
        private ushort _nextEnemyId;

        // --- Authority events (CombatSync sends these to the other players) --- //
        public event Action<int> ZoneCountdownStarted;
        public event Action<int> ZoneSealed;
        public event Action<int> ZoneCleared;
        public event Action<Enemy> EnemySpawned;
        public event Action<ushort> EnemyDied;

        // --- Mirror event: our bullet hit enemy (id, damage); the host applies it --- //
        public event Action<ushort, int> HitReported;

        public EncounterManager(CombatData data)
        {
            _data = data;
        }

        public EncounterRole Role { get; private set; }
        public bool InCombat => _activeZone != null;
        public IReadOnlyList<Enemy> Enemies => _enemies;

        // The floor whose enemy pool is used. Only one floor exists until floor progression is built.
        private FloorData Floor => _data.Floors[0];

        // Forgets all fights and enemies and reads the room's zones again (new run, room change, editor)
        public void Reset(Room room, EncounterRole role, Player localPlayer)
        {
            _room?.ClearBarriers();
            _room = room;
            _localPlayer = localPlayer;
            Role = room == null || localPlayer == null ? EncounterRole.Off : role;
            _enemies.Clear();
            _zones.Clear();
            _activeZone = null;
            _nextEnemyId = 0;

            if (Role == EncounterRole.Off)
                return;

            foreach (int id in room.GetUsedZones())
                _zones.Add(new Zone { Id = id, State = ZoneState.Waiting, Openings = room.GetZoneOpenings(id) });
        }

        // otherLivingPlayerCenters: only used by the Authority, to trigger zones and pick who enemies chase
        public void Update(float deltaTime, IReadOnlyList<Vector2> otherLivingPlayerCenters)
        {
            if (Role == EncounterRole.Off)
                return;

            if (Role == EncounterRole.Mirror)
            {
                UpdateMirror(deltaTime);
                return;
            }

            _targets.Clear();
            if (!_localPlayer.IsDead)
                _targets.Add(_localPlayer.Center);
            _targets.AddRange(otherLivingPlayerCenters);

            if (_activeZone == null)
            {
                TryStartCountdown();
                return;
            }

            if (_activeZone.State == ZoneState.CountingDown)
            {
                _countdown -= deltaTime;
                if (_countdown <= 0f)
                    StartFight();
                return;
            }

            if (_targets.Count > 0)
            {
                foreach (Enemy enemy in _enemies)
                    enemy.Update(deltaTime, _room, NearestTarget(enemy.Center), Player.Size);
            }

            SeparateEnemies();
            ApplyContactDamage();

            if (_enemies.Count > 0)
                return;

            // Wave beaten
            if (_activeZone.WavesLeft > 0)
            {
                _nextWaveTimer -= deltaTime;
                if (_nextWaveTimer <= 0f)
                    SpawnWave();
            }
            else
            {
                EndFight();
            }
        }

        private void UpdateMirror(float deltaTime)
        {
            if (_activeZone != null && _activeZone.State == ZoneState.CountingDown)
                _countdown = MathF.Max(0f, _countdown - deltaTime);

            foreach (Enemy enemy in _enemies)
                enemy.UpdateMirror(deltaTime);

            ApplyContactDamage();
        }

        // A bullet hits at most one enemy. Returns true if it hit one (the bullet should disappear).
        // Mirror: the hit (and a kill) shows right away, and is reported to the host who applies it for everyone.
        public bool TryHit(Projectile projectile)
        {
            foreach (Enemy enemy in _enemies)
            {
                if (enemy.IsSpawning || !enemy.Bounds.Intersects(projectile.Bounds))
                    continue;

                if (Role == EncounterRole.Mirror)
                    HitReported?.Invoke(enemy.Id, projectile.Damage);

                DamageEnemy(enemy, projectile.Damage);
                return true;
            }

            return false;
        }

        // Authority: another player's bullet hit this enemy
        public void ApplyRemoteHit(ushort enemyId, int damage)
        {
            if (Role == EncounterRole.Authority && damage > 0 && FindEnemy(enemyId) is Enemy enemy)
                DamageEnemy(enemy, damage);
        }

        // --- Mirror: apply what the host sent --- //

        public void OnZoneCountdown(int zoneId)
        {
            if (Role == EncounterRole.Mirror && FindZone(zoneId) is Zone zone)
                BeginCountdown(zone);
        }

        public void OnZoneSealed(int zoneId)
        {
            if (Role != EncounterRole.Mirror || FindZone(zoneId) is not Zone zone)
                return;

            _activeZone = zone;
            SealZone(zone);
        }

        public void OnZoneCleared(int zoneId)
        {
            if (Role != EncounterRole.Mirror || FindZone(zoneId) is not Zone zone)
                return;

            _enemies.Clear();
            ClearZone(zone);
        }

        public void OnEnemySpawned(ushort id, string typeId, Vector2 center)
        {
            if (Role != EncounterRole.Mirror || FindEnemy(id) != null || !_data.TryGetEnemy(typeId, out EnemyType type))
                return;

            _enemies.Add(new Enemy(id, type, center));
        }

        public void OnEnemyDied(ushort id)
        {
            if (Role == EncounterRole.Mirror && FindEnemy(id) is Enemy enemy)
                _enemies.Remove(enemy);
        }

        public void OnEnemyState(ushort id, Vector2 position, int health)
        {
            if (Role == EncounterRole.Mirror)
                FindEnemy(id)?.ApplyHostState(position, health);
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

        // --- Authority --- //

        private void TryStartCountdown()
        {
            foreach (Zone zone in _zones)
            {
                if (zone.State != ZoneState.Waiting)
                    continue;

                foreach (Vector2 target in _targets)
                {
                    if (_room.IsInsideZone(target - new Vector2(Player.Size / 2f), Player.Size, zone.Id))
                    {
                        BeginCountdown(zone);
                        ZoneCountdownStarted?.Invoke(zone.Id);
                        return;
                    }
                }
            }
        }

        private void StartFight()
        {
            Zone zone = _activeZone;
            zone.WavesLeft = Math.Clamp(_room.GetZoneSettings(zone.Id).Waves, 1, ZoneSettings.MaxWaves);
            SealZone(zone);
            ZoneSealed?.Invoke(zone.Id);

            SpawnWave();
        }

        private void SpawnWave()
        {
            _activeZone.WavesLeft--;
            _nextWaveTimer = WaveDelaySeconds;

            var wave = SpawnPlanner.PlanWave(_room, _activeZone.Id, _targets, Floor, _data, _rng);
            foreach ((Point tile, EnemyType type) in wave)
            {
                var enemy = new Enemy(_nextEnemyId++, type, SpawnPlanner.TileCenter(tile));
                _enemies.Add(enemy);
                EnemySpawned?.Invoke(enemy);
            }
        }

        private void EndFight()
        {
            Zone zone = _activeZone;
            ClearZone(zone);
            ZoneCleared?.Invoke(zone.Id);
        }

        // Kills it once its health runs out
        private void DamageEnemy(Enemy enemy, int damage)
        {
            enemy.TakeDamage(damage);
            if (!enemy.IsAlive)
                KillEnemy(enemy);
        }

        private void KillEnemy(Enemy enemy)
        {
            _enemies.Remove(enemy);
            EnemyDied?.Invoke(enemy.Id);
        }

        // Center of the closest living player
        private Vector2 NearestTarget(Vector2 from)
        {
            Vector2 best = _targets[0];
            float bestDistance = float.MaxValue;

            foreach (Vector2 target in _targets)
            {
                float distance = Vector2.DistanceSquared(from, target);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = target;
                }
            }

            return best;
        }

        // --- Shared --- //

        private void BeginCountdown(Zone zone)
        {
            _activeZone = zone;
            zone.State = ZoneState.CountingDown;
            _countdown = CountdownSeconds;
        }

        // Pull in first: a player standing in an opening would otherwise end up stuck in the furniture.
        // Every machine pulls in only its own cube (the others do it when they get ZoneSealed).
        private void SealZone(Zone zone)
        {
            zone.State = ZoneState.Fighting;
            if (!_localPlayer.IsDead)
                PullInside(_localPlayer, zone);
            _room.SetBarriers(zone.Openings);
        }

        private void ClearZone(Zone zone)
        {
            zone.State = ZoneState.Cleared;
            if (_activeZone == zone)
                _activeZone = null;
            _room.ClearBarriers();
        }

        // Enemies stop right at the player's edge, so "touching" allows a couple of pixels of gap.
        // Every machine checks only its own cube.
        private void ApplyContactDamage()
        {
            Player player = _localPlayer;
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

        private Zone FindZone(int id)
        {
            foreach (Zone zone in _zones)
            {
                if (zone.Id == id)
                    return zone;
            }
            return null;
        }

        // Plain loop: called for every enemy in every host state message, so no lambda allocation
        private Enemy FindEnemy(ushort id)
        {
            foreach (Enemy enemy in _enemies)
            {
                if (enemy.Id == id)
                    return enemy;
            }
            return null;
        }
    }
}
