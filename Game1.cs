using Ikeya.UI;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Ikeya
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

#if DEBUG
        // Debug builds only: F1 in a singleplayer run
        private Editor.RoomEditor _roomEditor;
#endif

        private bool IsEditorOpen
        {
            get
            {
#if DEBUG
                return _roomEditor != null && _roomEditor.IsOpen;
#else
                return false;
#endif
            }
        }

        public Game1()
        {
            _graphics = new GraphicsDeviceManager(this);
            _settings = GameSettings.Load();

            // Borderless "windowed fullscreen" instead of changing the monitor's resolution
            _graphics.HardwareModeSwitch = false;
            ConfigureDisplayMode();

            Window.Title = "MyKeyA";
            Content.RootDirectory = "Content";
            IsMouseVisible = true;
            _menuManager = new MenuManager();
        }

        // Applies the fullscreen setting while the game is running
        internal void ApplyDisplayMode()
        {
            ConfigureDisplayMode();
            _graphics.ApplyChanges();

            if (!_settings.Fullscreen)
                CenterWindow();
        }

        private void ConfigureDisplayMode()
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
        }

        private void CenterWindow()
        {
            DisplayMode display = GraphicsAdapter.DefaultAdapter.CurrentDisplayMode;
            Window.Position = new Point(
                System.Math.Max(0, (display.Width - WindowedWidth) / 2),
                System.Math.Max(0, (display.Height - WindowedHeight) / 2));
        }

        protected override void Initialize()
        {
            _gameManager = new GameManager();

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

            if (_menuManager.IsPlaying)
            {
#if DEBUG
                _roomEditor.UpdateToggle(IsActive);
                if (_roomEditor.IsOpen)
                    _roomEditor.Update(gameTime, _menuManager.ScaleMatrix, IsActive);
#endif
                // The player can't move while the editor is open
                _gameManager.Update(gameTime, IsActive && !IsEditorOpen);
            }
            else
            {
                _menuManager.Update(gameTime);
            }

            base.Update(gameTime);
        }

        protected override void Draw(GameTime gameTime)
        {
            if (_menuManager.IsPlaying)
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

#if DEBUG
                if (IsEditorOpen)
                    _roomEditor.DrawUI(_spriteBatch);
#endif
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
