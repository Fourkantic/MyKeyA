using LiteNetLib;
using LiteNetLib.Utils;
using System;
using System.Collections.Generic;

namespace MyKeyA
{
    // Runs on the host's PC. Owns the lobby: who is in it, the difficulty and the start countdown.
    // The host also connects to this server with its own Client, so every player is handled the same way.
    internal sealed class Server : IDisposable
    {
        public const int DefaultPort = 9050;
        public const int MaxPlayers = 4;
        public const int MinPlayersToStart = 2;
        public const float CountdownSeconds = 3f;
        // Change this whenever network messages change, so older builds can't join and misread them
        public const string ConnectionKey = "MyKeyA-v5";
        public const float PositionSendInterval = 1f / 30f; // clients send up to 30 times per second
        public const int MaxRoomRows = 200;

        // Sanity limits for forwarded shots (normal values are far below these)
        private const float MaxShotSpeed = 5000f;
        private const float MaxShotRange = 5000f;

        private sealed class LobbyPlayer
        {
            public NetPeer Peer;
            public byte Id;
            public string Name;

            // Latest position reported by this player's client (in game only)
            public bool HasPosition;
            public ushort Sequence;
            public float X;
            public float Y;
            public float VelocityX;
            public float VelocityY;
        }

        private readonly EventBasedNetListener _listener;
        private readonly NetManager _server;
        private readonly NetDataWriter _writer = new();

        // Join order. The first player is the host.
        private readonly List<LobbyPlayer> _players = new();

        private Difficulty _difficulty;
        private float _countdown = -1f;
        private bool _gameStarted;
        private byte _nextPlayerId;
        private bool _positionsChanged;

        // Set by the host's GameManager: returns the room everyone should play in (null = each client loads its own)
        public Func<RoomData> StartRoomProvider { get; set; }

        public bool IsRunning => _server.IsRunning;

        public Server()
        {
            _listener = new EventBasedNetListener();
            _server = new NetManager(_listener);

            _listener.ConnectionRequestEvent += OnConnectionRequest;

            _listener.PeerConnectedEvent += peer => BroadcastLobbyState();

            _listener.PeerDisconnectedEvent += (peer, info) => OnPeerDisconnected(peer);

            _listener.NetworkReceiveEvent += (peer, reader, channel, deliveryMethod) =>
            {
                try
                {
                    HandleMessage(peer, reader);
                }
                finally
                {
                    reader.Recycle();
                }
            };
        }

        public void Start(int port = DefaultPort)
        {
            if (IsRunning)
                return;

            _players.Clear();
            _difficulty = Difficulty.Normal;
            _countdown = -1f;
            _gameStarted = false;
            _nextPlayerId = 0;
            _positionsChanged = false;

            if (!_server.Start(port))
                throw new InvalidOperationException($"Could not start server on port {port}.");
        }

        public void Stop()
        {
            if (IsRunning)
                _server.Stop();

            _players.Clear();
        }

        public void Update(float deltaTime)
        {
            if (!IsRunning)
                return;

            _server.PollEvents();
            UpdateCountdown(deltaTime);
            BroadcastPositionsIfChanged();
        }

        private void OnConnectionRequest(ConnectionRequest request)
        {
            string rejectReason = null;

            if (_gameStarted)
                rejectReason = "The game has already started.";
            else if (_players.Count >= MaxPlayers)
                rejectReason = "The lobby is full.";
            else if (!request.Data.TryGetString(out string key) || key != ConnectionKey)
                rejectReason = "Your game version doesn't match the host's.";

            if (rejectReason != null)
            {
                _writer.Reset();
                _writer.Put(rejectReason);
                request.Reject(_writer);
                return;
            }

            request.Data.TryGetString(out string name);

            NetPeer peer = request.Accept();
            _players.Add(new LobbyPlayer
            {
                Peer = peer,
                Id = _nextPlayerId++,
                Name = CleanName(name, _players.Count + 1),
            });
        }

        private void OnPeerDisconnected(NetPeer peer)
        {
            _players.RemoveAll(p => p.Peer == peer);

            if (_countdown >= 0f && _players.Count < MinPlayersToStart)
                _countdown = -1f;

            // Send a position update right away so everyone removes the player's cube
            _positionsChanged = true;

            BroadcastLobbyState();
        }

