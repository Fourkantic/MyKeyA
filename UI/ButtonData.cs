using System.Collections.Generic;
using Microsoft.Xna.Framework;

namespace MyKeyA.UI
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
            return ColorParser.Parse(colorName, defaultColor);
        }
    }

}
