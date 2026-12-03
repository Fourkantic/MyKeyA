using System;
using System.Collections.Generic;
using LiteNetLib.Utils;

namespace MyKeyA
{
    // First byte of every network message
    internal enum MessageType : byte
    {
        // Server -> Client
        LobbyState,
        StartGame,
        PlayerPositions,   // every player's latest position + velocity, sent whenever one changes

        // Client (host only) -> Server
        RequestStart,
        CancelStart,
        SetDifficulty,

        // Client (any player) -> Server
        PlayerPosition,    // this client's own cube position + velocity

        // Added in v0.2. New types go at the end so the earlier byte values stay the same.
        ShotFired,         // Client -> Server: this client fired a bullet
        PlayerShot,        // Server -> Clients: someone else fired a bullet (to draw it)

        // Combat in multiplayer. The server only forwards these; what's inside is up to CombatSync.
        HostEvent,         // host -> Server -> everyone else, reliable + in order (zone changes, spawns, deaths)
        HostState,         // host -> Server -> everyone else, newest wins (enemy positions)
        PlayerEvent,       // any player -> Server -> everyone else, reliable (hits, health). Server adds the sender's id.
        ReturnToLobby,     // host -> Server: the run is over, go back to the lobby
        ReturnedToLobby,   // Server -> everyone: the run is over, show the lobby
    }

    // One entry in a PlayerPositions message.
    // Sequence goes up by one every time that player sends, so repeats of an old update can be ignored.
    internal readonly record struct PlayerPosition(int PlayerId, ushort Sequence, float X, float Y, float VelocityX, float VelocityY);

    // A bullet fired by another player, only drawn (the shooter's own game decides what it hits).
    // X/Y is where it started (center), Direction is normalized.
    internal readonly record struct RemoteShot(int PlayerId, float X, float Y, float DirectionX, float DirectionY, float Speed, float Range);

    // The room everyone plays in, as sent by the host. Rows empty = load the room file locally.
    // ZoneRows/ZoneSettings are the combat zone layer (empty when the room has no zones).
    internal sealed record RoomData(
        string Name,
        string[] Rows,
        string[] ZoneRows,
        IReadOnlyList<World.ZoneSettings> ZoneSettings)
    {
        // Wire format, used by the StartGame message. room = null writes an empty room.
        public static void Write(NetDataWriter writer, RoomData room)
        {
            writer.Put(room?.Name ?? "");
            writer.PutArray(room?.Rows ?? Array.Empty<string>());
            writer.PutArray(room?.ZoneRows ?? Array.Empty<string>());

            IReadOnlyList<World.ZoneSettings> settings = room?.ZoneSettings ?? Array.Empty<World.ZoneSettings>();
            int count = Math.Min(settings.Count, byte.MaxValue);
            writer.Put((byte)count);
            for (int i = 0; i < count; i++)
            {
                writer.Put((byte)settings[i].Id);
                writer.Put((byte)settings[i].Waves);
            }
        }

        public static RoomData Read(NetDataReader reader)
        {
            string name = reader.GetString();
            string[] rows = reader.GetStringArray();
            string[] zoneRows = reader.GetStringArray();

            int count = reader.GetByte();
            var settings = new List<World.ZoneSettings>(count);
            for (int i = 0; i < count; i++)
                settings.Add(new World.ZoneSettings { Id = reader.GetByte(), Waves = reader.GetByte() });

            return new RoomData(name, rows, zoneRows, settings);
        }
    }

    // Sent once when the countdown ends
    internal sealed record StartGameInfo(Difficulty Difficulty, RoomData Room);

    // What a client knows about the lobby it is in. Sent by the server whenever something changes.
    internal sealed class LobbyState
    {
        public List<string> PlayerNames { get; } = new();

        // Stable id per player (same order as PlayerNames). Unlike the index it doesn't change when someone leaves.
        public List<int> PlayerIds { get; } = new();

        // Index into PlayerNames for this client. Index 0 is always the host.
        public int LocalPlayerIndex { get; set; }

        public int LocalPlayerId => PlayerIds[LocalPlayerIndex];

        public Difficulty Difficulty { get; set; }

        // Seconds left before the game starts, or -1 when no countdown is running
        public float Countdown { get; set; } = -1f;

        public int PlayerCount => PlayerNames.Count;
        public bool IsHost => LocalPlayerIndex == 0;
        public bool IsCountingDown => Countdown >= 0f;
        public bool CanStart => PlayerCount >= Server.MinPlayersToStart;
    }
}