        private void HandleMessage(NetPeer peer, NetPacketReader reader)
        {
            if (!reader.TryGetByte(out byte typeByte))
                return;

            LobbyPlayer sender = _players.Find(p => p.Peer == peer);
            if (sender == null)
                return;

            // Each client is in charge of its own cube, the server just remembers and forwards it
            if ((MessageType)typeByte == MessageType.PlayerPosition)
            {
                if (_gameStarted &&
                    reader.TryGetUShort(out ushort sequence) &&
                    reader.TryGetFloat(out float x) && reader.TryGetFloat(out float y) &&
                    reader.TryGetFloat(out float vx) && reader.TryGetFloat(out float vy) &&
                    float.IsFinite(x) && float.IsFinite(y) && float.IsFinite(vx) && float.IsFinite(vy))
                {
                    sender.Sequence = sequence;
                    sender.X = x;
                    sender.Y = y;
                    sender.VelocityX = vx;
                    sender.VelocityY = vy;
                    sender.HasPosition = true;
                    _positionsChanged = true;
                }
                return;
            }

            if ((MessageType)typeByte == MessageType.ShotFired)
            {
                if (_gameStarted &&
                    reader.TryGetFloat(out float sx) && reader.TryGetFloat(out float sy) &&
                    reader.TryGetFloat(out float dx) && reader.TryGetFloat(out float dy) &&
                    reader.TryGetFloat(out float speed) && reader.TryGetFloat(out float range))
                {
                    ForwardShot(sender, sx, sy, dx, dy, speed, range);
                }
                return;
            }

            bool isHost = _players[0] == sender;

            // Combat messages: forwarded as they are to everyone except the sender
            switch ((MessageType)typeByte)
            {
                case MessageType.HostEvent:
                case MessageType.HostState:
                    if (isHost && _gameStarted)
                    {
                        DeliveryMethod method = typeByte == (byte)MessageType.HostState
                            ? DeliveryMethod.Sequenced
                            : DeliveryMethod.ReliableOrdered;
                        Forward((MessageType)typeByte, sender, reader, method, addSenderId: false);
                    }
                    return;

                case MessageType.PlayerEvent:
                    if (_gameStarted)
                        Forward(MessageType.PlayerEvent, sender, reader, DeliveryMethod.ReliableOrdered, addSenderId: true);
                    return;

                case MessageType.ReturnToLobby:
                    if (isHost && _gameStarted)
                        ReturnToLobby();
                    return;
            }

            // The remaining messages are host-only lobby actions
            if (!isHost || _gameStarted)
                return;

            switch ((MessageType)typeByte)
            {
                case MessageType.RequestStart:
                    if (_countdown < 0f && _players.Count >= MinPlayersToStart)
                    {
                        _countdown = CountdownSeconds;
                        BroadcastLobbyState();
                    }
                    break;

                case MessageType.CancelStart:
                    if (_countdown >= 0f)
                    {
                        _countdown = -1f;
                        BroadcastLobbyState();
                    }
                    break;

                case MessageType.SetDifficulty:
                    if (_countdown < 0f &&
                        reader.TryGetByte(out byte difficulty) &&
                        Enum.IsDefined(typeof(Difficulty), (int)difficulty))
                    {
                        _difficulty = (Difficulty)difficulty;
                        BroadcastLobbyState();
                    }
                    break;
            }
        }

        private void UpdateCountdown(float deltaTime)
        {
            if (_countdown < 0f)
                return;

            int secondsBefore = (int)MathF.Ceiling(_countdown);
            _countdown -= deltaTime;

            if (_countdown <= 0f)
            {
                _countdown = -1f;
                _gameStarted = true;

                _writer.Reset();
                _writer.Put((byte)MessageType.StartGame);
                _writer.Put((byte)_difficulty);
                WriteStartRoom(_writer);
                SendToAll(_writer, DeliveryMethod.ReliableOrdered);
                _server.TriggerUpdate();
            }
            else if ((int)MathF.Ceiling(_countdown) != secondsBefore)
            {
                BroadcastLobbyState();
            }
        }

        // The rows can be large, ReliableOrdered splits them into several packets automatically.
        // A room that is too big is sent empty, so everyone loads their own copy.
        private void WriteStartRoom(NetDataWriter writer)
        {
            RoomData room = StartRoomProvider?.Invoke();
            bool usable = room?.Rows != null && room.Rows.Length <= MaxRoomRows && (room.ZoneRows?.Length ?? 0) <= MaxRoomRows;
            RoomData.Write(writer, usable ? room : null);
        }

