using System;
using System.Collections.Generic;
using MyKeyA.Combat;
using MyKeyA.Entities;
using MyKeyA.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace MyKeyA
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
        private readonly GameSettings _settings;

        private Player _localPlayer;

        // Bullets flying in the current room. Only our own for now: shots aren't sent over the network yet.
        private readonly List<Projectile> _projectiles = new();

        // Combat zones and their enemies. In multiplayer the host's game runs them and CombatSync
        // copies them to everyone else.
        private EncounterManager _encounters;
        private CombatSync _combatSync;

        private bool _isHost;

        // Multiplayer health: what we last told the others, and who is dead (by player id)
        private int _lastSentHealth = -1;
        private readonly HashSet<int> _deadPlayers = new();
        private readonly List<Vector2> _otherLivingPlayers = new();

        // Multiplayer team wipe: everyone is dead. The host sends everyone back to the lobby after a moment.
        private const float TeamWipeSeconds = 3f;
        private float _teamWipeTimer;

        // Other players' cubes, by player id
        private readonly Dictionary<int, RemotePlayer> _remotePlayers = new();

        // Player ids in lobby order when the run started, used to pick each remote player's color
        private readonly List<int> _runPlayerIds = new();

        private bool _isMultiplayerRun;
        private int _localPlayerId = -1;

        // Position sending: at most 30 times per second, only when something changed
        // (plus a slow keep-alive so a lost "I stopped" message gets corrected)
        private const float KeepAliveSeconds = 0.25f;
        private float _positionSendTimer;
        private float _timeSinceLastSend;
        private ushort _positionSequence;
        private Vector2 _lastSentPosition;
        private Vector2 _lastSentVelocity;

        private Texture2D _pixel;
        private SpriteFont _hudFont;

        // Singleplayer: how long the player has been dead. The game over screen waits a moment
        // so the death can be seen.
        private const float DeathPauseSeconds = 1f;
        private float _timeSinceDeath;

        public TileSet TileSet { get; private set; }
        public Room CurrentRoom { get; private set; }
        public Camera Camera { get; } = new Camera();

        // Turned off by the room editor, which moves the camera itself
        public bool CameraFollowsPlayer { get; set; } = true;

        public bool IsMultiplayerRun => _isMultiplayerRun;

        public Difficulty Difficulty { get; private set; } = Difficulty.Normal;

        public Client Client => _client;

        public GameManager(GameSettings settings)
        {
            _settings = settings;
            _server = new Server();
            _client = new Client();

            _client.PositionsReceived += OnPositionsReceived;
            _client.ShotReceived += OnShotReceived;
            _client.Disconnected += _ => _remotePlayers.Clear();
        }

        public void LoadContent(
            GraphicsDevice graphicsDevice,
            ContentManager content)
        {
            _pixel = new Texture2D(graphicsDevice, 1, 1);
            _pixel.SetData(new[] { Color.White });

            _hudFont = content.Load<SpriteFont>("Fonts/MenuFont");
            TileSet = TileSet.Load();
            _encounters = new EncounterManager(CombatData.Load());

            _combatSync = new CombatSync(_client, _encounters);
            _combatSync.PlayerHealthReceived += OnPlayerHealthReceived;
        }

        // Called from the menu when a new run begins (singleplayer, or when the lobby countdown ends).
        // hostRoom is the room the host sent; null or without rows = load Data/Rooms/start.json locally.
        public void StartRun(Difficulty difficulty, RoomData hostRoom = null)
        {
            Difficulty = difficulty;

            _remotePlayers.Clear();
            _runPlayerIds.Clear();
            _projectiles.Clear();
            _deadPlayers.Clear();
            _timeSinceDeath = 0f;
            _positionSendTimer = 0f;
            _timeSinceLastSend = 0f;
            _lastSentHealth = -1;
            _otherLivingPlayers.Clear();
            _teamWipeTimer = TeamWipeSeconds;

            LobbyState lobby = _client.Lobby;
            _isMultiplayerRun = lobby != null && _client.IsConnected;

            int slot = 0;
            if (_isMultiplayerRun)
            {
                _runPlayerIds.AddRange(lobby.PlayerIds);
                _localPlayerId = lobby.LocalPlayerId;
                _isHost = lobby.IsHost;
                slot = lobby.LocalPlayerIndex;
            }
            else
            {
                _localPlayerId = -1;
                _isHost = false;
            }

            CurrentRoom = CreateRoomFromHost(hostRoom)
                ?? RoomStorage.Load(StartRoomName, TileSet)
                ?? CreateFallbackRoom();

            _localPlayer = new Player(CurrentRoom.GetSpawnPosition(slot, Player.Size), GetSlotColor(slot));

            if (_isMultiplayerRun)
                _combatSync.Start();
            else
                _combatSync.Stop();

            ResetEncounters();
            CameraFollowsPlayer = true;
            UpdateCamera();

            // Tell the others where we are right away instead of waiting for the first send interval
            if (_isMultiplayerRun)
                SendLocalPosition();
        }

        // Leaving a run from the pause menu (or because the host left)
        public void EndRun()
        {
            LeaveLobby();
            ClearRun();
        }

        // Forgets the run. Also used on its own when a multiplayer run ends for everyone (team wipe)
        // and we're back in the lobby, still connected.
        public void ClearRun()
        {
            _combatSync.Stop();
            _isMultiplayerRun = false;
            _isHost = false;
            _localPlayerId = -1;
            _runPlayerIds.Clear();
            _remotePlayers.Clear();
            _deadPlayers.Clear();
            _encounters.Reset(null, EncounterRole.Off, null);
            CurrentRoom = null;
            _localPlayer = null;
            _projectiles.Clear();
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

            // Everyone plays in the host's copy of the start room (with its combat zones),
            // so edited rooms don't need copying around
            _server.StartRoomProvider = () =>
            {
                Room room = RoomStorage.Load(StartRoomName, TileSet);
                if (room == null)
                    return null;

                return new RoomData(
                    room.Name,
                    room.ToRows(),
                    room.ZoneRowsOrNull() ?? Array.Empty<string>(),
                    room.GetSavedZoneSettings()); // empty when there are no zones
            };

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

        // acceptInput is false while the window isn't focused, so keys don't get stuck held down.
        // screenScale is the menu scale matrix, needed to turn the mouse position into a world position.
        public void Update(GameTime gameTime, bool acceptInput, Matrix screenScale)
        {
            if (CurrentRoom == null)
                return;

            float deltaTime = (float)gameTime.ElapsedGameTime.TotalSeconds;

            if (_localPlayer.IsDead)
                _timeSinceDeath += deltaTime;

            if (acceptInput)
            {
                MouseState mouse = Mouse.GetState();
                Vector2 mouseWorld = MouseToWorld(mouse, screenScale);

                Projectile shot = _localPlayer.Update(gameTime, CurrentRoom, _settings.AimMode, mouseWorld, mouse);
                if (shot != null)
                {
                    _projectiles.Add(shot);

                    // Let the other players see it
                    if (_isMultiplayerRun && _client.IsConnected)
                        SendShot(shot);
                }
            }
            else
            {
                _localPlayer.Stop();
            }

            // Singleplayer fights wait while the window is unfocused or the editor is open.
            // In multiplayer the world can't pause for everyone, so they always run.
            if (acceptInput || _isMultiplayerRun)
            {
                CollectOtherLivingPlayers();
                _encounters.Update(deltaTime, _otherLivingPlayers);
            }

            if (_isMultiplayerRun && _client.IsConnected)
            {
                _combatSync.Update(deltaTime);
                SendHealthIfChanged();
                UpdateTeamWipe(deltaTime);
            }

            UpdateProjectiles(deltaTime);

            foreach (RemotePlayer remote in _remotePlayers.Values)
                remote.Update(gameTime);

            if (_isMultiplayerRun && _client.IsConnected)
                UpdatePositionSending(deltaTime);

            UpdateCamera();
        }

        // True once the singleplayer death pause is over; Game1 then opens the game over screen.
        // In multiplayer a dead player waits for the next floor instead (revive isn't built yet).
        public bool IsGameOver =>
            !_isMultiplayerRun && _localPlayer != null && _localPlayer.IsDead && _timeSinceDeath >= DeathPauseSeconds;

        // Multiplayer: everyone is dead. Every player works this out from the health messages; Game1 shows
        // the "Team wiped" screen until the host's return to the lobby arrives.
        public bool IsTeamWiped =>
            _isMultiplayerRun && _localPlayer != null && _localPlayer.IsDead && _otherLivingPlayers.Count == 0;

        private void CollectOtherLivingPlayers()
        {
            _otherLivingPlayers.Clear();
            foreach (RemotePlayer remote in _remotePlayers.Values)
            {
                if (!_deadPlayers.Contains(remote.Id))
                    _otherLivingPlayers.Add(remote.Center);
            }
        }

        private void SendHealthIfChanged()
        {
            if (_localPlayer.Health == _lastSentHealth)
                return;

            _lastSentHealth = _localPlayer.Health;
            _combatSync.SendHealth(_localPlayer.Health);
        }

        // Kept by player id, so it also covers players whose first position hasn't arrived yet
        private void OnPlayerHealthReceived(int playerId, int health)
        {
            if (health <= 0)
                _deadPlayers.Add(playerId);
            else
                _deadPlayers.Remove(playerId);
        }

        // Host: a moment after the team wipe, sends everyone back to the lobby
        private void UpdateTeamWipe(float deltaTime)
        {
            if (!_isHost || !IsTeamWiped)
                return;

            // Counts down once; the request is sent the frame it reaches zero
            if (_teamWipeTimer > 0f)
            {
                _teamWipeTimer -= deltaTime;
                if (_teamWipeTimer <= 0f)
                    _client.RequestReturnToLobby();
            }
        }

        // Called while the singleplayer pause menu is open (the world is frozen, but held input must be dropped)
        public void StopLocalPlayer()
        {
            _localPlayer?.Stop();
        }

        private void UpdateProjectiles(float deltaTime)
        {
            foreach (Projectile projectile in _projectiles)
            {
                projectile.Update(deltaTime, CurrentRoom);
                if (projectile.IsAlive && !projectile.IsCosmetic && _encounters.TryHit(projectile))
                    projectile.Kill();
            }

            _projectiles.RemoveAll(p => !p.IsAlive);
        }

        // Every combat zone in the current room becomes un-fought again and all enemies and barriers go away.
        // Used for new runs, room changes and the editor.
        public void ResetEncounters()
        {
            EncounterRole role = _isMultiplayerRun && !_isHost ? EncounterRole.Mirror : EncounterRole.Authority;
            _encounters.Reset(CurrentRoom, role, _localPlayer);
        }

        private void SendShot(Projectile shot)
        {
            Vector2 direction = Vector2.Normalize(shot.Velocity);
            float speed = shot.Velocity.Length();

            _client.SendShot(
                shot.Center.X, shot.Center.Y,
                direction.X, direction.Y,
                speed, speed * shot.Lifetime);
        }

        // Another player fired: spawn a copy of their bullet so we see it too
        private void OnShotReceived(RemoteShot shot)
        {
            if (!_isMultiplayerRun || CurrentRoom == null || shot.PlayerId == _localPlayerId || shot.Speed <= 0f)
                return;

            var direction = new Vector2(shot.DirectionX, shot.DirectionY);
            Color color = GetSlotColor(_runPlayerIds.IndexOf(shot.PlayerId));

            _projectiles.Add(new Projectile(
                new Vector2(shot.X, shot.Y), direction * shot.Speed, shot.Range / shot.Speed, color, damage: 0)
            {
                IsCosmetic = true,
            });
        }

        // Window pixels -> 1920x1080 virtual screen -> world
        private Vector2 MouseToWorld(MouseState mouse, Matrix screenScale)
        {
            Vector2 screen = Vector2.Transform(new Vector2(mouse.X, mouse.Y), Matrix.Invert(screenScale));
            return Camera.ScreenToWorld(screen);
        }

        // Sends at most 30 times per second, and only when the position or velocity changed.
        // The keep-alive re-sends now and then in case the last message was lost.
        private void UpdatePositionSending(float deltaTime)
        {
            _positionSendTimer += deltaTime;
            _timeSinceLastSend += deltaTime;

            if (_positionSendTimer < Server.PositionSendInterval)
                return;

            bool changed = _localPlayer.Position != _lastSentPosition || _localPlayer.Velocity != _lastSentVelocity;
            if (changed || _timeSinceLastSend >= KeepAliveSeconds)
                SendLocalPosition();
        }

        private void SendLocalPosition()
        {
            _positionSendTimer = 0f;
            _timeSinceLastSend = 0f;
            _positionSequence++;
            _lastSentPosition = _localPlayer.Position;
            _lastSentVelocity = _localPlayer.Velocity;

            _client.SendPosition(
                _positionSequence,
                _localPlayer.Position.X, _localPlayer.Position.Y,
                _localPlayer.Velocity.X, _localPlayer.Velocity.Y);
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
                remote.Draw(spriteBatch, _pixel, _deadPlayers.Contains(remote.Id));

            _encounters.Draw(spriteBatch, _pixel);

            foreach (Projectile projectile in _projectiles)
                projectile.Draw(spriteBatch, _pixel);

            // Local player last so it's always drawn on top
            _localPlayer.Draw(spriteBatch, _pixel);
        }

        // Screen-space overlay (health bar). Drawn on the 1920x1080 virtual screen, after the world.
        public void DrawHud(SpriteBatch spriteBatch, Matrix screenScale)
        {
            if (_localPlayer == null || CurrentRoom == null)
                return;

            var bar = new Rectangle(30, 30, 360, 34);
            float fraction = MathHelper.Clamp(_localPlayer.Health / (float)_localPlayer.MaxHealth, 0f, 1f);
            var fill = new Rectangle(bar.X, bar.Y, (int)(bar.Width * fraction), bar.Height);

            // Red when healthy, darker as it drops
            Color fillColor = Color.Lerp(new Color(120, 25, 25), new Color(215, 55, 55), fraction);

            spriteBatch.Begin(transformMatrix: screenScale);

            spriteBatch.Draw(_pixel, new Rectangle(bar.X - 3, bar.Y - 3, bar.Width + 6, bar.Height + 6), Color.Black * 0.75f);
            spriteBatch.Draw(_pixel, bar, new Color(40, 40, 45));
            spriteBatch.Draw(_pixel, fill, fillColor);

            string text = $"{_localPlayer.Health} / {_localPlayer.MaxHealth}";
            const float scale = 0.7f;
            Vector2 size = _hudFont.MeasureString(text) * scale;
            var position = new Vector2(bar.Center.X - size.X / 2f, bar.Center.Y - size.Y / 2f);
            spriteBatch.DrawString(_hudFont, text, position + Vector2.One, Color.Black, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
            spriteBatch.DrawString(_hudFont, text, position, Color.White, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);

            spriteBatch.End();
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
                var reported = new Vector2(position.X, position.Y);
                var velocity = new Vector2(position.VelocityX, position.VelocityY);

                if (_remotePlayers.TryGetValue(position.PlayerId, out RemotePlayer remote))
                    remote.ApplyUpdate(position.Sequence, reported, velocity);
                else
                    _remotePlayers[position.PlayerId] = new RemotePlayer(
                        position.PlayerId, position.Sequence, reported, velocity,
                        GetSlotColor(_runPlayerIds.IndexOf(position.PlayerId)));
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
            _projectiles.Clear();
            ResetEncounters();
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

        // Builds the room the host sent. Returns null if there isn't one or it looks broken.
        private Room CreateRoomFromHost(RoomData data)
        {
            IReadOnlyList<string> rows = data?.Rows;
            if (rows == null || rows.Count == 0 || rows.Count > Room.MaxSize)
                return null;

            foreach (string row in rows)
            {
                if (row == null || row.Length > Room.MaxSize)
                    return null;
            }

            string roomName = RoomStorage.IsValidName(data.Name) ? data.Name : StartRoomName;
            Room room = Room.FromRows(roomName, rows, TileSet);
            room.LoadZones(data.ZoneRows, data.ZoneSettings);
            return room;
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
