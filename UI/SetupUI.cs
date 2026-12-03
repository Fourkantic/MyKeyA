using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.Json;
using MenuState = MyKeyA.UI.MenuManager.MenuState;

namespace MyKeyA.UI
{
    // This class handles the creation, positioning, and event mapping
    // of all user interface elements (buttons, text boxes) for the game.
    internal class SetupUI
    {
        private readonly Game1 _game;
        private readonly GameManager _gameManager;
        private readonly MenuManager _menuManager;
        private readonly GameSettings _settings;

        // Which elements are shown on which menu screen
        private readonly Dictionary<MenuState, Button[]> _menuButtons = new();
        private readonly Dictionary<MenuState, TextBox[]> _menuTextBoxes = new();

        private readonly List<Button> _allButtons = new();
        private readonly List<TextBox> _allTextBoxes = new();

        // --- UI element variables --- //
        // Assigned through reflection in InitButtons, based on the Id in Data/buttons.json
        // Ex: "PlayButton" -> "_playButton"

        // Main Menu
        internal Button _playButton;
        internal Button _settingsButton;
        internal Button _exitButton;

        // Gamemode menu
        internal Button _singlePlayerButton;
        internal Button _multiplayerButton;
        /// backButton

        // Difficulty menu
        internal Button _normalButton;
        internal Button _hardButton;
        /// backButton

        // Exit confirmation
        internal Button _exitYesButton;
        internal Button _exitNoButton;

        // Multiplayer menu
        internal Button _hostButton;
        internal Button _joinButton;
        /// backButton

        // Join menu
        internal TextBox _lobbyCodeTextBox;
        internal Button _pasteCodeButton;
        internal Button _joinLobbyButton;
        internal Button _joinBackButton;

        // Lobby
        internal Button _copyCodeButton;
        internal Button _switchNetworkButton;
        internal Button _difficultyToggleButton;
        internal Button _startGameButton;
        internal Button _leaveLobbyButton;

        // Settings Menu
        internal TextBox _nameTextBox;
        internal Button _masterDownButton;
        internal Button _masterUpButton;
        internal Button _musicDownButton;
        internal Button _musicUpButton;
        internal Button _sfxDownButton;
        internal Button _sfxUpButton;
        internal Button _fullscreenButton;
        internal Button _aimModeButton;
        internal Button _settingsBackButton;

        // Pause menu (Esc while playing)
        internal Button _resumeButton;
        internal Button _pauseSettingsButton;
        internal Button _leaveGameButton;

        // Game over (singleplayer death)
        internal Button _tryAgainButton;
        internal Button _gameOverMenuButton;

        // Other buttons
        internal Button _backButton;

        public SetupUI(Game1 game, GameManager gameManager, MenuManager menuManager, GameSettings settings)
        {
            _game = game;
            _gameManager = gameManager;
            _menuManager = menuManager;
            _settings = settings;
        }

        // Initially creates and sets positions for all UI elements in the game
        public void InitButtons(SpriteFont font, Texture2D buttonTexture)
        {
            string jsonPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Data", "buttons.json");
            string jsonString = File.ReadAllText(jsonPath);
            UIConfig config = JsonSerializer.Deserialize<UIConfig>(jsonString);

            foreach (var btn in config.Buttons)
            {
                Rectangle rect = new Rectangle(btn.X, btn.Y, btn.Width, btn.Height);
                Color bg = btn.GetColor(btn.BackgroundColor, Color.White);
                Color fg = btn.GetColor(btn.TextColor, Color.Black);
                Color hov = btn.GetColor(btn.HoverColor, Color.Gray);

                Button newButton = new Button(rect, btn.Text, font, buttonTexture, backgroundColor: bg, textColor: fg, hoverColor: hov);

                if (AssignField(btn.Id, newButton))
                    _allButtons.Add(newButton);
            }

            foreach (var box in config.TextBoxes)
            {
                Rectangle rect = new Rectangle(box.X, box.Y, box.Width, box.Height);
                TextBox newTextBox = new TextBox(rect, box.Text, font, buttonTexture);

                if (AssignField(box.Id, newTextBox))
                    _allTextBoxes.Add(newTextBox);
            }

            ValidateFields();

            // Map standard Action logic to each element
            SetupButtonActions();
            SetupTextBoxes();
            SetupNetworkEvents();
            GroupByMenu();
        }

        public IReadOnlyList<Button> GetButtons(MenuState menu)
        {
            return _menuButtons.TryGetValue(menu, out Button[] buttons)
                ? buttons
                : Array.Empty<Button>();
        }

        public IReadOnlyList<TextBox> GetTextBoxes(MenuState menu)
        {
            return _menuTextBoxes.TryGetValue(menu, out TextBox[] boxes)
                ? boxes
                : Array.Empty<TextBox>();
        }

