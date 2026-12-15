namespace AirborneLogistics
{
    internal sealed class LifelineRound
    {
        internal const int RetrySeconds = 10;
        internal const int MaxBlueCombatAircraft = 6;
        private const int MinRedFighters = 8;
        internal const int MaxRedFighters = 12;
        private const float SearchReportDelay = 60;
        internal bool Started { get; private set; }
        internal bool Live { get; private set; }
        internal bool SearchPending => !searchResolved;
        private float readyAt;
        private float? cruisingSince;
        private float searchReportAt;
        private bool searchResolved;

        internal static int BlueBackfill(int pilots) =>
            System.Math.Max(0, MaxBlueCombatAircraft - pilots);

        internal static int RedFighters(int pilots) =>
            System.Math.Min(MaxRedFighters, System.Math.Max(MinRedFighters, BlueBackfill(pilots) + 2 * pilots));

        internal bool CanLaunch(float now, bool blueReady) =>
            now >= readyAt && (Started || blueReady);

        internal void Launched(float now)
        {
            Started = true;
            searchReportAt = now + SearchReportDelay;
            searchResolved = false;
        }

        internal bool ShouldReportSearchArea(float now, bool redHasContact)
        {
            if (redHasContact) searchResolved = true;
            if (!Live || searchResolved || now < searchReportAt) return false;
            searchResolved = true;
            return true;
        }

        internal Result Observe(float now, Flight flight)
        {
            if (flight == Flight.Lost)
            {
                if (Live) return Result.WestWins;
                cruisingSince = null;
                readyAt = now + RetrySeconds;
                return Result.Replace;
            }
            if (flight != Flight.Airborne) cruisingSince = null;
            else
            {
                cruisingSince ??= now;
                if (now - cruisingSince.Value >= 5) Live = true;
            }
            return Live ? Result.Live : Result.Wait;
        }
    }
}
