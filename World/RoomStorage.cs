using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace MyKeyA.World
{
    // Reads and writes rooms as Data/Rooms/<name>.json:
    //   { "Rows": [ "#####", "#.P.#", "#####" ] }
    // Each character is a tile symbol from Data/tiles.json, so files can also be edited by hand.
    // Rooms with combat zones also have:
    //   "Zones": [ ".....", ".111.", "....." ]   ('.' = no zone, '1'..'9' = zone number)
    //   "ZoneSettings": [ { "Id": 1, "Waves": 2 } ]
    internal static class RoomStorage
    {
        private sealed class RoomFile
        {
            public List<string> Rows { get; set; } = new();
            public List<string> Zones { get; set; }
            public List<ZoneSettings> ZoneSettings { get; set; }
        }

        // Rooms without zones are saved without the zone fields
        private static readonly JsonSerializerOptions WriteOptions = new()
        {
            WriteIndented = true,
            DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
        };

        private static string _sourceDirectory;
        private static bool _searchedSource;

        // Copy next to the game exe (rebuilt from the project on every build)
        public static string OutputDirectory => Path.Combine(AppContext.BaseDirectory, "Data", "Rooms");

// The project's own Data/Rooms folder, found by walking up to MyKeyA.csproj.
        // Only exists when running from a build of the source code; null otherwise.
        public static string SourceDirectory
        {
            get
            {
                if (_searchedSource)
                    return _sourceDirectory;

                _searchedSource = true;
                var dir = new DirectoryInfo(AppContext.BaseDirectory);

                while (dir != null)
                {
if (File.Exists(Path.Combine(dir.FullName, "MyKeyA.csproj")))
                    {
                        _sourceDirectory = Path.Combine(dir.FullName, "Data", "Rooms");
                        break;
                    }
                    dir = dir.Parent;
                }

                return _sourceDirectory;
            }
        }

        // Letters, digits, - and _ only, so a name can't point outside the Rooms folder
        public static bool IsValidName(string name)
        {
            return !string.IsNullOrEmpty(name) &&
                   name.Length <= 32 &&
                   name.All(c => char.IsAsciiLetterOrDigit(c) || c == '-' || c == '_');
        }

        public static bool Exists(string name)
        {
            return IsValidName(name) && FindFile(name) != null;
        }

        // Prefers the project's copy, so hand edits show up without rebuilding
        public static Room Load(string name, TileSet tileSet)
        {
            string path = IsValidName(name) ? FindFile(name) : null;
            if (path == null)
                return null;

            RoomFile file = JsonSerializer.Deserialize<RoomFile>(File.ReadAllText(path));
            if (file?.Rows == null || file.Rows.Count == 0)
                return null;

            Room room = Room.FromRows(name, file.Rows, tileSet);
            room.LoadZones(file.Zones, file.ZoneSettings);
            return room;
        }

        // Writes to the project folder (so it ends up in git) and next to the exe (so it loads right away)
        public static string Save(Room room)
        {
            if (!IsValidName(room.Name))
                throw new ArgumentException($"'{room.Name}' isn't a valid room name.");

            string[] zoneRows = room.ZoneRowsOrNull();
            var file = new RoomFile
            {
                Rows = room.ToRows().ToList(),
                Zones = zoneRows?.ToList(),
                ZoneSettings = zoneRows == null ? null : room.GetSavedZoneSettings(),
            };

            string json = JsonSerializer.Serialize(file, WriteOptions);
            string savedTo = null;

            foreach (string dir in new[] { SourceDirectory, OutputDirectory })
            {
                if (dir == null)
                    continue;

                Directory.CreateDirectory(dir);
                string path = Path.Combine(dir, room.Name + ".json");
                File.WriteAllText(path, json);
                savedTo ??= path;
            }

            return savedTo;
        }

        public static List<string> ListRooms()
        {
            var names = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (string dir in new[] { SourceDirectory, OutputDirectory })
            {
                if (dir == null || !Directory.Exists(dir))
                    continue;

                foreach (string file in Directory.GetFiles(dir, "*.json"))
                {
                    string name = Path.GetFileNameWithoutExtension(file);
                    if (IsValidName(name))
                        names.Add(name);
                }
            }

            return names.ToList();
        }

        private static string FindFile(string name)
        {
            foreach (string dir in new[] { SourceDirectory, OutputDirectory })
            {
                if (dir == null)
                    continue;

                string path = Path.Combine(dir, name + ".json");
                if (File.Exists(path))
                    return path;
            }

            return null;
        }
    }
}
