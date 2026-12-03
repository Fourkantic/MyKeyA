using System;
using LiteNetLib.Utils;
using MyKeyA.Entities;
using Microsoft.Xna.Framework;

namespace MyKeyA.Combat
{
    // Multiplayer combat messages. Turns EncounterManager events into network messages on the host,
    // and network messages back into EncounterManager calls on everyone else.
    //   Host -> others (reliable, in order): zone countdown / sealed / cleared, enemy spawned / died
    //   Host -> others (newest wins):        enemy positions + health, about 20 times per second
    //   Anyone -> others (reliable):         "my bullet hit enemy N" (only the host uses it), my health
    // The server just forwards these (MessageType.HostEvent / HostState / PlayerEvent).
    // Whether we're the host comes from EncounterManager.Role, which also ignores calls meant for the other side.
    internal sealed class CombatSync
    {
        private enum HostEvent : byte { ZoneCountdown, ZoneSealed, ZoneCleared, EnemySpawned, EnemyDied }
        private enum PlayerEvent : byte { EnemyHit, Health }

        private const float EnemyStateInterval = 1f / 20f;

        // Newest-wins messages aren't split into packets, so keep each one well under the ~1400 byte limit
        private const int MaxEnemiesPerStatePacket = 80;

        private readonly Client _client;
        private readonly EncounterManager _encounters;
        private readonly NetDataWriter _writer = new();

        private float _stateTimer;

        // True during a multiplayer run. Outside of one nothing is sent and incoming messages are ignored.
        private bool IsActive { get; set; }

        private bool IsHost => _encounters.Role == EncounterRole.Authority;

        public event Action<int, int> PlayerHealthReceived; // player id, health

        public CombatSync(Client client, EncounterManager encounters)
        {
            _client = client;
            _encounters = encounters;

            _encounters.ZoneCountdownStarted += zone => SendHostEvent(HostEvent.ZoneCountdown, w => w.Put((byte)zone));
            _encounters.ZoneSealed += zone => SendHostEvent(HostEvent.ZoneSealed, w => w.Put((byte)zone));
            _encounters.ZoneCleared += zone => SendHostEvent(HostEvent.ZoneCleared, w => w.Put((byte)zone));
            _encounters.EnemyDied += id => SendHostEvent(HostEvent.EnemyDied, w => w.Put(id));
            _encounters.EnemySpawned += enemy => SendHostEvent(HostEvent.EnemySpawned, w =>
            {
                w.Put(enemy.Id);
                w.Put(enemy.Type.Id);
                w.Put(enemy.Center.X);
                w.Put(enemy.Center.Y);
            });

            _encounters.HitReported += (id, damage) => SendPlayerEvent(PlayerEvent.EnemyHit, w =>
            {
                w.Put(id);
                w.Put((short)damage);
            });

            _client.HostEventReceived += reader => Receive(() => OnHostEvent(reader));
            _client.HostStateReceived += reader => Receive(() => OnHostState(reader));
            _client.PlayerEventReceived += (sender, reader) => Receive(() => OnPlayerEvent(sender, reader));
        }

        public void Start()
        {
            IsActive = true;
            _stateTimer = 0f;
        }

        public void Stop()
        {
            IsActive = false;
        }

        // Host: sends enemy positions now and then
        public void Update(float deltaTime)
        {
            if (!IsActive || !IsHost)
                return;

            _stateTimer += deltaTime;
            if (_stateTimer < EnemyStateInterval)
                return;

            _stateTimer = 0f;
            SendEnemyStates();
        }

        public void SendHealth(int health)
        {
            SendPlayerEvent(PlayerEvent.Health, w => w.Put((short)health));
        }

        // --- Sending --- //

        private void SendHostEvent(HostEvent type, Action<NetDataWriter> write)
        {
            if (!IsActive || !IsHost)
                return;

            _writer.Reset();
            _writer.Put((byte)type);
            write(_writer);
            _client.SendHostEvent(_writer);
        }

        private void SendPlayerEvent(PlayerEvent type, Action<NetDataWriter> write)
        {
            if (!IsActive)
                return;

            _writer.Reset();
            _writer.Put((byte)type);
            write(_writer);
            _client.SendPlayerEvent(_writer);
        }

        private void SendEnemyStates()
        {
            var enemies = _encounters.Enemies;
            if (enemies.Count == 0)
                return;

            for (int start = 0; start < enemies.Count; start += MaxEnemiesPerStatePacket)
            {
                int count = Math.Min(MaxEnemiesPerStatePacket, enemies.Count - start);

                _writer.Reset();
                _writer.Put((byte)count);

                for (int i = start; i < start + count; i++)
                {
                    Enemy enemy = enemies[i];
                    _writer.Put(enemy.Id);
                    _writer.Put(enemy.Position.X);
                    _writer.Put(enemy.Position.Y);
                    _writer.Put((short)enemy.Health);
                }

                _client.SendHostState(_writer);
            }
        }

        // --- Receiving --- //

        // A broken or unexpected message is skipped instead of crashing the game
        private void Receive(Action handle)
        {
            if (!IsActive)
                return;

            try
            {
                handle();
            }
            catch (Exception e) when (e is ArgumentException or IndexOutOfRangeException or InvalidOperationException)
            {
                System.Diagnostics.Debug.WriteLine($"[CombatSync] Ignored a broken message: {e.Message}");
            }
        }

        // The server never sends the host its own host messages
        private void OnHostEvent(NetDataReader reader)
        {
            switch ((HostEvent)reader.GetByte())
            {
                case HostEvent.ZoneCountdown:
                    _encounters.OnZoneCountdown(reader.GetByte());
                    break;

                case HostEvent.ZoneSealed:
                    _encounters.OnZoneSealed(reader.GetByte());
                    break;

                case HostEvent.ZoneCleared:
                    _encounters.OnZoneCleared(reader.GetByte());
                    break;

                case HostEvent.EnemySpawned:
                    ushort id = reader.GetUShort();
                    string typeId = reader.GetString();
                    var center = new Vector2(reader.GetFloat(), reader.GetFloat());
                    _encounters.OnEnemySpawned(id, typeId, center);
                    break;

                case HostEvent.EnemyDied:
                    _encounters.OnEnemyDied(reader.GetUShort());
                    break;
            }
        }

        private void OnHostState(NetDataReader reader)
        {
            int count = reader.GetByte();
            for (int i = 0; i < count; i++)
            {
                ushort id = reader.GetUShort();
                var position = new Vector2(reader.GetFloat(), reader.GetFloat());
                int health = reader.GetShort();

                if (float.IsFinite(position.X) && float.IsFinite(position.Y))
                    _encounters.OnEnemyState(id, position, health);
            }
        }

        private void OnPlayerEvent(int senderId, NetDataReader reader)
        {
            switch ((PlayerEvent)reader.GetByte())
            {
                case PlayerEvent.EnemyHit:
                    ushort enemyId = reader.GetUShort();
                    _encounters.ApplyRemoteHit(enemyId, reader.GetShort());
                    break;

                case PlayerEvent.Health:
                    PlayerHealthReceived?.Invoke(senderId, reader.GetShort());
                    break;
            }
        }
    }
}
