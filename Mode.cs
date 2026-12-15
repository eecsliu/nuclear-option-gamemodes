namespace AirborneLogistics
{
    internal enum Mode { None, Duel, Lifeline, Airlift, Rearguard }

    internal static class OperationRules
    {
        internal static bool Arrived(float aboveGround, float horizontalDistance) =>
            aboveGround >= 75 && horizontalDistance <= 2000;

        internal static bool AllowDamage(bool service, bool intel, int penetration, int missile) =>
            !service && (!intel || (penetration > 0 && missile == 0));
    }
}
