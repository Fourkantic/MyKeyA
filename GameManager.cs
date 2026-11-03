using System;
using Ikeya.Entities;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;

namespace Ikeya
{
    internal sealed class GameManager : IDisposable
    {
        private readonly Server _server;
        private readonly Client _client;
        private readonly Player _player;

        private Texture2D _playerTexture;

        public GameManager(Vector2 playerStartingPosition)
        {
            _server = new Server();
            _client = new Client();
            _player = new Player(playerStartingPosition);

            _player.PositionChanged += _client.SendPlayerPosition;
        }

        public void LoadContent(
            GraphicsDevice graphicsDevice,
            ContentManager content)
        {
            _playerTexture = new Texture2D(graphicsDevice, 1, 1);
            _playerTexture.SetData(new[] { Color.White });
        }

        public void StartServer(int port = 9050)
        {
            _server.Start(port);
        }

        public void StopServer()
        {
            _server.Stop();
        }

        public void ConnectToServer(
            string host = "127.0.0.1",
            int port = 9050,
            string connectionKey = "MyGame-v1")
        {
            _client.Connect(host, port, connectionKey);
        }

        public void Update(GameTime gameTime)
        {
            _player.Update(gameTime);
            _server.Update();
            _client.Update();
        }

        public void Draw(SpriteBatch spriteBatch)
        {
            _player.Draw(spriteBatch, _playerTexture);
        }

        public void Dispose()
        {
            _client.Dispose();
            _server.Dispose();
        }
    }
}
