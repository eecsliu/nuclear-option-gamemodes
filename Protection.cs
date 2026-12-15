using HarmonyLib;
using NuclearOption.Networking;

namespace AirborneLogistics
{
    public sealed partial class Duel
    {
        private static bool Support(Unit? u) => u != null &&
            u.NetworkUniqueName?.StartsWith("Ops_Service_", System.StringComparison.Ordinal) == true &&
            CurrentMode >= Mode.Lifeline;

        private static bool Protected(Unit? u) => Support(u) ||
            Intelligence(u);

        // Stop enemy contact replication at the host. Also filter manual selection on modded clients.
        [HarmonyPatch(typeof(FactionHQ), nameof(FactionHQ.RpcUpdateTrackingInfo))]
        [HarmonyPrefix]
        private static bool Track(FactionHQ __instance, PersistentID __0)
        {
            if (CurrentMode < Mode.Lifeline || !__0.TryGetUnit(out Unit unit) || unit.NetworkHQ == __instance)
                return true;
            return !Support(unit) && (!Intelligence(unit) || InIntelTrackingRange(__instance, unit));
        }

        [HarmonyPatch(typeof(WeaponManager), nameof(WeaponManager.AddTargetList))]
        [HarmonyPrefix]
        private static bool SelectTarget(Unit __0, Aircraft ___aircraft) =>
            !Support(__0) || (___aircraft != null && ___aircraft.NetworkHQ == __0.NetworkHQ);

        // Remote players sync the whole target list without calling AddTargetList.
        [HarmonyPatch(typeof(WeaponManager), nameof(WeaponManager.SetTargetList))]
        [HarmonyPostfix]
        private static void FilterTargets(WeaponManager __instance, Aircraft ___aircraft)
        {
            if (CurrentMode < Mode.Lifeline) return;
            var targets = __instance.GetTargetList();
            for (int i = targets.Count - 1; i >= 0; i--)
                if (!SelectTarget(targets[i], ___aircraft)) targets.RemoveAt(i);
        }

        [HarmonyPatch(typeof(Airbase), nameof(Airbase.TrySpawnAircraft))]
        [HarmonyPrefix]
        private static bool AllowAirfieldSpawn(Player __0, AircraftDefinition __1, ref Airbase.TrySpawnResult __result)
        {
            if (__0 != null)
            {
                if (CurrentMode != Mode.Lifeline) return true;
                if (__0.HQ?.faction.factionName == "Boscali")
                {
                    patrolHost?.operation?.TrimBlueBackfill(CountLifelinePlayers(__0.HQ));
                    return true;
                }
                __result = default;
                return false;
            }
            if (!CentralPatrol.SixVsSix(MissionManager.CurrentMission?.missionSettings?.description))
                return true;
            // Stock backfill tries the next airframe if the field declines a spawn.
            // Duel tankers use the separate airborne spawner.
            return __1 != null && __1.jsonKey == "SmallFighter1";
        }

        // In this build both RegisterHit and the server's deferred HitOnPhysicsFrame
        // resolve bullets through ArmorPenetrate. Missile.PenetrateObject also calls it.
        [System.ThreadStatic] private static int penetration;
        [System.ThreadStatic] private static int missile;

        [HarmonyPatch(typeof(DamageEffects), nameof(DamageEffects.ArmorPenetrate))]
        [HarmonyPrefix]
        private static void EnterHit() => penetration++;
        [HarmonyPatch(typeof(DamageEffects), nameof(DamageEffects.ArmorPenetrate))]
        [HarmonyFinalizer]
        private static void ExitHit() => penetration--;
        [HarmonyPatch(typeof(Missile), "PenetrateObject")]
        [HarmonyPrefix]
        private static void EnterMissile() => missile++;
        [HarmonyPatch(typeof(Missile), "PenetrateObject")]
        [HarmonyFinalizer]
        private static void ExitMissile() => missile--;

        private static bool PermitDamage(Unit u) => OperationRules.AllowDamage(
            Support(u), Intelligence(u), penetration, missile);

        [HarmonyPatch(typeof(Aircraft), nameof(Aircraft.RpcDamage))]
        [HarmonyPrefix]
        private static bool ReplicateDamage(Aircraft __instance) => PermitDamage(__instance);

        private static bool PartHit(IDamageable __instance) => CurrentMode < Mode.Lifeline ||
            PermitDamage(__instance.GetUnit());

        private void InstallProtection()
        {
            foreach (var type in new[] { typeof(UnitPart), typeof(Pilot), typeof(Turbofan),
                typeof(SoftBodyRotor), typeof(SwashRotor) })
                patches.Patch(AccessTools.Method(type, "TakeDamage"),
                    prefix: new HarmonyMethod(typeof(Duel), nameof(PartHit)));
        }
    }
}
