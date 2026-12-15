namespace AirborneLogistics
{
    internal static class CentralPatrol
    {
        internal const string Marker = "Tanker Duel [Ground v2] | 6v6";
        internal static bool SixVsSix(string? text) =>
            text?.StartsWith(Marker, System.StringComparison.Ordinal) == true;

        // Fly through the center before reversing. Separate the patrol lanes vertically.
        internal static int Leg(float x, int previous) =>
            x >= 9000 ? -1 : x <= -9000 ? 1 : previous != 0 ? previous : x > 0 ? -1 : 1;
        internal static float Altitude(int slot) => 3500 + (slot % 7) * 250;
        internal static float OrbitX(int side, float radius) => (side == 0 ? 1 : -1) * (radius + 2500);
    }
}
