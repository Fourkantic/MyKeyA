using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System;
using System.IO;
using System.Text.Json;

namespace Ikeya.UI
{
    // This class handles the creation, positioning, and event mapping 
    // of all user interface elements (buttons, menus, dialogue boxes) for the game.
    internal class SetupUI
    {
        private Game1 _game;
        private GameManager _gameManager;
        private Button _button;

        // --- Button variables --- //
        // Main Menu
        internal Button _playButton;
        internal Button _settingsButton;
        internal Button _exitButton;

        // Play menu
        internal Button _singlePlayerButton;
        internal Button _multiplayerButton;
        /// backButton

        // Diffuculy menu
        internal Button _normalButton;
        internal Button _hardButton;
        /// backButton

        // Other buttons
        internal Button _backButton;

        // Settings Menu
        /// setting buttons will go here
        


        public SetupUI(Game1 game, GameManager gameManager, Button button)
        {
            _game = game;
            _gameManager = gameManager;
            _button = button;
        }

        // Initially creates and sets positions for all UI buttons in the game
        public void InitButtons(SpriteFont font, Texture2D buttonTexture)
        {
            // Use this path: "C: \Users\milo.sandengrip\github\repos\TheMansion_MG\TheMansion_MG\Content\data\buttons.json"
            string jsonPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Content", "data", "buttons.json");
            string jsonString = File.ReadAllText(jsonPath);
            UIConfig config = JsonSerializer.Deserialize<UIConfig>(jsonString);

            foreach (var btn in config.Buttons)
            {
                Rectangle rect = new Rectangle(btn.X, btn.Y, btn.Width, btn.Height);
                Color bg = btn.GetColor(btn.BackgroundColor, Color.White);
                Color fg = btn.GetColor(btn.TextColor, Color.Black);
                Color hov = btn.GetColor(btn.HoverColor, Color.Gray);

                Button newButton = new Button(rect, btn.Text, font, buttonTexture, backgroundColor: bg, textColor: fg, hoverColor: hov);

                // Dynamically assign the buttons to the corresponding fields in the SetupUI class based on their Id
                // Ex: "PlayButton" -> "_playButton"
                string fieldName = "_" + char.ToLower(btn.Id[0]) + btn.Id.Substring(1);
                var field = GetType().GetField(fieldName, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                
                if (field != null)
                {
                    field.SetValue(this, newButton);
                }
            }

            // Map standard Action logic to each button
            SetupButtonActions();
        }

        // This defines what code runs when a user clicks the specified button
        private void SetupButtonActions()
        {
            //_playButton.OnClick = () =>
            //{
            //    _game._previousMenuState = _game._menuState;
            //    _game._menuState = Game1.MenuScreen.Hidden;
            //    _game.ChangeGameState(Game1.GameState.Started);
            //};

            //_settingsButton.OnClick = () =>
            //{
            //    _game._previousMenuState = _game._menuState;
            //    _game._menuState = Game1.MenuScreen.Settings;
            //};





            // test
            //_fullscreenDropdownButton.OnClick = () =>
            //{
            //    // Toggles whether dropdown options are drawn/interactable
            //    _showFullscreenOptions = !_showFullscreenOptions;
            //};

            //_backButton.OnClick = () =>
            //{
            //    // Revert to whichever menu we were previously on (E.g MainMenu or Pause Menu)
            //    _game._menuState = _game._previousMenuState;
            //};

            //_exitGameButton.OnClick = () =>
            //{
            //    _showExitOption = !_showExitOption;
            //};

            //_exitYes.OnClick = () =>
            //{
            //    _game.Exit(); // Closes the game
            //};

            //_exitNo.OnClick = () =>
            //{
            //    _showExitOption = false; // Cancels the exit prompt
            //};

            //_resumeButton.OnClick = () =>
            //{
            //    // Unpauses
            //    _game._previousMenuState = _game._menuState;
            //    _game.ChangeGameState(Game1.GameState.Started);
            //};

            //_pauseSettingsButton.OnClick = () =>
            //{
            //    _game._previousMenuState = _game._menuState;
            //    _game._menuState = Game1.MenuScreen.Settings;
            //};

            //_mainMenuButton.OnClick = () =>
            //{
            //    // Reset game (wipes progress/data) and return to main menu
            //    _gameManager.ResetGame();

            //    // Switch back to the main menu UI
            //    _game._previousMenuState = _game._menuState;
            //    _game._menuState = Game1.MenuScreen.MainMenu;
            //    _game.ChangeGameState(Game1.GameState.MainMenu);
            //};

            //_pauseExitButton.OnClick = () =>
            //{
            //    _showExitOption = !_showExitOption; // Toggle exit prompt
            //};

            //_testButton.OnClick = () =>
            //{
            //    // Example of starting a dialogue sequence when clicking a button

            //    _game._dialogue.StartDialouge(_game._dialogue._foyerDialouge, "Foyer");
            //};
        }
    }
}