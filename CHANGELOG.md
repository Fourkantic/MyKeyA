# Changelog

Every change to MyKeyA, newest version first.

- **Versions follow the development phases in README.md.** Each phase gets its own version (Phase 1 = v0.1, Phase 2 = v0.2, ...). A version that is still being worked on is marked *in progress*.
- **Inside a version, changes are grouped by area** (Combat, Player, World & Rooms, ...) so they're easy to find.
- **Each entry starts with its type:**
  - **Added**: new feature
  - **Changed**: existing behavior works differently
  - **Fixed**: bug fix (bugs come from `BugsAndIssues.md`)
  - **Removed**: taken out
- Fixes that haven't been tested in the game yet are marked *(needs testing)*.

---

## v0.2: Phase 2, Basic gameplay *(in progress)*

Started 2026-12-02.

### Combat
- **Added** Shooting. Bullets fly straight, stop at walls, and disappear after about 700 px. The player can fire once every 0.3 s.
- **Added** Two aim modes: *Mouse* (hold left click to shoot toward the cursor) and *Arrow keys* (4 directions; the last arrow pressed wins).
- **Added** Combat zones. When a player steps fully inside a zone, a 2.5 s countdown starts. Then every opening around the zone fills with furniture, players still outside are pulled in, and waves of enemies spawn. After the last wave the furniture disappears and the zone stays cleared.
- **Added** The countdown shows see-through "ghost" furniture in the openings, getting more solid as the seal gets close.
- **Added** Waves are picked from spawn patterns (corners, ring, sides, cluster) or placed randomly. Enemies don't spawn within 3 tiles of the player when there's room elsewhere.
- **Added** Enemies blink for 0.6 s before they move or can be hit, so spawns are never a surprise hit.
- **Added** Enemy types: Employee (fast, 3 HP, 10 contact damage) and Wardrobe (big, slow, 8 HP, 20 contact damage). The names are placeholders.
- **Added** Enemies walk straight at the player, slide along walls, push apart so they don't stack, flash white when hit, and show an HP bar once damaged.
- **Added** Contact damage: touching an enemy hurts the player.
- **Changed** Countdown telegraph: the whole floor used to flash red, which looked like a floor hazard. It now shows ghost furniture in the openings.
- **Removed** The "Enemy" spawn tile from the first enemy prototype, replaced by combat zones.

### Player
- **Added** Health: 100 HP.
- **Added** I-frames: after a hit the player can't be hurt for 1 s and blinks.
- **Added** Knockback: a short shove away from whatever hit the player.
- **Added** Death: in singleplayer the player goes dark, and a "You died" screen follows 1 s later.
- **Changed** With *Arrow keys* aiming, only WASD moves. The arrow keys shoot instead.

### World & Rooms
- **Added** Combat zone layer in room files (`"Zones"`, numbered 1–9) and per-zone settings (`"ZoneSettings"`, waves for now). Rooms without zones save exactly as before.
- **Added** `"Barrier": true` tile flag in `tiles.json`, for the tile that seals zones (Furniture).
- **Changed** Wall-sliding movement moved into `Room.MoveBox`, so the player and enemies share it.

### Data files
- **Added** `Data/enemies.json`: enemy types (color, size, speed, health, contact damage).
- **Added** `Data/floors.json`: each floor's enemy pool (with weights) and enemies per random wave. Only the first floor is used until floors exist.
- **Added** `Data/spawnpatterns.json`: spawn formations, with a weight for how often each one (or random placement) is picked.

### Room editor
- **Added** Zones mode (**Tab**): paint zones 1–9 on an invisible layer, and set each zone's waves with − / +.
- **Added** Zones show as a faint colored overlay in Tiles mode and a strong one in Zones mode.
- **Changed** Undo also covers zone painting.
- **Changed** Opening or closing the editor resets all zones in the room so they can be fought again.
- **Fixed** Zones panel text overlapped the status and help text. Zones are now a 3×3 grid. *(needs testing)*

### Menus & UI
- **Added** "Aim: Mouse / Arrow keys" setting in Settings, saved in `settings.json`.
- **Added** HUD health bar in the top-left with "HP / Max".
- **Added** Game Over screen ("You died"): **Try again** starts a new run on the same difficulty, **Main menu** goes back to the main menu.
- **Fixed** Clicking *Resume*, a difficulty button or *Try again* no longer fires a shot.

