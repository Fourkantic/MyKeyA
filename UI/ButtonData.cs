using System.Collections.Generic;
using Microsoft.Xna.Framework;

namespace Ikeya.UI
{
    public class UIConfig
    {
        public List<ButtonData> Buttons { get; set; }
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
        public string TextColor { get; set; } = "White";
        public string HoverColor { get; set; } = "Gray";

        // Convert string to Monogame Color
        public Color GetColor(string colorName, Color defaultColor)
        {
            if (string.IsNullOrEmpty(colorName)) return defaultColor;
            var properties = typeof(Color).GetProperty(colorName);

            if (properties != null)
            {
                return (Color)properties.GetValue(null, null);
            }

            // If color name is invalid or null, return the default color
            return defaultColor;
        }
    }

}
