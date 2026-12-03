using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using System;

#nullable enable

namespace MyKeyA.UI
{
    internal class Button
    {
        private Rectangle _rectangle;
        private string _text;
        private SpriteFont _font;
        private Texture2D _texture;
        private MouseState _previousMouseState;
        private bool _pressed;
        private bool _isHovering;

        public Matrix ScaleMatrix { get; set; } = Matrix.Identity;

        public Color BackgroundColor { get; set; }
        public Color TextColor { get; set; }
        public Color HoverColor { get; set; }
        public Color DisabledColor { get; set; } = new Color(200, 200, 192);

        // Disabled buttons are drawn greyed out and can't be clicked
        public bool IsEnabled { get; set; } = true;

        // Hidden buttons are neither drawn nor clickable
        public bool IsVisible { get; set; } = true;

        public float Rotation { get; set; }

        public Action? OnClick { get; set; }

        public bool IsHotspot { get; set; }
        public Texture2D? HoverIcon { get; set; }
        public bool CenterHoverIcon { get; set; } = true;
        public float HoverIconScale { get; set; } = 1f;

        public Button(
            Rectangle rectangle,
            string text,
            SpriteFont font,
            Texture2D texture,
            Color? backgroundColor = null,
            Color? textColor = null,
            Color? hoverColor = null,
            float rotation = 0f)
        {
            _rectangle = rectangle;
            _text = text;
            _font = font;
            _texture = texture;

            BackgroundColor = backgroundColor ?? Color.Gray;
            TextColor = textColor ?? Color.White;
            HoverColor = hoverColor ?? Color.DarkGray;
            Rotation = rotation;
        }

        public void SetRectangle(Rectangle rectangle)
        {
            _rectangle = rectangle;
        }

        public void SetText(string text)
        {
            _text = text;
        }

        public void Update()
        {
            MouseState mouseState = Mouse.GetState();
            Vector2 mousePosition = Vector2.Transform(
                new Vector2(mouseState.X, mouseState.Y),
                Matrix.Invert(ScaleMatrix));

            if (!IsVisible || !IsEnabled)
            {
                _isHovering = false;
                _pressed = false;
                _previousMouseState = mouseState;
                return;
            }

            _isHovering = _rectangle.Contains(mousePosition);

            if (_isHovering &&
                mouseState.LeftButton == ButtonState.Pressed &&
                _previousMouseState.LeftButton == ButtonState.Released)
            {
                _pressed = true;
            }

            if (mouseState.LeftButton == ButtonState.Released)
            {
                if (_isHovering && _pressed)
                {
                    OnClick?.Invoke();
                }

                _pressed = false;
            }

            _previousMouseState = mouseState;
        }

        public void Draw(SpriteBatch spriteBatch)
        {
            if (!IsVisible)
                return;

            if (IsHotspot)
            {
                DrawHotspot(spriteBatch);
                return;
            }

            Color buttonColor = !IsEnabled ? DisabledColor
                : _isHovering ? HoverColor
                : BackgroundColor;

            spriteBatch.Draw(_texture, _rectangle, buttonColor);

            Vector2 textSize = _font.MeasureString(_text);
            Vector2 textPosition = new Vector2(
                _rectangle.X + (_rectangle.Width - textSize.X) / 2f,
                _rectangle.Y + (_rectangle.Height - textSize.Y) / 2f);

            spriteBatch.DrawString(_font, _text, textPosition, IsEnabled ? TextColor : TextColor * 0.45f);
        }

        private void DrawHotspot(SpriteBatch spriteBatch)
        {
            if (!_isHovering || HoverIcon is null)
            {
                return;
            }

            Vector2 iconOrigin = new Vector2(
                HoverIcon.Width / 2f,
                HoverIcon.Height / 2f);

            Vector2 position;

            if (CenterHoverIcon)
            {
                position = new Vector2(
                    _rectangle.X + _rectangle.Width / 2f,
                    _rectangle.Y + _rectangle.Height / 2f);
            }
            else
            {
                MouseState mouseState = Mouse.GetState();
                position = Vector2.Transform(
                    new Vector2(mouseState.X, mouseState.Y),
                    Matrix.Invert(ScaleMatrix));
            }

            spriteBatch.Draw(
                HoverIcon,
                position,
                null,
                Color.White,
                Rotation,
                iconOrigin,
                HoverIconScale,
                SpriteEffects.None,
                0f);
        }

        /*
        Old button example:

        Button oldPlayButton = new Button(
            new Rectangle(810, 460, 300, 60),
            "Play",
            font,
            texture);
        */
    }
}