        // Copies the rest of the message to everyone except the sender
        private void Forward(MessageType type, LobbyPlayer sender, NetPacketReader reader, DeliveryMethod method, bool addSenderId)
        {
            _writer.Reset();
            _writer.Put((byte)type);
            if (addSenderId)
                _writer.Put(sender.Id);
            _writer.Put(reader.RawData, reader.Position, reader.AvailableBytes);

            SendToAllExcept(sender, _writer, method);
            _server.TriggerUpdate();
        }

        // The run is over: everyone goes back to the lobby and new players can join again
        private void ReturnToLobby()
        {
            _gameStarted = false;
            _countdown = -1f;
            _positionsChanged = false;
            foreach (LobbyPlayer player in _players)
                player.HasPosition = false;

            _writer.Reset();
            _writer.Put((byte)MessageType.ReturnedToLobby);
            SendToAll(_writer, DeliveryMethod.ReliableOrdered);

            BroadcastLobbyState();
            _server.TriggerUpdate();
        }

        // Forwards new positions the same frame they arrive instead of waiting for a timer
        private void BroadcastPositionsIfChanged()
        {
            if (!_gameStarted || !_positionsChanged)
                return;

            _positionsChanged = false;

            int count = _players.FindAll(p => p.HasPosition).Count;
            if (count == 0)
                return;

            _writer.Reset();
            _writer.Put((byte)MessageType.PlayerPositions);
            _writer.Put((byte)count);

            foreach (LobbyPlayer player in _players)
            {
                if (!player.HasPosition)
                    continue;

                _writer.Put(player.Id);
                _writer.Put(player.Sequence);
                _writer.Put(player.X);
                _writer.Put(player.Y);
                _writer.Put(player.VelocityX);
                _writer.Put(player.VelocityY);
            }

            // Sequenced: may drop packets, but never delivers an older message after a newer one.
            // Every message has everyone's latest state, so a dropped one is fixed by the next.
            SendToAll(_writer, DeliveryMethod.Sequenced);

            // Send now instead of waiting for LiteNetLib's next send cycle
            _server.TriggerUpdate();
        }

        // Sends a shot to everyone except the shooter (who already has it). Broken values are dropped.
        private void ForwardShot(LobbyPlayer shooter, float x, float y, float dx, float dy, float speed, float range)
        {
            if (!float.IsFinite(x) || !float.IsFinite(y) || !float.IsFinite(dx) || !float.IsFinite(dy) ||
                !float.IsFinite(speed) || !float.IsFinite(range))
                return;

            float length = MathF.Sqrt(dx * dx + dy * dy);
            if (length < 0.001f)
                return;

            _writer.Reset();
            _writer.Put((byte)MessageType.PlayerShot);
            _writer.Put(shooter.Id);
            _writer.Put(x);
            _writer.Put(y);
            _writer.Put(dx / length);
            _writer.Put(dy / length);
            _writer.Put(Math.Clamp(speed, 0f, MaxShotSpeed));
            _writer.Put(Math.Clamp(range, 0f, MaxShotRange));

            SendToAllExcept(shooter, _writer, DeliveryMethod.ReliableUnordered);
            _server.TriggerUpdate();
        }

        // Each player gets the same list, plus which entry is themselves
        private void BroadcastLobbyState()
        {
            for (int i = 0; i < _players.Count; i++)
            {
                _writer.Reset();
                _writer.Put((byte)MessageType.LobbyState);
                _writer.Put((byte)i);
                _writer.Put((byte)_players.Count);

                foreach (LobbyPlayer player in _players)
                {
                    _writer.Put(player.Id);
                    _writer.Put(player.Name);
                }

                _writer.Put((byte)_difficulty);
                _writer.Put(_countdown);

                _players[i].Peer.Send(_writer, DeliveryMethod.ReliableOrdered);
            }
        }

        private void SendToAll(NetDataWriter writer, DeliveryMethod deliveryMethod)
        {
            foreach (LobbyPlayer player in _players)
                player.Peer.Send(writer, deliveryMethod);
        }

        private void SendToAllExcept(LobbyPlayer except, NetDataWriter writer, DeliveryMethod deliveryMethod)
        {
            foreach (LobbyPlayer player in _players)
            {
                if (player != except)
                    player.Peer.Send(writer, deliveryMethod);
            }
        }

        private static string CleanName(string name, int playerNumber)
        {
            name = name?.Trim() ?? "";

            if (name.Length > GameSettings.MaxNameLength)
                name = name.Substring(0, GameSettings.MaxNameLength);

            return name.Length == 0 ? $"Player {playerNumber}" : name;
        }

        public void Dispose()
        {
            Stop();
        }
    }
}
