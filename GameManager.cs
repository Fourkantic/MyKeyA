using System;
using System.Collections.Generic;
using Ikeya.Entities;
using Ikeya.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;

namespace Ikeya
{
    internal sealed class GameManager : IDisposable
    {
        // Every run starts in Data/Rooms/<StartRoomName>.json.
        // In multiplayer every player loads their own copy, so all players need the same room files.
        public const string StartRoomName = "start";

        // One color per lobby slot (host first)
        private static readonly Color[] PlayerColors =
        {
            Color.White,
            new Color(255, 190, 60),  // orange
            new Color(120, 220, 120), // green
            new Color(240, 110, 170), // pink
        };

        private readonly Server _server;
        private readonly Client _client;

        private Player _localPlayer;

        // Other players' cubes, by player id
        private readonly Dictionary<int, RemotePlayer> _remotePlayers = new();

        // Player ids in lobby order when the run started, used to pick each remote player's color
        private readonly List<int> _runPlayerIds = new();

        private bool _isMultiplayerRun;
        private int _localPlayerId = -1;
        private float _positionSendTimer;

        private Texture2D _pixel;

        public TileSet TileSet { get; private set; }
        public Room CurrentRoom { get; private set; }
        public Camera Camera { get; } = new Camera();

        // Turned off by the room editor, which moves the camera itself
        public bool CameraFollowsPlayer { get; set; } = true;

        public bool IsMultiplayerRun => _isMultiplayerRun;

        public Difficulty Difficulty { get; private set; } = Difficulty.Normal;

        public Client Client => _client;

        public GameManager()
        {
            _server = new Server();
            _client = new Client();

            _client.PositionsReceived += OnPositionsReceived;
            _client.Disconnected += _ => _remotePlayers.Clear();
        }

        public void LoadContent(
            GraphicsDevice graphicsDevice,
            ContentManager content)
        {
            _pixel = new Texture2D(graphicsDevice, 1, 1);
            _pixel.SetData(new[] { Color.White });

            TileSet = TileSet.Load();
        }

        // Called from the menu when a new run begins (singleplayer, or when the lobby countdown ends)
        public void StartRun(Difficulty difficulty)
        {
            Difficulty = difficulty;

            _remotePlayers.Clear();
            _runPlayerIds.Clear();
            _positionSendTimer = 0f;

            LobbyState lobby = _client.Lobby;
            _isMultiplayerRun = lobby != null && _client.IsConnected;

            int slot = 0;
            if (_isMultiplayerRun)
            {
                _runPlayerIds.AddRange(lobby.PlayerIds);
                _localPlayerId = lobby.LocalPlayerId;
                slot = lobby.LocalPlayerIndex;
            }
            else
            {
                _localPlayerId = -1;
            }

            CurrentRoom = RoomStorage.Load(StartRoomName, TileSet) ?? CreateFallbackRoom();

            _localPlayer = new Player(CurrentRoom.GetSpawnPosition(slot, Player.Size), GetSlotColor(slot));
            CameraFollowsPlayer = true;
            UpdateCamera();

            // Tell the others where we are right away instead of waiting for the first send interval
            if (_isMultiplayerRun)
                _client.SendPosition(_localPlayer.Position.X, _localPlayer.Position.Y);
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
            _remotePlayers.Clear();
        }

        // Runs every frame, also while in menus, so the lobby keeps working
        public void UpdateNetwork(GameTime gameTime)
        {
            _server.Update((float)gameTime.ElapsedGameTime.TotalSeconds);
            _client.Update();
        }

        // --- Gameplay, only runs while playing --- //

        // acceptInput is false while the window isn't focused, so keys don't get stuck held down
        public void Update(GameTime gameTime, bool acceptInput)
        {
            if (CurrentRoom == null)
                return;

            if (acceptInput)
                _localPlayer.Update(gameTime, CurrentRoom);

            foreach (RemotePlayer remote in _remotePlayers.Values)
                remote.Update(gameTime);

            if (_isMultiplayerRun && _client.IsConnected)
            {
                _positionSendTimer += (float)gameTime.ElapsedGameTime.TotalSeconds;

                if (_positionSendTimer >= Server.PositionSendInterval)
                {
                    _positionSendTimer = 0f;
                    _client.SendPosition(_localPlayer.Position.X, _localPlayer.Position.Y);
                }
            }

            UpdateCamera();
        }

        // Camera transform combined with the screen scaling, for drawing the world
        public Matrix GetWorldTransform(Matrix screenScale) => Camera.Transform * screenScale;

        // Expects a SpriteBatch begun with GetWorldTransform. showSpawns is for the room editor.
        public void Draw(SpriteBatch spriteBatch, bool showSpawns = false)
        {
            if (CurrentRoom == null)
                return;

            CurrentRoom.Draw(spriteBatch, _pixel, Camera.VisibleArea, showSpawns);

            foreach (RemotePlayer remote in _remotePlayers.Values)
                remote.Draw(spriteBatch, _pixel);

            // Local player last so it's always drawn on top
            _localPlayer.Draw(spriteBatch, _pixel);
        }

        private void OnPositionsReceived(IReadOnlyList<PlayerPosition> positions)
        {
            if (!_isMultiplayerRun)
                return;

            var seen = new HashSet<int>();

            foreach (PlayerPosition position in positions)
            {
                if (position.PlayerId == _localPlayerId)
                    continue;

                seen.Add(position.PlayerId);
                Vector2 target = new Vector2(position.X, position.Y);

                if (_remotePlayers.TryGetValue(position.PlayerId, out RemotePlayer remote))
                    remote.SetTargetPosition(target);
                else
                    _remotePlayers[position.PlayerId] = new RemotePlayer(
                        position.PlayerId, target, GetSlotColor(_runPlayerIds.IndexOf(position.PlayerId)));
            }

            // Players missing from the update have left the game
            var left = new List<int>();
            foreach (int id in _remotePlayers.Keys)
            {
                if (!seen.Contains(id))
                    left.Add(id);
            }

            foreach (int id in left)
                _remotePlayers.Remove(id);
        }

        // --- Room changes (used by the room editor) --- //

        public void SetRoom(Room room)
        {
            CurrentRoom = room;
            EnsurePlayerIsFree();
        }

        // After an edit the player might be inside a wall or outside a shrunk room: move them to the spawn
        public void EnsurePlayerIsFree()
        {
            if (CurrentRoom != null && _localPlayer != null &&
                CurrentRoom.Collides(_localPlayer.Position, Player.Size))
            {
                _localPlayer.SetPosition(CurrentRoom.GetSpawnPosition(0, Player.Size));
            }
        }

        private void UpdateCamera()
        {
            if (CameraFollowsPlayer && _localPlayer != null && CurrentRoom != null)
                Camera.CenterOn(_localPlayer.Position + new Vector2(Player.Size / 2f), CurrentRoom.PixelSize);
        }

        // Used when Data/Rooms/start.json is missing, so the game still runs
        private Room CreateFallbackRoom()
        {
            var room = new Room(StartRoomName, 30, 17, TileSet);

            TileType wall = TileSet.FirstSolid();
            if (wall != null)
                room.FillBorder(wall);

            return room;
        }

        private static Color GetSlotColor(int slot)
        {
            return slot >= 0 && slot < PlayerColors.Length ? PlayerColors[slot] : Color.Gray;
        }

        public void Dispose()
        {
            _client.Dispose();
            _server.Dispose();
            _pixel?.Dispose();
        }
    }
}
