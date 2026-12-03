using System;
using System.Collections.Generic;
using System.Net;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;

namespace MyKeyA.UI
{
    // Keeps track of which menu is open, handles navigating between menus
    // and updates/draws the active menu. UI elements are created by SetupUI.
    internal class MenuManager : IDisposable
    {
        internal enum MenuState
        {
            None,
            MainMenu,
            Gamemode,
            Difficulty,
            Settings,
            ExitConfirm,
            Multiplayer,
            Join,
            Lobby,
            Playing,
            Paused,
            GameOver,
            TeamWiped,
        }

        // Menus are laid out on a virtual resolution, then scaled and centered to fit the window
        public const int VirtualWidth = 1920;
        public const int VirtualHeight = 1080;

        private static readonly Color TextColor = Color.Black;
        private static readonly Color MutedTextColor = new Color(120, 120, 110);
        private static readonly Color SlotColor = new Color(235, 235, 228);

        private static readonly Dictionary<MenuState, (string Text, float CenterY)> Titles = new()
        {
            { MenuState.MainMenu, ("MY (KEY) A", 280f) },
            { MenuState.Gamemode, ("Gamemode", 280f) },
            { MenuState.Difficulty, ("Difficulty", 280f) },
            { MenuState.ExitConfirm, ("Exit game?", 280f) },
            { MenuState.Multiplayer, ("Multiplayer", 280f) },
            { MenuState.Join, ("Join Lobby", 280f) },
            { MenuState.Settings, ("Settings", 170f) },
            { MenuState.Lobby, ("Lobby", 140f) },
            { MenuState.Paused, ("Paused", 280f) },
            { MenuState.GameOver, ("You died", 280f) },
            { MenuState.TeamWiped, ("Team wiped", 280f) },
        };

        // Previously opened menus, so Back always returns to where the player came from
        private readonly Stack<MenuState> _history = new();

        private SetupUI _setupUI;
        private GameManager _gameManager;
        private GameSettings _settings;
        private GraphicsDevice _graphicsDevice;

        private SpriteFont _titleFont;
        private SpriteFont _menuFont;
        private Texture2D _pixel;

        private Matrix _scaleMatrix = Matrix.Identity;
        private Point _lastViewportSize;

        // Host only: the network addresses the lobby code can point to
        private List<(string NetworkName, IPAddress Address)> _networks = new();
        private int _networkIndex;

        public MenuState CurrentMenu { get; private set; } = MenuState.MainMenu;

        public bool IsPlaying => CurrentMenu == MenuState.Playing;

        // True from the start of a run until the player leaves it, also while the pause menu
        // (or Settings opened from it) is showing
        public bool IsInRun { get; private set; }

        // The pause and game over menus are drawn on top of the game world
        public bool ShowsWorldBehindMenu =>
            CurrentMenu == MenuState.Paused || CurrentMenu == MenuState.GameOver || CurrentMenu == MenuState.TeamWiped;

        // Shown on the Multiplayer and Join screens (errors, "Joining lobby...")
        public string StatusMessage { get; set; } = "";

        public string CurrentLobbyCode => _networks.Count == 0
            ? ""
            : LobbyCode.Encode(_networks[_networkIndex].Address, Server.DefaultPort);

        public string CurrentNetworkName => _networks.Count == 0 ? "" : _networks[_networkIndex].NetworkName;

        public bool HasMultipleNetworks => _networks.Count > 1;

        public void LoadContent(
            GraphicsDevice graphicsDevice,
            ContentManager content,
            Game1 game,
            GameManager gameManager,
            GameSettings settings)
        {
            _graphicsDevice = graphicsDevice;
            _gameManager = gameManager;
            _settings = settings;

            _titleFont = content.Load<SpriteFont>("Fonts/TitleFont");
            _menuFont = content.Load<SpriteFont>("Fonts/MenuFont");

            _pixel = new Texture2D(graphicsDevice, 1, 1);
            _pixel.SetData(new[] { Color.White });

            _setupUI = new SetupUI(game, gameManager, this, settings);
            _setupUI.InitButtons(_menuFont, _pixel);

            UpdateScaleMatrix();
        }

        // --- Navigation --- //

        public void OpenMenu(MenuState menu)
        {
            _history.Push(CurrentMenu);
            CurrentMenu = menu;
            StatusMessage = "";

            if (menu == MenuState.Lobby)
            {
                _networks = LobbyCode.GetLocalAddresses();
                _networkIndex = 0;
            }

            _setupUI.OnMenuOpened(menu);
        }

