using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace AirborneLogistics
{
    public sealed partial class Duel
    {
        private static Duel? patrolHost;
        private readonly Dictionary<Aircraft, int> legs = new();

        // The stock combat state checks NoTarget once per second, and also runs it
        // every physics frame. Set the initial heading and refresh idle navigation after the normal check.
        [HarmonyPatch(typeof(AIPilotCombatModes), "NoTarget")]
        [HarmonyPostfix]
        private static void Patrol(Unit ___currentTarget, WeaponInfo ___currentWeaponInfo, Aircraft ___aircraft, Pilot ___pilot,
            AIPilotCombatModes __instance, ref GlobalPosition ___destination,
            ref float ___timeWithoutTarget, ref float ___targetHeight,
            CombatAI.TargetSearchResults ___targetSearchResults)
        {
            if (___targetSearchResults.outOfAmmo && (!LifelinePatrol(___aircraft) ||
                !___aircraft.weaponStations.Any(station => station.Ammo > 0 &&
                    (station.WeaponInfo.gun || station.WeaponInfo.missile)))) return;
            if (___currentTarget != null && !___currentTarget.disabled && ___currentWeaponInfo != null) return;
            AssignLeg(___aircraft, ___pilot, __instance, ref ___destination,
                ref ___timeWithoutTarget, ref ___targetHeight, false);
        }

        [HarmonyPatch(typeof(AIHeloCombatState), "NoTarget")]
        [HarmonyPostfix]
        private static void VerticalPatrol(Aircraft ___aircraft, Pilot ___pilot,
            AIHeloCombatState __instance, ref GlobalPosition ___destination,
            ref float ___timeWithoutTarget, ref float ___desiredHeight)
        {
            AssignLeg(___aircraft, ___pilot, __instance, ref ___destination,
                ref ___timeWithoutTarget, ref ___desiredHeight, true);
        }

        private static void AssignLeg(Aircraft a, Pilot pilot, PilotBaseState state,
            ref GlobalPosition destination, ref float idleTime, ref float height, bool vertical)
        {
            if (patrolHost == null || patrolHost.finished || a == null || !a.IsServer ||
                !a.LocalSim || a.disabled || a.Player != null || pilot == null ||
                pilot.playerControlled || pilot.currentState != state ||
                a == patrolHost.pair[0] || a == patrolHost.pair[1] || Objective(a) ||
                (CurrentMode == Mode.Lifeline && !LifelinePatrol(a))) return;
            var positions = patrolHost.legs;
            if (!positions.TryGetValue(a, out int previous))
                patrolHost.Logger.LogInfo($"Central patrol assigned to {a.unitName} ({a.persistentID})");
            if (CurrentMode == Mode.Lifeline)
            {
                string name = a.NetworkUniqueName;
                if (!int.TryParse(name.Substring(name.LastIndexOf('_') + 1), out int patrolSlot) ||
                    patrolSlot < 0 || patrolSlot >= LifelineRound.MaxRedFighters) return;
                if (patrolHost.operation?.SetLifelinePatrol(a, patrolSlot, ref previous, ref destination, ref height) == true)
                {
                    positions[a] = previous;
                    idleTime = 0;
                }
                return;
            }

            int slot = a.GetInstanceID() & int.MaxValue;
            int direction = CentralPatrol.Leg(a.GlobalPosition().x, previous);
            positions[a] = direction;
            idleTime = 0;
            height = vertical ? 750 : CentralPatrol.Altitude(slot);
            destination = new GlobalPosition(direction * 12000, height, (slot % 5 - 2) * 1200);
        }
    }
}
