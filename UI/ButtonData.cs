using System;
using System.Collections.Generic;
using System.Globalization;
using Microsoft.Xna.Framework;

namespace Ikeya.UI
{
    public class UIConfig
    {
        public List<ButtonData> Buttons { get; set; } = new();

        // Uses the same fields as buttons; Text is the placeholder shown while empty
        public List<ButtonData> TextBoxes { get; set; } = new();
    }

    public class ButtonData
    {
        public string Id { get; set; }
        public int X { get; set; }
        public int Y { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }
        public string Text { get; set; }
        public string BackgroundColor { get; set; } = "White";
        public string TextColor { get; set; } = "Black";
        public string HoverColor { get; set; } = "Gray";

        // Converts a color name ("White") or hex code ("#7D7B68") to a MonoGame Color
        public Color GetColor(string colorName, Color defaultColor)
        {
            if (string.IsNullOrEmpty(colorName)) return defaultColor;

            if (colorName.StartsWith('#') && colorName.Length == 7 &&
                uint.TryParse(colorName.AsSpan(1), NumberStyles.HexNumber, null, out uint rgb))
            {
                return new Color((int)((rgb >> 16) & 0xFF), (int)((rgb >> 8) & 0xFF), (int)(rgb & 0xFF));
            }

            var property = typeof(Color).GetProperty(colorName);

            if (property != null &&
                property.PropertyType == typeof(Color) &&
                property.GetMethod.IsStatic)
            {
                return (Color)property.GetValue(null, null);
            }

            // If color name is invalid, return the default color
            return defaultColor;
        }
    }

}
