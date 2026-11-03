using Ikeya.Entities;
using LiteNetLib;
using LiteNetLib.Utils;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System;

namespace Ikeya
{
    public class Game1 : Game
    {
        private readonly GraphicsDeviceManager _graphics;

        private SpriteBatch _spriteBatch;
        private Texture2D _squareTexture;
        private Player _player;

        // Server lifecycle only. Server logic remains in Server.cs.
        private Server _server;

        // Client networking components
        private EventBasedNetListener _clientListener;
        private NetManager _client;
        private NetPeer _serverPeer;

        public Game1()
        {
            _graphics = new GraphicsDeviceManager(this);
            Content.RootDirectory = "Content";
            IsMouseVisible = true;
        }

        protected override void Initialize()
        {
            InitializeClient();

            _player = new Player(
                new Vector2(
                    _graphics.PreferredBackBufferWidth / 2f,
                    _graphics.PreferredBackBufferHeight / 2f));

            base.Initialize();
        }

        private void InitializeClient()
        {
            _clientListener = new EventBasedNetListener();
            _client = new NetManager(_clientListener);
            _client.Start();

            _clientListener.PeerConnectedEvent += peer =>
            {
                _serverPeer = peer;

                System.Diagnostics.Debug.WriteLine(
                    "Client successfully connected to the server.");

                var writer = new NetDataWriter();
                writer.Put("Client Connected Successfully");

                peer.Send(writer, DeliveryMethod.ReliableOrdered);
            };

            _clientListener.NetworkReceiveEvent +=
                (peer, reader, channel, deliveryMethod) =>
                {
                    string message = reader.GetString();

                    System.Diagnostics.Debug.WriteLine(
                        $"Message from server: {message}");

                    reader.Recycle();
                };
        }

        public void StartServer(int port = 9050)
        {
            _server ??= new Server();
            _server.Start(port);
        }

        public void StopServer()
        {
            _server?.Stop();
        }

        public void ConnectToServer(
            string host = "127.0.0.1",
            int port = 9050,
            string connectionKey = "MyGame-v1")
        {
            if (_client == null || !_client.IsRunning)
                return;

            _client.Connect(host, port, connectionKey);
        }

        protected override void LoadContent()
        {
            _spriteBatch = new SpriteBatch(GraphicsDevice);

            _squareTexture = new Texture2D(GraphicsDevice, 1, 1);
            _squareTexture.SetData(new[] { Color.White });
        }

        protected override void Update(GameTime gameTime)
        {
            if (Microsoft.Xna.Framework.Input.Keyboard.GetState()
                .IsKeyDown(Microsoft.Xna.Framework.Input.Keys.Escape))
            {
                Exit();
            }

            _player.Update(gameTime);


            _server?.Update();
            _client?.PollEvents();

            base.Update(gameTime);
        }

        protected override void Draw(GameTime gameTime)
        {
            GraphicsDevice.Clear(Color.CornflowerBlue);

            _spriteBatch.Begin();
            _player.Draw(_spriteBatch, _squareTexture);
            _spriteBatch.End();

            base.Draw(gameTime);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _client?.Stop();
                _server?.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}