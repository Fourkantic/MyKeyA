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
            _gameManager = new GameManager(
                new Vector2(
                    _graphics.PreferredBackBufferWidth / 2f,
                    _graphics.PreferredBackBufferHeight / 2f));

            _settings.ApplyAudio();

            Window.TextInput += (sender, e) =>
            {
                if (!_menuManager.IsPlaying)
                    _menuManager.HandleTextInput(e);
            };

            base.Initialize();
        }

        protected override void LoadContent()
        {
            _spriteBatch = new SpriteBatch(GraphicsDevice);
            _gameManager.LoadContent(GraphicsDevice, Content);
            _menuManager.LoadContent(GraphicsDevice, Content, this, _gameManager, _settings);
        }

        protected override void Update(GameTime gameTime)
        {
            _gameManager.UpdateNetwork(gameTime);

            if (_menuManager.IsPlaying)
                _gameManager.Update(gameTime);
            else
                _menuManager.Update(gameTime);

            base.Update(gameTime);
        }

        protected override void Draw(GameTime gameTime)
        {
            if (_menuManager.IsPlaying)
            {
                GraphicsDevice.Clear(Color.CornflowerBlue);

                _spriteBatch.Begin();
                _gameManager.Draw(_spriteBatch);
                _spriteBatch.End();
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
            }

            base.Dispose(disposing);
        }
    }
}
