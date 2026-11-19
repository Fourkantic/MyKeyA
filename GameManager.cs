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

        public Difficulty Difficulty { get; private set; } = Difficulty.Normal;

        public Client Client => _client;

        public GameManager(Vector2 playerStartingPosition)
        {
            _server = new Server();
            _client = new Client();
            _player = new Player(playerStartingPosition);
        }

        public void LoadContent(
            GraphicsDevice graphicsDevice,
            ContentManager content)
        {
            _playerTexture = new Texture2D(graphicsDevice, 1, 1);
            _playerTexture.SetData(new[] { Color.White });
        }

        // Called from the menu when a new run begins
        public void StartRun(Difficulty difficulty)
        {
            Difficulty = difficulty;
        }

        // --- Multiplayer lobby --- //

        // Starts a lobby server on this PC and joins it as the host
        public bool HostLobby(string playerName, out string error)
        {
            LeaveLobby();

            try
            {
                _server.Start(Server.DefaultPort);
            }
            catch (InvalidOperationException)
            {
                error = $"Couldn't host: port {Server.DefaultPort} is already in use.";
                return false;
            }

            _client.Connect("127.0.0.1", Server.DefaultPort, playerName);
            error = null;
            return true;
        }

        public void JoinLobby(string host, int port, string playerName)
        {
            LeaveLobby();
            _client.Connect(host, port, playerName);
        }

        // Leaves the current lobby. If we are hosting, this closes it for everyone.
        public void LeaveLobby()
        {
            _client.Leave();
            _server.Stop();
        }

        // Runs every frame, also while in menus, so the lobby keeps working
        public void UpdateNetwork(GameTime gameTime)
        {
            _server.Update((float)gameTime.ElapsedGameTime.TotalSeconds);
            _client.Update();
        }

        // Gameplay, only runs while playing
        public void Update(GameTime gameTime)
        {
            _player.Update(gameTime);
        }

        public void Draw(SpriteBatch spriteBatch)
        {
            _player.Draw(spriteBatch, _playerTexture);
        }

        public void Dispose()
        {
            _client.Dispose();
            _server.Dispose();
            _playerTexture?.Dispose();
        }
    }
}
