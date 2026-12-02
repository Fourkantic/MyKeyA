#if DEBUG
using System;
using System.Collections.Generic;
using MyKeyA.UI;
using MyKeyA.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace MyKeyA.Editor
{
    // In-game room editor, only compiled into Debug builds.
    // F1 during a singleplayer run opens it. Rooms are saved to Data/Rooms/<name>.json.
    // Tab switches between painting tiles and painting combat zones (an invisible layer).
    internal sealed class RoomEditor : IDisposable
    {
        private const int PanelX = 1560;
        private const int PanelWidth = 1920 - PanelX;
        private const int Margin = 20;
        private const int PaletteTop = 470;
        private const int PaletteRowHeight = 46;
        // Zones mode shows zones 1-9 as a 3x3 grid so it fits above the status and help text
        private const int ZoneGridColumns = 3;
        private const int ZoneCellHeight = 44;
        private const int ZoneCellWidth = (PanelWidth - Margin * 2) / ZoneGridColumns;
        private const int ZoneGridRows = (9 + ZoneGridColumns - 1) / ZoneGridColumns;
        private const int WavesRowY = PaletteTop + ZoneGridRows * ZoneCellHeight + 10;
        private const float PanSpeed = 900f;
        private const int MaxUndo = 50;
        private const float ConfirmSeconds = 3f;

        private static readonly Color PanelColor = new Color(25, 25, 30, 235);
        private static readonly Color TextColor = new Color(235, 235, 225);
        private static readonly Color MutedColor = new Color(160, 160, 150);
        private static readonly Color ButtonColor = new Color(125, 123, 104);
        private static readonly Color ButtonHover = new Color(94, 92, 77);

        // One color per combat zone number (index 0 = zone 1)
        private static readonly Color[] ZoneColors =
        {
            new Color(230, 80, 80), new Color(80, 150, 240), new Color(90, 200, 100),
            new Color(240, 200, 60), new Color(190, 90, 220), new Color(60, 210, 210),
            new Color(250, 140, 50), new Color(240, 110, 170), new Color(160, 160, 160),
        };

        private readonly GameManager _gameManager;
        private readonly SpriteFont _font;
        private readonly Texture2D _pixel;

        private readonly TextBox _nameBox;
        private readonly List<Button> _buttons = new();
        private readonly Stack<(TileType[,] Tiles, byte[,] Zones)> _undo = new();
        private readonly Button _wavesDownButton;
        private readonly Button _wavesUpButton;

        private KeyboardState _previousKeys;
        private MouseState _previousMouse;
        private Matrix _scaleMatrix = Matrix.Identity;

        private int _selectedTile = 1; // start on the first non-default tile (usually Wall)

        // Zones mode: paint the combat zone layer instead of tiles
        private bool _zoneMode;
        private int _selectedZone = 1;
        private Point? _hoverTile;
        private bool _mouseOverPanel;

        // Painting state
        private bool _painting;
        private bool _paintErases;
        private Point _lastPaintTile;
        private Point? _rectStart;
        private bool _rectErases;

        private bool _dirty;
        private string _pendingConfirm;
        private float _confirmTimer;
        private string _status = "";

        public bool IsOpen { get; private set; }

        public RoomEditor(GameManager gameManager, SpriteFont font, GraphicsDevice graphicsDevice)
        {
            _gameManager = gameManager;
            _font = font;

            _pixel = new Texture2D(graphicsDevice, 1, 1);
            _pixel.SetData(new[] { Color.White });

            _nameBox = new TextBox(new Rectangle(PanelX + Margin, 110, PanelWidth - Margin * 2, 50), "room name", font, _pixel)
            {
                MaxLength = 32,
                CharFilter = c => char.IsAsciiLetterOrDigit(c) || c == '-' || c == '_' ? c : null,
            };

            int half = (PanelWidth - Margin * 3) / 2;
            int quarter = (PanelWidth - Margin * 2 - 15) / 4;
            int x1 = PanelX + Margin, x2 = x1 + half + Margin;

            AddButton(new Rectangle(x1, 175, half, 50), "Save", Save);
            AddButton(new Rectangle(x2, 175, half, 50), "Load", Load);
            AddButton(new Rectangle(x1, 235, half, 50), "New", NewRoom);
            AddButton(new Rectangle(x2, 235, half, 50), "Next", NextRoomName);

            for (int i = 0; i < 4; i++)
            {
                int dw = i switch { 0 => -1, 1 => 1, _ => 0 };
                int dh = i switch { 2 => -1, 3 => 1, _ => 0 };
                string label = i switch { 0 => "W-", 1 => "W+", 2 => "H-", _ => "H+" };
                AddButton(new Rectangle(x1 + i * (quarter + 5), 330, quarter, 50), label, () => ResizeRoom(dw, dh));
            }

            AddButton(new Rectangle(x1, 390, half, 50), "Walls", AddBorderWalls);
            AddButton(new Rectangle(x2, 390, half, 50), "Undo", Undo);

            // Zones mode only: waves for the selected zone
            int small = 60;
            _wavesDownButton = AddButton(new Rectangle(PanelX + PanelWidth - Margin - small * 2 - 10, WavesRowY, small, 44), "-", () => ChangeWaves(-1));
            _wavesUpButton = AddButton(new Rectangle(PanelX + PanelWidth - Margin - small, WavesRowY, small, 44), "+", () => ChangeWaves(1));
            UpdateModeButtons();
        }

        private Room Room => _gameManager.CurrentRoom;
        private TileSet Tiles => _gameManager.TileSet;

        // --- Opening and closing --- //

        // Call every frame while playing. F1 toggles, Esc closes.
        public void UpdateToggle(bool isActive)
        {
            KeyboardState keys = Keyboard.GetState();

            if (isActive && Pressed(keys, Keys.F1))
            {
                if (IsOpen) Close();
                else Open();
            }
            else if (isActive && IsOpen && Pressed(keys, Keys.Escape) && !_nameBox.IsFocused)
            {
                Close();
            }

            if (!IsOpen)
                _previousKeys = keys;
        }

        private void Open()
        {
            // Editing your own copy of the room in multiplayer would put you out of sync with the others
            if (_gameManager.IsMultiplayerRun || Room == null)
                return;

            IsOpen = true;
            _gameManager.CameraFollowsPlayer = false;

            // End any fight so the furniture barriers don't get in the way of editing
            _gameManager.ResetEncounters();
            _nameBox.SetText(Room.Name ?? "");
            _previousMouse = Mouse.GetState();
            SetStatus("Editing '" + Room.Name + "'");
        }

        private void Close()
        {
            IsOpen = false;
            _painting = false;
            _rectStart = null;
            _nameBox.IsFocused = false;
            _gameManager.CameraFollowsPlayer = true;
            _gameManager.EnsurePlayerIsFree();

            // Zones may have changed: every zone can be fought again
            _gameManager.ResetEncounters();
        }

        // --- Update --- //

        public void Update(GameTime gameTime, Matrix scaleMatrix, bool isActive)
        {
            float deltaTime = (float)gameTime.ElapsedGameTime.TotalSeconds;
            KeyboardState keys = Keyboard.GetState();
            MouseState mouse = Mouse.GetState();

            if (_scaleMatrix != scaleMatrix)
            {
                _scaleMatrix = scaleMatrix;
                _nameBox.ScaleMatrix = scaleMatrix;
                foreach (Button button in _buttons)
                    button.ScaleMatrix = scaleMatrix;
            }

            if (_confirmTimer > 0f)
            {
                _confirmTimer -= deltaTime;
                if (_confirmTimer <= 0f)
                    _pendingConfirm = null;
            }

            // The mouse is read globally, so ignore it while another window has focus
            if (isActive)
            {
                _nameBox.Update(gameTime);
                foreach (Button button in _buttons)
                    button.Update();

                HandleKeyboard(keys, deltaTime);
                HandleMouse(mouse);
            }

            _previousKeys = keys;
            _previousMouse = mouse;
        }

        public void HandleTextInput(TextInputEventArgs e)
        {
            _nameBox.HandleTextInput(e);
        }

        private void HandleKeyboard(KeyboardState keys, float deltaTime)
        {
            if (_nameBox.IsFocused)
                return;

            bool ctrl = keys.IsKeyDown(Keys.LeftControl) || keys.IsKeyDown(Keys.RightControl);

            if (ctrl)
            {
                if (Pressed(keys, Keys.Z)) Undo();
                if (Pressed(keys, Keys.S)) Save();
                return;
            }

            if (Pressed(keys, Keys.Tab))
            {
                _zoneMode = !_zoneMode;
                _painting = false;
                _rectStart = null;
                UpdateModeButtons();
                SetStatus(_zoneMode ? "Zones mode: paint combat zones" : "Tiles mode");
            }

            // Number keys pick a tile from the palette (or a zone in Zones mode)
            for (int i = 0; i < 9; i++)
            {
                if (!Pressed(keys, Keys.D1 + i) && !Pressed(keys, Keys.NumPad1 + i))
                    continue;

                if (_zoneMode && i < Room.MaxZones)
                    _selectedZone = i + 1;
                else if (!_zoneMode && i < Tiles.Tiles.Count)
                    _selectedTile = i;
            }

            // Move the view
            Vector2 pan = Vector2.Zero;
            if (keys.IsKeyDown(Keys.W) || keys.IsKeyDown(Keys.Up)) pan.Y -= 1;
            if (keys.IsKeyDown(Keys.S) || keys.IsKeyDown(Keys.Down)) pan.Y += 1;
            if (keys.IsKeyDown(Keys.A) || keys.IsKeyDown(Keys.Left)) pan.X -= 1;
            if (keys.IsKeyDown(Keys.D) || keys.IsKeyDown(Keys.Right)) pan.X += 1;

            if (pan != Vector2.Zero)
            {
                bool fast = keys.IsKeyDown(Keys.LeftShift) || keys.IsKeyDown(Keys.RightShift);
                Vector2 position = _gameManager.Camera.Position + pan * PanSpeed * (fast ? 2.5f : 1f) * deltaTime;
                _gameManager.Camera.Position = ClampCamera(position);
            }
        }

        private void HandleMouse(MouseState mouse)
        {
            Vector2 screen = Vector2.Transform(new Vector2(mouse.X, mouse.Y), Matrix.Invert(_scaleMatrix));
            _mouseOverPanel = screen.X >= PanelX;

            Vector2 world = _gameManager.Camera.ScreenToWorld(screen);
            var tile = new Point(
                (int)MathF.Floor(world.X / Room.TileSize),
                (int)MathF.Floor(world.Y / Room.TileSize));

            _hoverTile = !_mouseOverPanel && Room.InBounds(tile.X, tile.Y) ? tile : null;

            if (_mouseOverPanel)
            {
                // Clicking a palette entry selects it
                if (JustPressed(mouse.LeftButton, _previousMouse.LeftButton) && screen.Y >= PaletteTop)
                {
                    if (_zoneMode)
                    {
                        int column = (int)((screen.X - (PanelX + Margin)) / ZoneCellWidth);
                        int row = (int)((screen.Y - PaletteTop) / ZoneCellHeight);
                        int zone = row * ZoneGridColumns + column + 1;

                        if (column >= 0 && column < ZoneGridColumns && row < ZoneGridRows && zone <= Room.MaxZones)
                            _selectedZone = zone;
                    }
                    else
                    {
                        int index = (int)((screen.Y - PaletteTop) / PaletteRowHeight);
                        if (index >= 0 && index < Tiles.Tiles.Count)
                            _selectedTile = index;
                    }
                }
            }
            else
            {
                bool shift = Keyboard.GetState().IsKeyDown(Keys.LeftShift) || Keyboard.GetState().IsKeyDown(Keys.RightShift);
                bool leftPressed = JustPressed(mouse.LeftButton, _previousMouse.LeftButton);
                bool rightPressed = JustPressed(mouse.RightButton, _previousMouse.RightButton);

                if ((leftPressed || rightPressed) && !_painting && _rectStart == null)
                {
                    bool erase = rightPressed;

                    if (shift)
                    {
                        _rectStart = tile;
                        _rectErases = erase;
                    }
                    else
                    {
                        PushUndo();
                        _painting = true;
                        _paintErases = erase;
                        _lastPaintTile = tile;
                        Paint(tile, tile);
                    }
                }
            }

            // Continue a stroke even if the mouse wanders over the panel
            if (_painting)
            {
                ButtonState held = _paintErases ? mouse.RightButton : mouse.LeftButton;

                if (held == ButtonState.Pressed)
                {
                    Paint(_lastPaintTile, tile);
                    _lastPaintTile = tile;
                }
                else
                {
                    _painting = false;
                }
            }

            if (_rectStart != null)
            {
                ButtonState held = _rectErases ? mouse.RightButton : mouse.LeftButton;

                if (held == ButtonState.Released)
                {
                    PushUndo();
                    FillRect(_rectStart.Value, tile, _rectErases);
                    _rectStart = null;
                }
            }
        }

        // --- Editing --- //

        private TileType SelectedTile => Tiles.Tiles[Math.Clamp(_selectedTile, 0, Tiles.Tiles.Count - 1)];

        // Paints one cell with the selected tile or zone (erasing = default tile / no zone)
        private void PaintCell(int x, int y, bool erase)
        {
            if (!Room.InBounds(x, y))
                return;

            if (_zoneMode)
            {
                int zone = erase ? 0 : _selectedZone;
                if (Room.GetZone(x, y) != zone)
                {
                    Room.SetZone(x, y, zone);
                    _dirty = true;
                }
            }
            else
            {
                TileType tile = erase ? Tiles.Default : SelectedTile;
                if (Room.GetTile(x, y) != tile)
                {
                    Room.SetTile(x, y, tile);
                    _dirty = true;
                }
            }
        }

        // Paints every tile on the line between two tiles, so fast mouse moves don't leave gaps
        private void Paint(Point from, Point to)
        {
            int dx = Math.Abs(to.X - from.X), dy = -Math.Abs(to.Y - from.Y);
            int sx = from.X < to.X ? 1 : -1, sy = from.Y < to.Y ? 1 : -1;
            int error = dx + dy;
            Point p = from;

            while (true)
            {
                PaintCell(p.X, p.Y, _paintErases);

                if (p == to)
                    break;

                int e2 = 2 * error;
                if (e2 >= dy) { error += dy; p.X += sx; }
                if (e2 <= dx) { error += dx; p.Y += sy; }
            }
        }

        private void FillRect(Point a, Point b, bool erase)
        {
            int left = Math.Max(0, Math.Min(a.X, b.X)), right = Math.Min(Room.Width - 1, Math.Max(a.X, b.X));
            int top = Math.Max(0, Math.Min(a.Y, b.Y)), bottom = Math.Min(Room.Height - 1, Math.Max(a.Y, b.Y));

            for (int x = left; x <= right; x++)
                for (int y = top; y <= bottom; y++)
                    PaintCell(x, y, erase);
        }

        private void PushUndo()
        {
            _undo.Push((Room.CloneTiles(), Room.CloneZones()));

            // Keep the history from growing forever
            if (_undo.Count > MaxUndo)
            {
                var kept = _undo.ToArray();
                _undo.Clear();
                for (int i = MaxUndo - 1; i >= 0; i--)
                    _undo.Push(kept[i]);
            }
        }

        private void Undo()
        {
            if (_undo.Count == 0)
            {
                SetStatus("Nothing to undo");
                return;
            }

            var (tiles, zones) = _undo.Pop();
            Room.Restore(tiles, zones);
            _dirty = true;
            SetStatus("Undone");
        }

        private void ResizeRoom(int dw, int dh)
        {
            PushUndo();
            Room.Resize(Room.Width + dw, Room.Height + dh);
            _gameManager.Camera.Position = ClampCamera(_gameManager.Camera.Position);
            _dirty = true;
            SetStatus($"Size {Room.Width} x {Room.Height}");
        }

        private void AddBorderWalls()
        {
            TileType wall = Tiles.FirstSolid();
            if (wall == null)
            {
                SetStatus("No solid tile in tiles.json");
                return;
            }

            PushUndo();
            Room.FillBorder(wall);
            _dirty = true;
            SetStatus("Added walls around the room");
        }

        private void ChangeWaves(int direction)
        {
            ZoneSettings settings = Room.GetZoneSettings(_selectedZone);
            int waves = Math.Clamp(settings.Waves + direction, 1, ZoneSettings.MaxWaves);
            if (waves == settings.Waves)
                return;

            settings.Waves = waves;
            _dirty = true;
            SetStatus($"Zone {_selectedZone}: {waves} wave{(waves == 1 ? "" : "s")}");
        }

        private void UpdateModeButtons()
        {
            _wavesDownButton.IsVisible = _zoneMode;
            _wavesUpButton.IsVisible = _zoneMode;
        }

        private static Color ZoneColor(int zone) => ZoneColors[(zone - 1) % ZoneColors.Length];

        // --- Files --- //

        private void Save()
        {
            string name = _nameBox.Text;
            if (!RoomStorage.IsValidName(name))
            {
                SetStatus("Name: letters, digits, - and _ only");
                return;
            }

            Room.Name = name;

            try
            {
                string path = RoomStorage.Save(Room);
                _dirty = false;
                SetStatus($"Saved {name}.json" + (RoomStorage.SourceDirectory == null ? " (exe folder only)" : ""));
                System.Diagnostics.Debug.WriteLine("[RoomEditor] Saved " + path);
            }
            catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException)
            {
                SetStatus("Save failed: " + e.Message);
            }
        }

        private void Load()
        {
            string name = _nameBox.Text;

            if (!RoomStorage.Exists(name))
            {
                SetStatus($"No room named '{name}'");
                return;
            }

            if (!ConfirmDiscard("load"))
                return;

            Room room = RoomStorage.Load(name, Tiles);
            if (room == null)
            {
                SetStatus($"'{name}' is empty or broken");
                return;
            }

            _gameManager.SetRoom(room);
            _undo.Clear();
            _dirty = false;
            SetStatus($"Loaded {name} ({room.Width} x {room.Height})");
        }

        private void NewRoom()
        {
            if (!ConfirmDiscard("new"))
                return;

            string name = RoomStorage.IsValidName(_nameBox.Text) ? _nameBox.Text : "new_room";
            var room = new Room(name, 30, 17, Tiles);

            TileType wall = Tiles.FirstSolid();
            if (wall != null)
                room.FillBorder(wall);

            _nameBox.SetText(name);
            _gameManager.SetRoom(room);
            _gameManager.Camera.CenterOn(room.PixelSize / 2f, room.PixelSize);
            _undo.Clear();
            _dirty = true;
            SetStatus("New 30 x 17 room - Save to keep it");
        }

        // Fills the name box with the next saved room (press Load to open it)
        private void NextRoomName()
        {
            List<string> rooms = RoomStorage.ListRooms();
            if (rooms.Count == 0)
            {
                SetStatus("No saved rooms yet");
                return;
            }

            int index = rooms.FindIndex(r => string.Equals(r, _nameBox.Text, StringComparison.OrdinalIgnoreCase));
            _nameBox.SetText(rooms[(index + 1) % rooms.Count]);
            SetStatus("Press Load to open it");
        }

        // Unsaved changes need a second click within a few seconds
        private bool ConfirmDiscard(string action)
        {
            if (!_dirty || _pendingConfirm == action)
            {
                _pendingConfirm = null;
                _confirmTimer = 0f;
                return true;
            }

            _pendingConfirm = action;
            _confirmTimer = ConfirmSeconds;
            SetStatus("Unsaved changes! Click again to discard");
            return false;
        }

        // --- Drawing --- //

        // Drawn inside the world SpriteBatch (same camera transform as the room)
        public void DrawWorldOverlay(SpriteBatch spriteBatch)
        {
            int size = Room.TileSize;
            Rectangle bounds = new Rectangle(0, 0, Room.Width * size, Room.Height * size);
            Rectangle visible = _gameManager.Camera.VisibleArea;
            Color grid = new Color(0, 0, 0, 40);

            int left = Math.Max(0, visible.Left / size), right = Math.Min(Room.Width, visible.Right / size + 1);
            int top = Math.Max(0, visible.Top / size), bottom = Math.Min(Room.Height, visible.Bottom / size + 1);

            for (int x = left; x <= right; x++)
                spriteBatch.Draw(_pixel, new Rectangle(x * size - 1, top * size, 2, (bottom - top) * size), grid);
            for (int y = top; y <= bottom; y++)
                spriteBatch.Draw(_pixel, new Rectangle(left * size, y * size - 1, (right - left) * size, 2), grid);

            // Combat zones: faint in Tiles mode, strong in Zones mode
            float zoneAlpha = _zoneMode ? 0.45f : 0.15f;
            for (int x = left; x < right; x++)
            {
                for (int y = top; y < bottom; y++)
                {
                    int zone = Room.GetZone(x, y);
                    if (zone != 0)
                        spriteBatch.Draw(_pixel, new Rectangle(x * size, y * size, size, size), ZoneColor(zone) * zoneAlpha);
                }
            }

            DrawOutline(spriteBatch, bounds, 4, new Color(255, 80, 80));

            Color brush = _zoneMode ? ZoneColor(_selectedZone) : SelectedTile.Color;
            Color eraseBrush = _zoneMode ? Color.Black * 0.3f : Tiles.Default.Color;

            if (_rectStart != null && _hoverTile != null)
            {
                Point a = _rectStart.Value, b = _hoverTile.Value;
                var rect = new Rectangle(
                    Math.Min(a.X, b.X) * size, Math.Min(a.Y, b.Y) * size,
                    (Math.Abs(a.X - b.X) + 1) * size, (Math.Abs(a.Y - b.Y) + 1) * size);

                Color preview = _rectErases ? eraseBrush : brush;
                spriteBatch.Draw(_pixel, rect, preview * 0.6f);
                DrawOutline(spriteBatch, rect, 3, Color.Yellow);
            }
            else if (_hoverTile != null)
            {
                var rect = new Rectangle(_hoverTile.Value.X * size, _hoverTile.Value.Y * size, size, size);
                spriteBatch.Draw(_pixel, rect, brush * 0.5f);
                DrawOutline(spriteBatch, rect, 3, Color.Yellow);
            }
        }

        // Drawn on top of everything with its own SpriteBatch
        public void DrawUI(SpriteBatch spriteBatch)
        {
            spriteBatch.Begin(transformMatrix: _scaleMatrix);

            spriteBatch.Draw(_pixel, new Rectangle(PanelX, 0, PanelWidth, 1080), PanelColor);

            int x = PanelX + Margin;
            DrawText(spriteBatch, _zoneMode ? "ROOM EDITOR - ZONES" : "ROOM EDITOR - TILES", x, 20, TextColor);
            DrawText(spriteBatch, "Room name", x, 70, MutedColor);
            _nameBox.Draw(spriteBatch);

            DrawText(spriteBatch, $"Size: {Room.Width} x {Room.Height}", x, 293, MutedColor);

            foreach (Button button in _buttons)
                button.Draw(spriteBatch);

            int infoY = _zoneMode ? DrawZonePalette(spriteBatch, x) : DrawTilePalette(spriteBatch, x);

            // Hovered tile + status + help
            if (_hoverTile != null)
            {
                Point hover = _hoverTile.Value;
                int zone = Room.GetZone(hover.X, hover.Y);
                string zoneText = zone == 0 ? "" : $"  (zone {zone})";
                DrawText(spriteBatch, $"{hover.X}, {hover.Y}: {Room.GetTile(hover.X, hover.Y).Name}{zoneText}", x, infoY, MutedColor);
            }

            DrawWrapped(spriteBatch, (_dirty ? "* " : "") + _status, x, infoY + 40, PanelWidth - Margin * 2, TextColor);

            string[] help =
            {
                "LMB paint   RMB erase",
                "Shift+drag  rectangle",
                "Tab         tiles / zones",
                "WASD        move view",
                "Ctrl+Z / Ctrl+S",
                "F1 / Esc    close",
            };
            for (int i = 0; i < help.Length; i++)
                DrawText(spriteBatch, help[i], x, 1080 - Margin - (help.Length - i) * 34, MutedColor, 0.75f);

            spriteBatch.End();
        }

        // Returns the Y below the palette
        private int DrawTilePalette(SpriteBatch spriteBatch, int x)
        {
            for (int i = 0; i < Tiles.Tiles.Count; i++)
            {
                TileType tile = Tiles.Tiles[i];
                int y = PaletteTop + i * PaletteRowHeight;
                var row = new Rectangle(PanelX + 8, y, PanelWidth - 16, PaletteRowHeight - 4);

                // SpriteBatch expects premultiplied colors, so fade with * instead of a low alpha value
                if (i == _selectedTile)
                    spriteBatch.Draw(_pixel, row, Color.White * 0.15f);

                var swatch = new Rectangle(x, y + 4, 34, 34);
                spriteBatch.Draw(_pixel, swatch, tile.Color);
                DrawOutline(spriteBatch, swatch, 1, MutedColor);

                string key = i < 9 ? (i + 1).ToString() : " ";
                DrawText(spriteBatch, $"{key}  {tile.Name}", x + 48, y + 3, i == _selectedTile ? TextColor : MutedColor);
            }

            return PaletteTop + Tiles.Tiles.Count * PaletteRowHeight + 10;
        }

        // Zones 1-9 as a 3x3 grid. Zones used in this room show their wave count ("2w"); unused ones are dimmed.
        private int DrawZonePalette(SpriteBatch spriteBatch, int x)
        {
            List<int> used = Room.GetUsedZones();

            for (int zone = 1; zone <= Room.MaxZones; zone++)
            {
                int column = (zone - 1) % ZoneGridColumns;
                int row = (zone - 1) / ZoneGridColumns;
                var cell = new Rectangle(x + column * ZoneCellWidth, PaletteTop + row * ZoneCellHeight, ZoneCellWidth - 6, ZoneCellHeight - 6);
                bool isUsed = used.Contains(zone);

                if (zone == _selectedZone)
                {
                    spriteBatch.Draw(_pixel, cell, Color.White * 0.15f);
                    DrawOutline(spriteBatch, cell, 2, TextColor);
                }

                var swatch = new Rectangle(cell.X + 6, cell.Y + 8, 22, 22);
                spriteBatch.Draw(_pixel, swatch, ZoneColor(zone) * (isUsed ? 1f : 0.4f));

                string label = isUsed ? $"{zone} {Room.GetZoneSettings(zone).Waves}w" : zone.ToString();
                DrawText(spriteBatch, label, cell.X + 36, cell.Y + 5, zone == _selectedZone ? TextColor : MutedColor, 0.75f);
            }

            DrawText(spriteBatch, $"Zone {_selectedZone} waves: {Room.GetZoneSettings(_selectedZone).Waves}", x, WavesRowY + 8, TextColor, 0.75f);

            return WavesRowY + 56;
        }

        // --- Helpers --- //

        private Button AddButton(Rectangle rect, string text, Action onClick)
        {
            var button = new Button(rect, text, _font, _pixel, ButtonColor, Color.Black, ButtonHover)
            {
                OnClick = onClick,
            };
            _buttons.Add(button);
            return button;
        }

        private Vector2 ClampCamera(Vector2 position)
        {
            const float slack = 400f;
            Vector2 max = Vector2.Max(Room.PixelSize - Camera.ViewSize, Vector2.Zero) + new Vector2(slack);
            return Vector2.Clamp(position, new Vector2(-slack), max);
        }

        private void SetStatus(string text) => _status = text;

        private bool Pressed(KeyboardState keys, Keys key) => keys.IsKeyDown(key) && _previousKeys.IsKeyUp(key);

        private static bool JustPressed(ButtonState now, ButtonState before) =>
            now == ButtonState.Pressed && before == ButtonState.Released;

        private void DrawText(SpriteBatch spriteBatch, string text, float x, float y, Color color, float scale = 0.85f)
        {
            spriteBatch.DrawString(_font, text, new Vector2(x, y), color, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
        }

        // Breaks text into lines that fit the panel
        private void DrawWrapped(SpriteBatch spriteBatch, string text, float x, float y, float maxWidth, Color color, float scale = 0.85f)
        {
            string line = "";
            float lineHeight = _font.LineSpacing * scale;

            foreach (string word in text.Split(' '))
            {
                string candidate = line.Length == 0 ? word : line + " " + word;

                if (line.Length > 0 && _font.MeasureString(candidate).X * scale > maxWidth)
                {
                    DrawText(spriteBatch, line, x, y, color, scale);
                    y += lineHeight;
                    line = word;
                }
                else
                {
                    line = candidate;
                }
            }

            if (line.Length > 0)
                DrawText(spriteBatch, line, x, y, color, scale);
        }

        private void DrawOutline(SpriteBatch spriteBatch, Rectangle rect, int thickness, Color color)
        {
            spriteBatch.Draw(_pixel, new Rectangle(rect.Left, rect.Top, rect.Width, thickness), color);
            spriteBatch.Draw(_pixel, new Rectangle(rect.Left, rect.Bottom - thickness, rect.Width, thickness), color);
            spriteBatch.Draw(_pixel, new Rectangle(rect.Left, rect.Top, thickness, rect.Height), color);
            spriteBatch.Draw(_pixel, new Rectangle(rect.Right - thickness, rect.Top, thickness, rect.Height), color);
        }

        public void Dispose()
        {
            _pixel.Dispose();
        }
    }
}
#endif
