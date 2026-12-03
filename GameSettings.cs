using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Xna.Framework.Audio;
using Microsoft.Xna.Framework.Media;

namespace MyKeyA
{
    // Player options, saved to %AppData%/MyKeyA/settings.json
    internal sealed class GameSettings
    {
        public const int MaxNameLength = 16;
        public const int VolumeStep = 10;

        public string PlayerName { get; set; } = "";
        public int MasterVolume { get; set; } = 80;
        public int MusicVolume { get; set; } = 80;
        public int SfxVolume { get; set; } = 80;

        // Borderless fullscreen when true, a 1920x1200 window when false
        public bool Fullscreen { get; set; } = true;

        // Saved as "Mouse" / "ArrowKeys" so the file stays readable
        [JsonConverter(typeof(JsonStringEnumConverter))]
        public AimMode AimMode { get; set; } = AimMode.Mouse;

        // Name shown in lobbies (falls back to "Player" when left empty)
        [JsonIgnore]
        public string DisplayName =>
            string.IsNullOrWhiteSpace(PlayerName) ? "Player" : PlayerName.Trim();

        private static string FilePath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "MyKeyA",
            "settings.json");

        public static GameSettings Load()
        {
            GameSettings settings = null;

            try
            {
                if (File.Exists(FilePath))
                    settings = JsonSerializer.Deserialize<GameSettings>(File.ReadAllText(FilePath));
            }
            catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
            {
                System.Diagnostics.Debug.WriteLine($"[Settings] Could not load settings, using defaults: {e.Message}");
            }

            settings ??= new GameSettings();
            settings.Clamp();
            return settings;
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                System.Diagnostics.Debug.WriteLine($"[Settings] Could not save settings: {e.Message}");
            }
        }

        // There is no audio in the game yet, but these are the volumes future sounds/music will use
        public void ApplyAudio()
        {
            try
            {
                SoundEffect.MasterVolume = MasterVolume / 100f * (SfxVolume / 100f);
                MediaPlayer.Volume = MasterVolume / 100f * (MusicVolume / 100f);
            }
            catch (NoAudioHardwareException)
            {
                // No audio device, nothing to apply
            }
        }

        public static int StepVolume(int volume, int direction)
        {
            return Math.Clamp(volume + direction * VolumeStep, 0, 100);
        }

        private void Clamp()
        {
            PlayerName ??= "";
            if (PlayerName.Length > MaxNameLength)
                PlayerName = PlayerName.Substring(0, MaxNameLength);

            MasterVolume = Math.Clamp(MasterVolume, 0, 100);
            MusicVolume = Math.Clamp(MusicVolume, 0, 100);
            SfxVolume = Math.Clamp(SfxVolume, 0, 100);

            if (!Enum.IsDefined(AimMode))
                AimMode = AimMode.Mouse;
        }
    }
}
