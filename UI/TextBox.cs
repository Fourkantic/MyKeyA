using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

#nullable enable

namespace MyKeyA.UI
{
    // A single-line text field. Click to focus, type, Backspace to delete, Enter to submit, Ctrl+V to paste.
    // Typed characters arrive through HandleTextInput (from Game.Window.TextInput).
    internal class TextBox
    {
        private const float CaretBlinkSeconds = 0.5f;
        private const int Padding = 14;

        private readonly Rectangle _rectangle;
        private readonly SpriteFont _font;
        private readonly Texture2D _texture;

        private MouseState _previousMouseState;
        private KeyboardState _previousKeyboardState;
        private float _caretTimer;

        public string Text { get; private set; } = "";
        public string Placeholder { get; set; }
        public int MaxLength { get; set; } = 16;
        public bool IsFocused { get; set; }

        public Matrix ScaleMatrix { get; set; } = Matrix.Identity;

        public Color BackgroundColor { get; set; } = Color.White;
        public Color BorderColor { get; set; } = new Color(125, 123, 104);
        public Color FocusedBorderColor { get; set; } = new Color(50, 50, 40);
        public Color TextColor { get; set; } = Color.Black;
        public Color PlaceholderColor { get; set; } = new Color(150, 150, 140);

        // Return the character to insert (can be changed, e.g. uppercased) or null to reject it
        public Func<char, char?>? CharFilter { get; set; }

        public Action<string>? OnTextChanged { get; set; }
        public Action? OnSubmit { get; set; }

        public TextBox(Rectangle rectangle, string placeholder, SpriteFont font, Texture2D texture)
        {
            _rectangle = rectangle;
            Placeholder = placeholder;
            _font = font;
            _texture = texture;
        }

        // Sets the text without triggering OnTextChanged
        public void SetText(string text)
        {
            Text = text.Length > MaxLength ? text.Substring(0, MaxLength) : text;
        }

        public void Update(GameTime gameTime)
        {
            MouseState mouseState = Mouse.GetState();
            KeyboardState keyboardState = Keyboard.GetState();

            if (mouseState.LeftButton == ButtonState.Pressed &&
                _previousMouseState.LeftButton == ButtonState.Released)
            {
                Vector2 mousePosition = Vector2.Transform(
                    new Vector2(mouseState.X, mouseState.Y),
                    Matrix.Invert(ScaleMatrix));

                IsFocused = _rectangle.Contains(mousePosition);
                _caretTimer = 0f;
            }

            bool ctrlDown = keyboardState.IsKeyDown(Keys.LeftControl) || keyboardState.IsKeyDown(Keys.RightControl);
            if (IsFocused && ctrlDown &&
                keyboardState.IsKeyDown(Keys.V) && _previousKeyboardState.IsKeyUp(Keys.V))
            {
                Paste(Clipboard.GetText());
            }

            _caretTimer += (float)gameTime.ElapsedGameTime.TotalSeconds;

            _previousMouseState = mouseState;
            _previousKeyboardState = keyboardState;
        }

        public void HandleTextInput(TextInputEventArgs e)
        {
            if (!IsFocused)
                return;

            _caretTimer = 0f;

            switch (e.Character)
            {
                case '\b':
                    if (Text.Length > 0)
                    {
                        Text = Text.Substring(0, Text.Length - 1);
                        OnTextChanged?.Invoke(Text);
                    }
                    return;

                case '\r':
                case '\n':
                    OnSubmit?.Invoke();
                    return;
            }

            if (!char.IsControl(e.Character) && TryAppend(e.Character))
                OnTextChanged?.Invoke(Text);
        }

        public void Paste(string text)
        {
            bool changed = false;

            foreach (char c in text)
                changed |= TryAppend(c);

            if (changed)
                OnTextChanged?.Invoke(Text);
        }

        private bool TryAppend(char c)
        {
            if (Text.Length >= MaxLength)
                return false;

            char? accepted = CharFilter == null ? c : CharFilter(c);
            if (accepted == null)
                return false;

            Text += accepted.Value;
            return true;
        }

        public void Draw(SpriteBatch spriteBatch)
        {
            Rectangle border = _rectangle;
            border.Inflate(2, 2);
            spriteBatch.Draw(_texture, border, IsFocused ? FocusedBorderColor : BorderColor);
            spriteBatch.Draw(_texture, _rectangle, BackgroundColor);

            bool showPlaceholder = Text.Length == 0 && !IsFocused;
            string shown = showPlaceholder ? Placeholder : Text;

            float textHeight = _font.MeasureString("A").Y;
            Vector2 textPosition = new Vector2(
                _rectangle.X + Padding,
                _rectangle.Y + (_rectangle.Height - textHeight) / 2f);

            spriteBatch.DrawString(_font, shown, textPosition, showPlaceholder ? PlaceholderColor : TextColor);

            bool caretVisible = IsFocused && (int)(_caretTimer / CaretBlinkSeconds) % 2 == 0;
            if (caretVisible)
            {
                float caretX = textPosition.X + _font.MeasureString(Text).X + 2;
                spriteBatch.Draw(
                    _texture,
                    new Rectangle((int)caretX, (int)textPosition.Y + 4, 2, (int)textHeight - 8),
                    TextColor);
            }
        }
    }
}