        public void Back()
        {
            if (_history.Count > 0)
                CurrentMenu = _history.Pop();
        }

        // Goes back through the history until the given menu is reached
        public void ReturnTo(MenuState menu)
        {
            while (CurrentMenu != menu && _history.Count > 0)
                CurrentMenu = _history.Pop();

            CurrentMenu = menu;
        }

        public void StartGame()
        {
            _history.Clear();
            CurrentMenu = MenuState.Playing;
            IsInRun = true;
        }

        public void LeaveRun()
        {
            _history.Clear();
            CurrentMenu = MenuState.MainMenu;
            IsInRun = false;
        }

        // Multiplayer team wipe: straight to the lobby screen, with Main menu > Multiplayer behind it
        // so "Leave" works as usual
        public void ReturnToLobbyFromRun()
        {
            LeaveRun();
            OpenMenu(MenuState.Multiplayer);
            OpenMenu(MenuState.Lobby);
        }

        public void NextNetwork()
        {
            if (_networks.Count > 0)
                _networkIndex = (_networkIndex + 1) % _networks.Count;
        }

        // --- Update --- //

        // isActive: whether the game window has focus. The mouse is read globally, so without this check
        // clicks in another window on top of the game would press buttons underneath.
        public void Update(GameTime gameTime, bool isActive)
        {
            UpdateScaleMatrix();

            MenuState menu = CurrentMenu;
            _setupUI.RefreshDynamicElements(menu);

            if (!isActive)
                return;

            foreach (TextBox textBox in _setupUI.GetTextBoxes(menu))
                textBox.Update(gameTime);

            foreach (Button button in _setupUI.GetButtons(menu))
                button.Update();
        }

        public void HandleTextInput(TextInputEventArgs e)
        {
            foreach (TextBox textBox in _setupUI.GetTextBoxes(CurrentMenu))
                textBox.HandleTextInput(e);
        }

        // Scales the 1920x1080 virtual screen to the window. Also used to draw the game world.
        public Matrix ScaleMatrix => _scaleMatrix;

        // Recalculates the scale when the window size changes (e.g. toggling fullscreen)
        public void UpdateScaleMatrix()
        {
            Viewport viewport = _graphicsDevice.Viewport;
            Point size = new Point(viewport.Width, viewport.Height);

            if (size == _lastViewportSize)
                return;

            _lastViewportSize = size;

            float scale = Math.Min(size.X / (float)VirtualWidth, size.Y / (float)VirtualHeight);
            float offsetX = (size.X - VirtualWidth * scale) / 2f;
            float offsetY = (size.Y - VirtualHeight * scale) / 2f;

            _scaleMatrix = Matrix.CreateScale(scale, scale, 1f) * Matrix.CreateTranslation(offsetX, offsetY, 0f);
            _setupUI.SetScaleMatrix(_scaleMatrix);
        }

        // --- Draw --- //

        public void Draw(SpriteBatch spriteBatch)
        {
            spriteBatch.Begin(transformMatrix: _scaleMatrix);

            // Pause / game over: fade the game world behind it (oversized so it also covers the letterbox bars)
            if (ShowsWorldBehindMenu)
                spriteBatch.Draw(_pixel, new Rectangle(-VirtualWidth, -VirtualHeight, VirtualWidth * 3, VirtualHeight * 3), Color.White * 0.7f);

            if (Titles.TryGetValue(CurrentMenu, out var title))
                DrawCentered(spriteBatch, _titleFont, title.Text, title.CenterY, TextColor);

            switch (CurrentMenu)
            {
                case MenuState.Settings:
                    DrawSettings(spriteBatch);
                    break;

                case MenuState.Multiplayer:
                    DrawCentered(spriteBatch, _menuFont, StatusMessage, 700f, MutedTextColor);
                    break;

                case MenuState.Join:
                    DrawCentered(spriteBatch, _menuFont, "Enter the lobby code from the host", 380f, MutedTextColor);
                    DrawCentered(spriteBatch, _menuFont, StatusMessage, 720f, MutedTextColor);
                    break;

                case MenuState.Lobby:
                    DrawLobby(spriteBatch);
                    break;

                case MenuState.TeamWiped:
                    DrawCentered(spriteBatch, _menuFont, "Everyone is down. Back to the lobby...", 420f, MutedTextColor);
                    break;

                case MenuState.Paused:
                    if (_gameManager.IsMultiplayerRun)
                        DrawCentered(spriteBatch, _menuFont, "The game keeps running for the other players", 700f, MutedTextColor);
                    break;
            }

            foreach (Button button in _setupUI.GetButtons(CurrentMenu))
                button.Draw(spriteBatch);

            foreach (TextBox textBox in _setupUI.GetTextBoxes(CurrentMenu))
                textBox.Draw(spriteBatch);

            spriteBatch.End();
        }

