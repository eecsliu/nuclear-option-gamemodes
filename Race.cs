namespace AirborneLogistics
{
    internal sealed class Sortie
    {
        internal const int Cooldown = 60;
        internal const int Population = 60;
        internal const int Capacity = 20;
        internal int Waiting { get; private set; } = Population;
        internal int Aboard { get; private set; }
        internal int Score { get; private set; }
        internal bool Flying { get; private set; }
        internal float ReadyAt { get; private set; }
        internal float LastDelivery { get; private set; }
        internal bool Available(float now) => !Flying && now >= ReadyAt && Waiting > 0;
        internal void Depart() => Flying = true;

        internal void Pickup()
        {
            if (!Flying || Aboard != 0) return;
            Aboard = System.Math.Min(Waiting, Capacity);
            Waiting -= Aboard;
        }

        internal void Complete(float now, bool delivered, bool evacuation)
        {
            if (!Flying) return;
            Flying = false;
            ReadyAt = now + Cooldown;
            if (delivered)
            {
                Score += evacuation ? Aboard : 1;
                LastDelivery = now;
            }
            Aboard = 0;
        }
    }

    internal sealed class Race
    {
        internal const int Duration = 45 * 60;
        internal readonly Sortie[] Teams = { new(), new() };
        internal int Goal { get; private set; } = 3;
        internal int Winner()
        {
            if (Teams[0].Score >= Goal && Teams[1].Score >= Goal) Goal++;
            if (Teams[0].Score >= Goal) return 0;
            if (Teams[1].Score >= Goal) return 1;
            return -1;
        }

        internal const int Draw = -2;
        internal int EvacuationWinner(float elapsed)
        {
            var east = Teams[0];
            var west = Teams[1];
            if (elapsed < Duration && east.Waiting + west.Waiting + east.Aboard + west.Aboard > 0)
                return -1;
            if (east.Score != west.Score) return east.Score > west.Score ? 0 : 1;
            if (east.LastDelivery == west.LastDelivery) return Draw;
            return east.LastDelivery < west.LastDelivery ? 0 : 1;
        }
    }
}
