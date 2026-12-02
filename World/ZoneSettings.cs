namespace MyKeyA.World
{
    // Per-room setup for one combat zone, saved in the room's JSON file so a room
    // always plays the same way wherever it's used. Add more options here later.
    internal sealed class ZoneSettings
    {
        public const int MaxWaves = 9;

        public int Id { get; set; }

        // How many waves of enemies must be beaten before the zone opens again
        public int Waves { get; set; } = 1;
    }
}
