namespace AirborneLogistics
{
    internal enum LifelineDifficulty { Easy, Normal, Hard }

    internal sealed class LifelineRound
    {
        internal const int RetrySeconds = 10;
        internal const int MaxBlueCombatAircraft = 6;
        internal const int MaxRedFighters = 12;
        private const float SearchReportDelay = 60;
        internal bool Started { get; private set; }
        internal bool Live { get; private set; }
        internal bool SearchPending => !searchResolved;
        private float readyAt;
        private float? cruisingSince;
        private float? strandedSince;
        private float searchReportAt;
        private bool searchResolved;

        internal static int BlueSlots(LifelineDifficulty difficulty) =>
            difficulty == LifelineDifficulty.Hard ? 4 : MaxBlueCombatAircraft;

        internal static int BlueBackfill(LifelineDifficulty difficulty, int pilots) =>
            System.Math.Max(0, BlueSlots(difficulty) - pilots);

        internal static int RedFighters(LifelineDifficulty difficulty, int pilots)
        {
            bool easy = difficulty == LifelineDifficulty.Easy;
            int minimum = easy ? 6 : 8;
            int perPilot = easy ? 2 : 3;
            // Hard changes the Blue roster only. Use the same opposition as Normal.
            int wingmen = BlueBackfill(LifelineDifficulty.Normal, pilots);
            return System.Math.Min(MaxRedFighters, System.Math.Max(minimum, wingmen + perPilot * pilots));
        }

        internal bool CanLaunch(float now, bool blueReady) =>
            now >= readyAt && (Started || blueReady);

        internal void Launched(float now)
        {
            Started = true;
            strandedSince = null;
            searchReportAt = now + SearchReportDelay;
            searchResolved = false;
        }

        internal bool IsStranded(float now, float aboveGround, float speed) =>
            Round.Stranded(now, aboveGround, speed, ref strandedSince);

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