### Multiplayer
- **Fixed** Shots were only visible to the player who fired them (from `BugsAndIssues.md`). Each shot is now sent to the other players, who see a copy of the bullet in the shooter's color. The copies are only for show: they stop at walls but never deal damage, because the shooter's game (later the host) decides hits. *(needs testing)*
- **Changed** Network version bumped to `MyKeyA-v4` (new `ShotFired` / `PlayerShot` messages). Players on an older build get "Your game version doesn't match the host's".
- **Fixed** Combat zones didn't work in multiplayer (from `BugsAndIssues.md`). They now do, with the host's game in charge: *(needs testing)*
  - The host's game decides zone triggers, the countdown, the seal, enemy rolls, waves and enemy movement. The other players' games copy it.
  - Any living player stepping fully into a zone starts its countdown. When it seals, everyone still outside pulls themselves in.
  - Enemies chase the nearest living player.
  - The shooter's game decides bullet hits and tells the host, so hits always match what you see. The host confirms deaths for everyone.
  - Each player's game handles its own health and contact damage, and tells the others when its health changes.
- **Added** Zone layer and zone settings are sent with the start-game message, so every player has the host's zones.
- **Added** Dead teammates are drawn dark. Enemies ignore dead players.
- **Added** Team wipe: when every player is dead, everyone sees "Team wiped" for 3 s and then returns to the lobby together. The host can start a new run straight away, and new players can join again.
- **Changed** In multiplayer, fights keep running while a player is paused or tabbed out (the world can't pause for everyone).
- **Changed** Network version bumped to `MyKeyA-v5` (new combat and return-to-lobby messages).
- **Changed** Cleanup of the multiplayer combat code, with no gameplay change:
  - Host and mirror games share one set of zone state changes, including the seal.
  - The host role is stored in one place (`EncounterManager.Role`).
  - "Who is dead" is tracked once, by player id.
  - Every player works out the team wipe from the health messages, so the separate "team wiped" message is gone.
  - The start-room wire format lives in one place (`RoomData.Write`/`Read`).
  - The server forwards combat messages without copying them.
  - The health message no longer carries max health, and enemy-state packets no longer carry a type byte.
  - An enemy killed by your own bullet now disappears right away in multiplayer too. It used to stay hidden until the host confirmed.

### Known issues / not done yet
- In multiplayer, being pulled into a zone has no fade yet.
- In multiplayer, a dead player stays dead until a team wipe. Reviving on the next floor needs floors.
- Hard difficulty doesn't change anything yet.

---

## v0.1: Phase 1, Core foundation

Completed 2026-12-02 (commit `2eab0ce`).

### Player
- **Added** A player cube moved with WASD or the arrow keys, with diagonal movement normalized.
- **Added** Tile collision that slides along walls. Big moves are split into small steps so a laggy frame can't pass through a wall.

### World & Rooms
- **Added** Tile-based rooms (64 px tiles, 3–200 tiles per side) loaded from `Data/Rooms/<name>.json`.
- **Added** Tile types defined in `Data/tiles.json`: Floor, Wall, Furniture, Shelf, Spawn and Empty.
- **Added** Player spawn tiles: each lobby slot starts on its own spawn tile.
- **Added** The start room (`start.json`), plus a fallback walled room if it's missing.

### Camera
- **Added** The camera follows the player and never shows past the room's edge. Small rooms are centered.
- **Added** A 1920×1080 virtual screen, scaled to fit any window, so everyone sees the same amount of the world.

### Room editor (Debug builds only)
- **Added** In-game editor on **F1** in singleplayer: paint, erase, Shift-drag rectangles, pick tiles from a palette or with 1–9.
- **Added** Room tools: Save / Load / New / Next room, resize (W±, H±), add border walls, undo (Ctrl+Z), save (Ctrl+S).
- **Added** Asks for a second click before throwing away unsaved changes.

### Menus & UI
- **Added** Menus: Main, Gamemode, Difficulty (Normal / Hard), Settings, Exit confirm, and Pause (Esc: Resume / Settings / Leave game).
- **Added** Settings: player name, master / music / sound-effect volume, and fullscreen (borderless), saved to `%AppData%/MyKeyA/settings.json`.
- **Added** Button and text box layout loaded from `Data/buttons.json`.

### Multiplayer
- **Added** Host or join a lobby of up to 4 players. The lobby code (like `K7QM2-XRA4B`) is the host's address, scrambled.
- **Added** The host can switch which network the code points to when the PC has several.
- **Added** Lobby screen with player slots, a difficulty toggle (host), and a 3 s start countdown.
- **Added** Everyone plays in the host's copy of the start room.
- **Added** Position sync up to 30 times per second, only when something changed, plus a keep-alive. Other players are predicted between updates so they don't lag behind.
- **Added** Each player gets their own color. Players don't collide with each other.
- **Added** In multiplayer the pause menu doesn't stop the game.