        // Called when the window size changes so mouse clicks keep lining up with the scaled menu
        public void SetScaleMatrix(Matrix scaleMatrix)
        {
            foreach (Button button in _allButtons)
                button.ScaleMatrix = scaleMatrix;

            foreach (TextBox textBox in _allTextBoxes)
                textBox.ScaleMatrix = scaleMatrix;
        }

        // Called by MenuManager whenever a menu is opened
        public void OnMenuOpened(MenuState menu)
        {
            switch (menu)
            {
                case MenuState.Join:
                    _lobbyCodeTextBox.IsFocused = true;
                    break;

                case MenuState.Lobby:
                    _copyCodeButton.SetText("Copy code");
                    break;

                case MenuState.Settings:
                    _nameTextBox.SetText(_settings.PlayerName);
                    break;
            }
        }

        // Updates button text / enabled / visible state for the current menu, once per frame
        public void RefreshDynamicElements(MenuState menu)
        {
            switch (menu)
            {
                case MenuState.Settings:
                    _fullscreenButton.SetText(_settings.Fullscreen ? "Fullscreen: On" : "Fullscreen: Off");
                    _aimModeButton.SetText(_settings.AimMode == AimMode.Mouse ? "Aim: Mouse" : "Aim: Arrow keys");
                    _masterDownButton.IsEnabled = _settings.MasterVolume > 0;
                    _masterUpButton.IsEnabled = _settings.MasterVolume < 100;
                    _musicDownButton.IsEnabled = _settings.MusicVolume > 0;
                    _musicUpButton.IsEnabled = _settings.MusicVolume < 100;
                    _sfxDownButton.IsEnabled = _settings.SfxVolume > 0;
                    _sfxUpButton.IsEnabled = _settings.SfxVolume < 100;
                    break;

                case MenuState.Join:
                    bool connecting = _gameManager.Client.IsConnecting;
                    _joinLobbyButton.IsEnabled = !connecting && _lobbyCodeTextBox.Text.Length > 0;
                    _joinLobbyButton.SetText(connecting ? "Joining..." : "Join");
                    break;

                case MenuState.Lobby:
                    RefreshLobbyElements();
                    break;
            }
        }

        private void RefreshLobbyElements()
        {
            LobbyState lobby = _gameManager.Client.Lobby;
            bool isHost = lobby?.IsHost == true;
            bool countingDown = lobby?.IsCountingDown == true;

            _copyCodeButton.IsVisible = isHost;

            _switchNetworkButton.IsVisible = isHost && _menuManager.HasMultipleNetworks;
            _switchNetworkButton.SetText("Network: " + Shorten(_menuManager.CurrentNetworkName, 10));

            _difficultyToggleButton.IsVisible = isHost;
            _difficultyToggleButton.IsEnabled = !countingDown;
            if (lobby != null)
                _difficultyToggleButton.SetText($"Difficulty: {lobby.Difficulty}");

            _startGameButton.IsVisible = isHost;
            _startGameButton.IsEnabled = countingDown || lobby?.CanStart == true;
            _startGameButton.SetText(countingDown ? "Cancel" : "Start Game");
        }