        private void DrawSettings(SpriteBatch spriteBatch)
        {
            const float labelX = 560f;
            const float valueCenterX = 1180f;

            DrawLabel(spriteBatch, "Player name", labelX, 330f);

            DrawLabel(spriteBatch, "Master volume", labelX, 420f);
            DrawCenteredAt(spriteBatch, _menuFont, $"{_settings.MasterVolume}%", valueCenterX, 420f, TextColor);

            DrawLabel(spriteBatch, "Music volume", labelX, 500f);
            DrawCenteredAt(spriteBatch, _menuFont, $"{_settings.MusicVolume}%", valueCenterX, 500f, TextColor);

            DrawLabel(spriteBatch, "Sound effects", labelX, 580f);
            DrawCenteredAt(spriteBatch, _menuFont, $"{_settings.SfxVolume}%", valueCenterX, 580f, TextColor);

            DrawLabel(spriteBatch, "Display", labelX, 660f);

            DrawLabel(spriteBatch, "Aiming", labelX, 740f);
        }

        private void DrawLobby(SpriteBatch spriteBatch)
        {
            LobbyState lobby = _gameManager.Client.Lobby;

            if (lobby == null)
            {
                DrawCentered(spriteBatch, _menuFont, "Connecting to lobby...", 470f, MutedTextColor);
                return;
            }

            if (lobby.IsHost)
                DrawCentered(spriteBatch, _menuFont, $"Lobby code:  {CurrentLobbyCode}", 240f, TextColor);
            else
                DrawCentered(spriteBatch, _menuFont, "Waiting for the host to start the game", 260f, MutedTextColor);

            // Player slots
            for (int i = 0; i < Server.MaxPlayers; i++)
            {
                Rectangle slot = new Rectangle(660, 370 + i * 55, 600, 48);
                spriteBatch.Draw(_pixel, slot, SlotColor);

                string text;
                Color color;

                if (i < lobby.PlayerCount)
                {
                    text = $"{i + 1}.  {lobby.PlayerNames[i]}";
                    if (i == 0) text += "  (Host)";
                    if (i == lobby.LocalPlayerIndex) text += "  (You)";
                    color = TextColor;
                }
                else
                {
                    text = "Open slot";
                    color = MutedTextColor;
                }

                DrawLabel(spriteBatch, text, slot.X + 20, slot.Center.Y, color);
            }

            string countText = $"{lobby.PlayerCount}/{Server.MaxPlayers} players";
            if (!lobby.CanStart)
                countText += $"  -  at least {Server.MinPlayersToStart} needed to start";
            DrawCentered(spriteBatch, _menuFont, countText, 610f, MutedTextColor);

            // Other players can see the difficulty, only the host has the toggle button
            if (!lobby.IsHost)
                DrawCentered(spriteBatch, _menuFont, $"Difficulty: {lobby.Difficulty}", 690f, TextColor);

            if (lobby.IsCountingDown)
            {
                int seconds = Math.Max(1, (int)MathF.Ceiling(lobby.Countdown));
                DrawCentered(spriteBatch, _titleFont, $"Starting in {seconds}", 865f, TextColor);
            }
        }

        private void DrawLabel(SpriteBatch spriteBatch, string text, float x, float centerY, Color? color = null)
        {
            Vector2 size = _menuFont.MeasureString(text);
            spriteBatch.DrawString(_menuFont, text, new Vector2(x, centerY - size.Y / 2f), color ?? TextColor);
        }

        private static void DrawCentered(SpriteBatch spriteBatch, SpriteFont font, string text, float centerY, Color color)
        {
            DrawCenteredAt(spriteBatch, font, text, VirtualWidth / 2f, centerY, color);
        }

        private static void DrawCenteredAt(SpriteBatch spriteBatch, SpriteFont font, string text, float centerX, float centerY, Color color)
        {
            if (string.IsNullOrEmpty(text))
                return;

            Vector2 size = font.MeasureString(text);
            spriteBatch.DrawString(font, text, new Vector2(centerX - size.X / 2f, centerY - size.Y / 2f), color);
        }

        public void Dispose()
        {
            _pixel?.Dispose();
        }
    }
}
