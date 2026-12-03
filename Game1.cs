using MyKeyA.UI;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace MyKeyA
{
    public class Game1 : Game
    {
        private const int WindowedWidth = 1920;
        private const int WindowedHeight = 1200;

        private readonly GraphicsDeviceManager _graphics;
        private readonly GameSettings _settings;

        private SpriteBatch _spriteBatch;
        private GameManager _gameManager;
        private MenuManager _menuManager;
        private KeyboardState _previousKeys;

#if DEBUG
        // Debug builds only: F1 in a singleplayer run
        private Editor.RoomEditor _roomEditor;

        private bool IsEditorOpen
        {
            get
            {
                return _roomEditor != null && _roomEditor.IsOpen;
            }
        }
#endif

        public Game1()
        {
            _graphics = new GraphicsDeviceManager(this);
            _settings = GameSettings.Load();

            // Borderless "windowed fullscreen" instead of changing the monitor's resolution
            _graphics.HardwareModeSwitch = false;
            if (_settings.Fullscreen)
            {
                DisplayMode display = GraphicsAdapter.DefaultAdapter.CurrentDisplayMode;
                _graphics.PreferredBackBufferWidth = display.Width;
                _graphics.PreferredBackBufferHeight = display.Height;
            }
            else
            {
                _graphics.PreferredBackBufferWidth = WindowedWidth;
                _graphics.PreferredBackBufferHeight = WindowedHeight;
            }

            _graphics.IsFullScreen = _settings.Fullscreen;

            Window.Title = "MyKeyA";
            Content.RootDirectory = "Content";
            IsMouseVisible = true;
            _menuManager = new MenuManager();
        }

        // Applies the fullscreen setting while the game is running
        internal void ApplyDisplayMode()
        {
            if (_settings.Fullscreen)
            {
                DisplayMode display = GraphicsAdapter.DefaultAdapter.CurrentDisplayMode;
                _graphics.PreferredBackBufferWidth = display.Width;
                _graphics.PreferredBackBufferHeight = display.Height;
            }
            else
            {
                _graphics.PreferredBackBufferWidth = WindowedWidth;
                _graphics.PreferredBackBufferHeight = WindowedHeight;
            }

            _graphics.IsFullScreen = _settings.Fullscreen;
            _graphics.ApplyChanges();
        }

        protected override void Initialize()
        {
            _gameManager = new GameManager(_settings);

            _settings.ApplyAudio();

            Window.TextInput += (sender, e) =>
            {
                if (!_menuManager.IsPlaying)
                    _menuManager.HandleTextInput(e);
#if DEBUG
                else if (IsEditorOpen)
                    _roomEditor.HandleTextInput(e);
#endif
            };

            base.Initialize();
        }

        protected override void LoadContent()
        {
            _spriteBatch = new SpriteBatch(GraphicsDevice);
            _gameManager.LoadContent(GraphicsDevice, Content);
            _menuManager.LoadContent(GraphicsDevice, Content, this, _gameManager, _settings);

#if DEBUG
            _roomEditor = new Editor.RoomEditor(_gameManager, Content.Load<SpriteFont>("Fonts/MenuFont"), GraphicsDevice);
#endif
        }

        protected override void Update(GameTime gameTime)
        {
            _gameManager.UpdateNetwork(gameTime);
            _menuManager.UpdateScaleMatrix();

            KeyboardState keys = Keyboard.GetState();
            bool escapePressed = IsActive && keys.IsKeyDown(Keys.Escape) && _previousKeys.IsKeyUp(Keys.Escape);
            _previousKeys = keys;

            // Multiplayer team wipe: show it on top of whatever menu is open (pause, settings...)
            if (_menuManager.IsInRun && _gameManager.IsTeamWiped && _menuManager.CurrentMenu != MenuManager.MenuState.TeamWiped)
                _menuManager.OpenMenu(MenuManager.MenuState.TeamWiped);

            if (_menuManager.IsPlaying)
            {
                // Esc closes the editor first; it only opens the pause menu when the editor wasn't open
                bool editorWasOpen = IsEditorOpen;
#if DEBUG
                _roomEditor.UpdateToggle(IsActive);
                if (_roomEditor.IsOpen)
                    _roomEditor.Update(gameTime, _menuManager.ScaleMatrix, IsActive);
#endif
                // The player can't move while the editor is open
                _gameManager.Update(gameTime, IsActive && !IsEditorOpen, _menuManager.ScaleMatrix);

                if (_gameManager.IsGameOver)
                    _menuManager.OpenMenu(MenuManager.MenuState.GameOver);
                else if (escapePressed && !editorWasOpen && !IsEditorOpen)
                    _menuManager.OpenMenu(MenuManager.MenuState.Paused);
            }
            else
            {
                if (escapePressed && _menuManager.CurrentMenu == MenuManager.MenuState.Paused)
                    _menuManager.Back(); // Esc again resumes
                else
                    _menuManager.Update(gameTime, IsActive);

                // Multiplayer can't pause for everyone: keep the world (and our position updates) running
                if (_menuManager.IsInRun && _gameManager.IsMultiplayerRun)
                    _gameManager.Update(gameTime, acceptInput: false, _menuManager.ScaleMatrix);
                else if (_menuManager.IsInRun)
                    _gameManager.StopLocalPlayer();
            }

            base.Update(gameTime);
        }

        protected override void Draw(GameTime gameTime)
        {
            if (_menuManager.IsPlaying || _menuManager.ShowsWorldBehindMenu)
            {
                // Shows around the room (small rooms, and bars when the screen isn't 16:9)
                GraphicsDevice.Clear(new Color(30, 30, 35));

                _spriteBatch.Begin(
                    samplerState: SamplerState.PointClamp,
                    transformMatrix: _gameManager.GetWorldTransform(_menuManager.ScaleMatrix));
                _gameManager.Draw(_spriteBatch, showSpawns: IsEditorOpen);
#if DEBUG
                if (IsEditorOpen)
                    _roomEditor.DrawWorldOverlay(_spriteBatch);
#endif
                _spriteBatch.End();

                if (!IsEditorOpen)
                    _gameManager.DrawHud(_spriteBatch, _menuManager.ScaleMatrix);

#if DEBUG
                if (IsEditorOpen)
                    _roomEditor.DrawUI(_spriteBatch);
#endif

                // Draw the pause menu on top of the world
                if (_menuManager.ShowsWorldBehindMenu)
                    _menuManager.Draw(_spriteBatch);
            }
            else
            {
                GraphicsDevice.Clear(Color.White);
                _menuManager.Draw(_spriteBatch);
            }

            base.Draw(gameTime);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _gameManager?.Dispose();
                _menuManager?.Dispose();
#if DEBUG
                _roomEditor?.Dispose();
#endif
            }

            base.Dispose(disposing);
        }
    }
}