        // This defines what code runs when a user clicks the specified button
        private void SetupButtonActions()
        {
            // Main menu
            _playButton.OnClick = () => _menuManager.OpenMenu(MenuState.Gamemode);
            _settingsButton.OnClick = () => _menuManager.OpenMenu(MenuState.Settings);
            _exitButton.OnClick = () => _menuManager.OpenMenu(MenuState.ExitConfirm);

            // Gamemode
            _singlePlayerButton.OnClick = () => _menuManager.OpenMenu(MenuState.Difficulty);
            _multiplayerButton.OnClick = () => _menuManager.OpenMenu(MenuState.Multiplayer);

            // Difficulty (singleplayer)
            _normalButton.OnClick = () => StartGame(Difficulty.Normal);
            _hardButton.OnClick = () => StartGame(Difficulty.Hard);

            // Exit confirmation
            _exitYesButton.OnClick = () => _game.Exit();
            _exitNoButton.OnClick = () => _menuManager.Back();

            // Multiplayer
            _hostButton.OnClick = () =>
            {
                if (_gameManager.HostLobby(_settings.DisplayName, out string error))
                    _menuManager.OpenMenu(MenuState.Lobby);
                else
                    _menuManager.StatusMessage = error;
            };
            _joinButton.OnClick = () => _menuManager.OpenMenu(MenuState.Join);

            // Join
            _pasteCodeButton.OnClick = () =>
            {
                _lobbyCodeTextBox.SetText("");
                _lobbyCodeTextBox.Paste(LobbyCode.Format(Clipboard.GetText()));
                _lobbyCodeTextBox.IsFocused = true;
            };
            _joinLobbyButton.OnClick = TryJoinLobby;
            _joinBackButton.OnClick = () =>
            {
                _gameManager.LeaveLobby(); // cancels a join in progress
                _menuManager.Back();
            };

            // Lobby
            _copyCodeButton.OnClick = () =>
            {
                if (Clipboard.SetText(_menuManager.CurrentLobbyCode))
                    _copyCodeButton.SetText("Copied!");
            };
            _switchNetworkButton.OnClick = () =>
            {
                _menuManager.NextNetwork();
                _copyCodeButton.SetText("Copy code");
            };
            _difficultyToggleButton.OnClick = () =>
            {
                LobbyState lobby = _gameManager.Client.Lobby;
                if (lobby == null) return;

                _gameManager.Client.SetDifficulty(
                    lobby.Difficulty == Difficulty.Normal ? Difficulty.Hard : Difficulty.Normal);
            };
            _startGameButton.OnClick = () =>
            {
                if (_gameManager.Client.Lobby?.IsCountingDown == true)
                    _gameManager.Client.CancelStart();
                else
                    _gameManager.Client.RequestStart();
            };
            _leaveLobbyButton.OnClick = () =>
            {
                _gameManager.LeaveLobby();
                _menuManager.ReturnTo(MenuState.Multiplayer);
            };

            // Settings
            _masterDownButton.OnClick = () => ChangeVolume(v => _settings.MasterVolume = GameSettings.StepVolume(_settings.MasterVolume, v), -1);
            _masterUpButton.OnClick = () => ChangeVolume(v => _settings.MasterVolume = GameSettings.StepVolume(_settings.MasterVolume, v), 1);
            _musicDownButton.OnClick = () => ChangeVolume(v => _settings.MusicVolume = GameSettings.StepVolume(_settings.MusicVolume, v), -1);
            _musicUpButton.OnClick = () => ChangeVolume(v => _settings.MusicVolume = GameSettings.StepVolume(_settings.MusicVolume, v), 1);
            _sfxDownButton.OnClick = () => ChangeVolume(v => _settings.SfxVolume = GameSettings.StepVolume(_settings.SfxVolume, v), -1);
            _sfxUpButton.OnClick = () => ChangeVolume(v => _settings.SfxVolume = GameSettings.StepVolume(_settings.SfxVolume, v), 1);

            _fullscreenButton.OnClick = () =>
            {
                _settings.Fullscreen = !_settings.Fullscreen;
                _game.ApplyDisplayMode();
                _settings.Save();
            };
            _aimModeButton.OnClick = () =>
            {
                _settings.AimMode = _settings.AimMode == AimMode.Mouse ? AimMode.ArrowKeys : AimMode.Mouse;
                _settings.Save();
            };
            _settingsBackButton.OnClick = () => _menuManager.Back();

            // Pause menu
            _resumeButton.OnClick = () => _menuManager.Back();
            _pauseSettingsButton.OnClick = () => _menuManager.OpenMenu(MenuState.Settings);
            // Game over: a new run on the same difficulty, or back to the main menu
            _tryAgainButton.OnClick = () => StartGame(_gameManager.Difficulty);
            _gameOverMenuButton.OnClick = () =>
            {
                _gameManager.EndRun();
                _menuManager.LeaveRun();
            };

            _leaveGameButton.OnClick = () =>
            {
                _gameManager.EndRun(); // in multiplayer this leaves the lobby (and closes it if we're the host)
                _menuManager.LeaveRun();
            };

            // Shared
            _backButton.OnClick = () => _menuManager.Back();
        }

        private void SetupTextBoxes()
        {
            _lobbyCodeTextBox.MaxLength = 11; // "XXXXX-XXXXX"
            _lobbyCodeTextBox.CharFilter = c =>
                char.IsAsciiLetterOrDigit(c) || c == '-' ? char.ToUpperInvariant(c) : null;
            _lobbyCodeTextBox.OnSubmit = TryJoinLobby;
            _lobbyCodeTextBox.OnTextChanged = _ => _menuManager.StatusMessage = "";

            _nameTextBox.MaxLength = GameSettings.MaxNameLength;
            _nameTextBox.CharFilter = c =>
                char.IsAsciiLetterOrDigit(c) || c == ' ' || c == '-' || c == '_' || c == '.' ? c : null;
            _nameTextBox.SetText(_settings.PlayerName);
            _nameTextBox.OnTextChanged = text =>
            {
                _settings.PlayerName = text;
                _settings.Save();
            };
        }

