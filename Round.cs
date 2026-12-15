namespace AirborneLogistics
{
    internal enum Flight { Waiting, Departing, Airborne, Lost }
    internal enum Result { Wait, Replace, Live, EastWins, WestWins, Draw }
    internal sealed class Round
    {
        internal bool Live { get; private set; }
        internal static bool Stranded(float now, float altitude, float speed, ref float? since)
        {
            if (!(altitude <= 5f && speed <= 5f))
            {
                since = null;
                return false;
            }
            since ??= now;
            return now - since.Value >= 15f;
        }

        internal Result Check(Flight east, Flight west)
        {
            if (Live)
            {
                if (east == Flight.Lost) return west == Flight.Lost ? Result.Draw : Result.WestWins;
                return west == Flight.Lost ? Result.EastWins : Result.Live;
            }
            if (east == Flight.Lost || west == Flight.Lost) return Result.Replace;
            if (east != Flight.Airborne || west != Flight.Airborne) return Result.Wait;
            Live = true;
            return Result.Live;
        }
    }
}
