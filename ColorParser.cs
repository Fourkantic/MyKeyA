using System;
using System.Globalization;
using Microsoft.Xna.Framework;

namespace MyKeyA
{
    // Reads colors written in data files: a name like "White" or a hex code like "#7D7B68"
    internal static class ColorParser
    {
        public static Color Parse(string value, Color defaultColor)
        {
            if (string.IsNullOrEmpty(value))
                return defaultColor;

            if (value.StartsWith('#') && value.Length == 7 &&
                uint.TryParse(value.AsSpan(1), NumberStyles.HexNumber, null, out uint rgb))
            {
                return new Color((int)((rgb >> 16) & 0xFF), (int)((rgb >> 8) & 0xFF), (int)(rgb & 0xFF));
            }

            var property = typeof(Color).GetProperty(value);

            if (property != null &&
                property.PropertyType == typeof(Color) &&
                property.GetMethod.IsStatic)
            {
                return (Color)property.GetValue(null, null);
            }

            return defaultColor;
        }
    }
}