        // Reacts to what the lobby server tells us
        private void SetupNetworkEvents()
        {
            Client client = _gameManager.Client;

            // A joining player enters the lobby screen once the server has accepted them
            client.LobbyUpdated += _ =>
            {
                if (_menuManager.CurrentMenu == MenuState.Join)
                    _menuManager.OpenMenu(MenuState.Lobby);
            };

            client.GameStarted += info =>
            {
                _gameManager.StartRun(info.Difficulty, info.Room);
                _menuManager.StartGame();
            };

            // Team wipe: the host ended the run, everyone goes back to the lobby together
            client.ReturnedToLobby += () =>
            {
                if (!_menuManager.IsInRun)
                    return;

                _gameManager.ClearRun();
                _menuManager.ReturnToLobbyFromRun();
            };

            client.Disconnected += reason =>
            {
                MenuState menu = _menuManager.CurrentMenu;

                // Lost the host during a multiplayer game: back to the Multiplayer menu with the reason
                if (_menuManager.IsInRun)
                {
                    if (!_gameManager.IsMultiplayerRun)
                        return;

                    _gameManager.EndRun();
                    _menuManager.LeaveRun();
                    _menuManager.OpenMenu(MenuState.Multiplayer);
                    _menuManager.StatusMessage = reason;
                    return;
                }

                _gameManager.LeaveLobby();

                if (menu == MenuState.Lobby)
                    _menuManager.ReturnTo(MenuState.Multiplayer);

                _menuManager.StatusMessage = reason;
            };
        }

        private void TryJoinLobby()
        {
            if (_gameManager.Client.IsConnecting)
                return;

            if (!LobbyCode.TryDecode(_lobbyCodeTextBox.Text, out var address, out int port))
            {
                _menuManager.StatusMessage = "That lobby code isn't valid.";
                return;
            }

            _menuManager.StatusMessage = "Joining lobby...";
            _gameManager.JoinLobby(address.ToString(), port, _settings.DisplayName);
        }

        private void StartGame(Difficulty difficulty)
        {
            _gameManager.StartRun(difficulty);
            _menuManager.StartGame();
        }

        private void ChangeVolume(Action<int> change, int direction)
        {
            change(direction);
            _settings.ApplyAudio();
            _settings.Save();
        }

        private void GroupByMenu()
        {
            _menuButtons[MenuState.MainMenu] = new[] { _playButton, _settingsButton, _exitButton };
            _menuButtons[MenuState.Gamemode] = new[] { _singlePlayerButton, _multiplayerButton, _backButton };
            _menuButtons[MenuState.Difficulty] = new[] { _normalButton, _hardButton, _backButton };
            _menuButtons[MenuState.ExitConfirm] = new[] { _exitYesButton, _exitNoButton };
            _menuButtons[MenuState.Paused] = new[] { _resumeButton, _pauseSettingsButton, _leaveGameButton };
            _menuButtons[MenuState.GameOver] = new[] { _tryAgainButton, _gameOverMenuButton };
            _menuButtons[MenuState.Multiplayer] = new[] { _hostButton, _joinButton, _backButton };
            _menuButtons[MenuState.Join] = new[] { _pasteCodeButton, _joinLobbyButton, _joinBackButton };
            _menuButtons[MenuState.Lobby] = new[]
            {
                _copyCodeButton, _switchNetworkButton, _difficultyToggleButton, _startGameButton, _leaveLobbyButton,
            };
            _menuButtons[MenuState.Settings] = new[]
            {
                _masterDownButton, _masterUpButton,
                _musicDownButton, _musicUpButton,
                _sfxDownButton, _sfxUpButton,
                _fullscreenButton, _aimModeButton, _settingsBackButton,
            };

            _menuTextBoxes[MenuState.Join] = new[] { _lobbyCodeTextBox };
            _menuTextBoxes[MenuState.Settings] = new[] { _nameTextBox };
        }

        // Puts an element from buttons.json into the field with the matching name
        private bool AssignField(string id, object element)
        {
            string fieldName = "_" + char.ToLower(id[0]) + id.Substring(1);
            FieldInfo field = GetType().GetField(fieldName, BindingFlags.NonPublic | BindingFlags.Instance);

            if (field != null && field.FieldType == element.GetType())
            {
                field.SetValue(this, element);
                return true;
            }

            System.Diagnostics.Debug.WriteLine($"[SetupUI] No field '{fieldName}' for Id '{id}', element not used.");
            return false;
        }

        // Fails with a clear message if a field has no entry in buttons.json
        private void ValidateFields()
        {
            var missing = new List<string>();

            foreach (FieldInfo field in GetType().GetFields(BindingFlags.NonPublic | BindingFlags.Instance))
            {
                bool isElement = field.FieldType == typeof(Button) || field.FieldType == typeof(TextBox);
                if (isElement && field.GetValue(this) == null)
                    missing.Add(field.Name);
            }

            if (missing.Count > 0)
                throw new InvalidOperationException(
                    "Missing entries in Data/buttons.json for fields: " + string.Join(", ", missing));
        }

        private static string Shorten(string text, int maxLength)
        {
            return text.Length <= maxLength ? text : text.Substring(0, maxLength - 3) + "...";
        }
    }
}
