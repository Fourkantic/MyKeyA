using System.Collections.Generic;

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
    }

    // One entry in a PlayerPositions message.
    // Sequence goes up by one every time that player sends, so repeats of an old update can be ignored.
    internal readonly record struct PlayerPosition(int PlayerId, ushort Sequence, float X, float Y, float VelocityX, float VelocityY);

    // Sent once when the countdown ends. Rows is the host's room (empty = load the room file locally).
    internal sealed record StartGameInfo(Difficulty Difficulty, string RoomName, IReadOnlyList<string> Rows);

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
