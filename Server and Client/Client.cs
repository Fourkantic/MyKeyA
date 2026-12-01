using System;
using System.Collections.Generic;
using LiteNetLib;
using LiteNetLib.Utils;

namespace Ikeya
{
    // Every player (including the host) uses a Client to talk to the lobby Server.
    // The menu reacts to the events below.
    internal sealed class Client : IDisposable
    {
        private readonly EventBasedNetListener _listener;
        private readonly NetManager _client;
        private readonly NetDataWriter _writer = new();

        private NetPeer _pendingPeer;
        private NetPeer _serverPeer;

        public event Action<LobbyState> LobbyUpdated;
        public event Action<Difficulty> GameStarted;
        public event Action<string> Disconnected;
        public event Action<IReadOnlyList<PlayerPosition>> PositionsReceived;

        // Null until the server has sent the first lobby update
        public LobbyState Lobby { get; private set; }

        public bool IsConnecting { get; private set; }
        public bool IsConnected => _serverPeer != null;

        public Client()
        {
            _listener = new EventBasedNetListener();
            _client = new NetManager(_listener);

            _listener.PeerConnectedEvent += peer =>
            {
                if (peer != _pendingPeer)
                    return;

                _serverPeer = peer;
                _pendingPeer = null;
                IsConnecting = false;
            };

            _listener.NetworkReceiveEvent += (peer, reader, channel, deliveryMethod) =>
            {
                try
                {
                    if (peer == _serverPeer)
                        HandleMessage(reader);
                }
                finally
                {
                    reader.Recycle();
                }
            };

            _listener.PeerDisconnectedEvent += (peer, info) =>
            {
                // Ignore old connections and disconnects we asked for ourselves
                if (peer != _serverPeer && peer != _pendingPeer)
                    return;

                bool wasConnecting = IsConnecting;
                ResetConnection();

                if (info.Reason != DisconnectReason.DisconnectPeerCalled)
                    Disconnected?.Invoke(DescribeDisconnect(info, wasConnecting));
            };
        }

        public void Connect(string host, int port, string playerName)
        {
            Leave();

            if (!_client.IsRunning)
                _client.Start();

            _writer.Reset();
            _writer.Put(Server.ConnectionKey);
            _writer.Put(playerName ?? "");

            IsConnecting = true;
            _pendingPeer = _client.Connect(host, port, _writer);

            if (_pendingPeer == null)
            {
                IsConnecting = false;
                Disconnected?.Invoke("Couldn't start connecting to that lobby.");
            }
        }

        public void Leave()
        {
            if (_client.IsRunning)
                _client.DisconnectAll();

            ResetConnection();
        }

        // --- Host lobby actions (the server ignores these from non-hosts) --- //
        public void RequestStart() => SendSimple(MessageType.RequestStart);

        public void CancelStart() => SendSimple(MessageType.CancelStart);

        public void SetDifficulty(Difficulty difficulty)
        {
            if (_serverPeer == null)
                return;

            _writer.Reset();
            _writer.Put((byte)MessageType.SetDifficulty);
            _writer.Put((byte)difficulty);
            _serverPeer.Send(_writer, DeliveryMethod.ReliableOrdered);
        }

        // Sent by GameManager while playing. Sequenced, so a late old position can't overwrite a newer one.
        public void SendPosition(float x, float y)
        {
            if (_serverPeer == null)
                return;

            _writer.Reset();
            _writer.Put((byte)MessageType.PlayerPosition);
            _writer.Put(x);
            _writer.Put(y);
            _serverPeer.Send(_writer, DeliveryMethod.Sequenced);
        }

        public void Update()
        {
            if (_client.IsRunning)
                _client.PollEvents();
        }

        private void SendSimple(MessageType type)
        {
            if (_serverPeer == null)
                return;

            _writer.Reset();
            _writer.Put((byte)type);
            _serverPeer.Send(_writer, DeliveryMethod.ReliableOrdered);
        }

        private void HandleMessage(NetPacketReader reader)
        {
            if (!reader.TryGetByte(out byte typeByte))
                return;

            switch ((MessageType)typeByte)
            {
                case MessageType.LobbyState:
                    var state = new LobbyState { LocalPlayerIndex = reader.GetByte() };

                    int count = reader.GetByte();
                    for (int i = 0; i < count; i++)
                    {
                        state.PlayerIds.Add(reader.GetByte());
                        state.PlayerNames.Add(reader.GetString());
                    }

                    state.Difficulty = (Difficulty)reader.GetByte();
                    state.Countdown = reader.GetFloat();

                    Lobby = state;
                    LobbyUpdated?.Invoke(state);
                    break;

                case MessageType.StartGame:
                    GameStarted?.Invoke((Difficulty)reader.GetByte());
                    break;

                case MessageType.PlayerPositions:
                    int playerCount = reader.GetByte();
                    var positions = new List<PlayerPosition>(playerCount);

                    for (int i = 0; i < playerCount; i++)
                        positions.Add(new PlayerPosition(reader.GetByte(), reader.GetFloat(), reader.GetFloat()));

                    PositionsReceived?.Invoke(positions);
                    break;
            }
        }

        private void ResetConnection()
        {
            _pendingPeer = null;
            _serverPeer = null;
            IsConnecting = false;
            Lobby = null;
        }

        private static string DescribeDisconnect(DisconnectInfo info, bool wasConnecting)
        {
            switch (info.Reason)
            {
                case DisconnectReason.ConnectionRejected:
                    return info.AdditionalData != null && info.AdditionalData.TryGetString(out string reason)
                        ? reason
                        : "The host refused the connection.";

                case DisconnectReason.RemoteConnectionClose:
                    return "The host closed the lobby.";

                default:
                    return wasConnecting
                        ? "Couldn't reach a lobby with that code."
                        : "Lost connection to the host.";
            }
        }

        public void Dispose()
        {
            _client.Stop();
        }
    }
}
