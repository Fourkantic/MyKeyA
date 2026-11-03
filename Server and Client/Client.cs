using System;
using LiteNetLib;
using LiteNetLib.Utils;
using Microsoft.Xna.Framework;

namespace Ikeya
{
    internal sealed class Client : IDisposable
    {
        private readonly EventBasedNetListener _listener;
        private readonly NetManager _client;

        private NetPeer _serverPeer;

        public Client()
        {
            _listener = new EventBasedNetListener();
            _client = new NetManager(_listener);

            _listener.PeerConnectedEvent += peer =>
            {
                _serverPeer = peer;

                System.Diagnostics.Debug.WriteLine(
                    "Client successfully connected to the server.");

                var writer = new NetDataWriter();
                writer.Put("Client Connected Successfully");

                peer.Send(writer, DeliveryMethod.ReliableOrdered);
            };

            _listener.NetworkReceiveEvent +=
                (peer, reader, channel, deliveryMethod) =>
                {
                    try
                    {
                        string message = reader.GetString();

                        System.Diagnostics.Debug.WriteLine(
                            $"Message from server: {message}");
                    }
                    finally
                    {
                        reader.Recycle();
                    }
                };

            _listener.PeerDisconnectedEvent +=
                (peer, disconnectInfo) =>
                {
                    if (_serverPeer == peer)
                        _serverPeer = null;
                };
        }

        public void Start()
        {
            if (!_client.IsRunning)
                _client.Start();
        }

        public void Connect(
            string host = "127.0.0.1",
            int port = 9050,
            string connectionKey = "MyGame-v1")
        {
            if (!_client.IsRunning)
                Start();

            _client.Connect(host, port, connectionKey);
        }

        public void SendPlayerPosition(Vector2 position)
        {
            if (_serverPeer == null)
                return;

            var writer = new NetDataWriter();

            writer.Put(
                $"Player position: X:{position.X}, Y:{position.Y}");

            _serverPeer.Send(
                writer,
                DeliveryMethod.ReliableOrdered);
        }

        public void Update()
        {
            if (_client.IsRunning)
                _client.PollEvents();
        }

        public void Dispose()
        {
            _client.Stop();
        }
    }
}
