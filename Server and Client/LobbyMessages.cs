using System.Collections.Generic;

namespace Ikeya
{
    // First byte of every network message
    internal enum MessageType : byte
    {
        // Server -> Client
        LobbyState,
        StartGame,

        // Client (host only) -> Server
        RequestStart,
        CancelStart,
        SetDifficulty,
    }

    // What a client knows about the lobby it is in. Sent by the server whenever something changes.
    internal sealed class LobbyState
    {
        public List<string> PlayerNames { get; } = new();

        // Index into PlayerNames for this client. Index 0 is always the host.
        public int LocalPlayerIndex { get; set; }

        public Difficulty Difficulty { get; set; }

        // Seconds left before the game starts, or -1 when no countdown is running
        public float Countdown { get; set; } = -1f;

        public int PlayerCount => PlayerNames.Count;
        public bool IsHost => LocalPlayerIndex == 0;
        public bool IsCountingDown => Countdown >= 0f;
        public bool CanStart => PlayerCount >= Server.MinPlayersToStart;
    }
}
