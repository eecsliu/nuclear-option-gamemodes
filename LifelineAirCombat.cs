using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using NuclearOption.Networking;
using UnityEngine;

namespace AirborneLogistics
{
    public sealed partial class Duel
    {
        private const string IntelName = "Ops_Intel";
        private const string PatrolPrefix = "Ops_Patrol_";
        private const float IntelTrackingRange = 10000;
        private static LifelineDifficulty lifelineDifficulty;
        private readonly HashSet<Player> lifelineAirStarts = new();

        private static int CountLifelinePlayers(FactionHQ hq)
        {
            var pilots = UnitRegistry.playerLookup.Values.Where(player => player != null && player.HQ == hq).ToHashSet();
            if (GameManager.GetLocalPlayer(out Player host) && host != null && host.HQ == hq)
                pilots.Add(host);
            return pilots.Count;
        }

        [HarmonyPatch(typeof(Player), "ServerApplyFaction")]
        [HarmonyPrefix]
        private static bool AllowLifelineFaction(Player __instance, FactionHQ __0) =>
            !IsLifelineMission || __0 == null ||
            (__0.faction.factionName == "Boscali" &&
                (__instance.HQ == __0 || CountLifelinePlayers(__0) < LifelineRound.BlueSlots(lifelineDifficulty)));

        private static bool Intelligence(Unit? unit) =>
            CurrentMode == Mode.Lifeline && unit != null && unit.NetworkUniqueName == IntelName;

        private static bool LifelinePatrol(Unit? unit) =>
            CurrentMode == Mode.Lifeline && unit != null &&
            unit.NetworkUniqueName?.StartsWith(PatrolPrefix, System.StringComparison.Ordinal) == true;

        [HarmonyPatch(typeof(Spawner), nameof(Spawner.SpawnAircraft))]
        [HarmonyPrefix]
        private static void LifelineSpawn(Spawner __instance, Player player, GameObject prefab, FactionHQ HQ,
            ref Hangar? spawningHangar, ref GlobalPosition globalPosition, ref Quaternion rotation,
            ref Vector3 startingVel, out Player? __state)
        {
            __state = null;
            if (CurrentMode != Mode.Lifeline || !__instance.IsServer || spawningHangar == null ||
                player == null || HQ.faction.factionName != "Boscali" || patrolHost == null ||
                patrolHost.lifelineAirStarts.Contains(player)) return;

            var inbound = Vector3.left;
            globalPosition = new GlobalPosition(22000, Random.Range(2600f, 3000f), Random.Range(-8000f, 8000f));
            rotation = Quaternion.LookRotation(inbound);
            startingVel = inbound * PatrolSpeed(prefab.GetComponent<Aircraft>().GetAircraftParameters());
            spawningHangar = null;
            __state = player;
        }

        [HarmonyPatch(typeof(Spawner), nameof(Spawner.SpawnAircraft))]
        [HarmonyPostfix]
        private static void RecordLifelineAirStart(Aircraft __result, Player? __state)
        {
            if (__result != null && __state != null) patrolHost?.lifelineAirStarts.Add(__state);
        }

        [HarmonyPatch(typeof(Aircraft), "OnStartServer")]
        [HarmonyPrefix]
        private static void NameLifelineAircraft(Aircraft __instance)
        {
            if (Intelligence(__instance)) __instance.NetworkunitName = "Intelligence Tarantula";
            else if (CurrentMode == Mode.Lifeline && Support(__instance))
                __instance.NetworkunitName = "Resupply Tanker (Tarantula)";
        }

        private static float PatrolSpeed(AircraftParameters p) =>
            Mathf.Min(p.maxSpeed, Mathf.Max(p.takeoffSpeed * 1.5f, p.cornerSpeed));

        private static bool InIntelTrackingRange(FactionHQ hq, Unit intel)
        {
            var position = intel.GlobalPosition();
            return BattlefieldGrid.GetUnitsInRangeEnumerable(position, IntelTrackingRange).Any(unit =>
                unit is Aircraft aircraft && !aircraft.disabled && !aircraft.HasEjected() &&
                aircraft.NetworkHQ == hq && !Support(aircraft) &&
                FastMath.InRange(unit.GlobalPosition(), position, IntelTrackingRange));
        }

        [HarmonyPatch(typeof(CombatAI), nameof(CombatAI.AnalyzeTarget))]
        [HarmonyPrefix]
        private static bool LifelineWeaponChoice(WeaponStation weaponStation, Unit analyzer,
            TrackingInfo trackingInfo, ref OpportunityThreat __result)
        {
            if (CurrentMode != Mode.Lifeline || !trackingInfo.TryGetUnit(out var target))
                return true;

            var operation = patrolHost?.operation;
            bool escortCanEngage = !LifelinePatrol(analyzer) ||
                operation?.WithinEscortScreen(analyzer, trackingInfo.GetPosition()) != false;
            if (escortCanEngage && !Support(target) && (!Intelligence(target) ||
                (weaponStation.WeaponInfo.gun && operation?.InterceptionLive == true)))
                return true;
            __result = new OpportunityThreat(0, 0);
            return false;
        }

        [HarmonyPatch(typeof(CombatAI), nameof(CombatAI.ChooseHQTarget))]
        [HarmonyPostfix]
        private static void LifelineGunIntercept(Unit searcher, List<WeaponStation> stationList,
            ref CombatAI.TargetSearchResults __result)
        {
            if (searcher is not Aircraft fighter || !LifelinePatrol(fighter) || fighter.radarAlt < 75 ||
                fighter.NetworkHQ.faction.factionName != "Primeva" ||
                patrolHost?.operation?.InterceptionLive != true) return;
            var hq = searcher.NetworkHQ;
            foreach (var contact in hq.trackingDatabase.Values)
            {
                if (!contact.TryGetUnit(out var target) || !Intelligence(target) || target.disabled ||
                    !hq.IsTargetBeingTracked(target) ||
                    !FastMath.InRange(searcher.GlobalPosition(), contact.GetPosition(), IntelTrackingRange))
                    continue;

                var gun = stationList.FirstOrDefault(station => station.Ammo > 0 &&
                    station.WeaponInfo.gun && station.WeaponInfo.boresight);
                if (gun != null)
                    __result = new CombatAI.TargetSearchResults(target, gun, 1f, false);
                return;
            }
        }

        private sealed partial class Operation
        {
            private const float PursuitRange = 35000;
            private const float EscortRendezvousRange = 8000;
            private const float EscortScreenRange = 12000;
            private readonly Aircraft?[,] fighters = new Aircraft?[2, LifelineRound.MaxRedFighters];
            private readonly float[,] fighterReadyAt = new float[2, LifelineRound.MaxRedFighters];
            private readonly GlobalPosition?[,] pursuitPoints = new GlobalPosition?[2, LifelineRound.MaxRedFighters];
            private AircraftDefinition? blueFighter;
            private AircraftDefinition? redFighter;
            private GlobalPosition reportedSearchCenter;
            private float searchUntil;
            private float nextEscortLaunchAt;

            internal bool InterceptionLive => extraction.Live && !ended;

            internal bool WithinEscortScreen(Unit fighter, GlobalPosition contact)
            {
                if (fighter.NetworkHQ != home[0].CurrentHQ || intel == null || intel.disabled) return true;
                var transport = intel.GlobalPosition();
                return Distance(fighter.GlobalPosition(), transport) <= EscortRendezvousRange &&
                    Distance(contact, transport) <= EscortScreenRange;
            }

            internal bool SetLifelinePatrol(Aircraft fighter, int slot, ref int leg,
                ref GlobalPosition destination, ref float height)
            {
                if (ended || fighter.radarAlt < 75) return false;
                float lane = (slot % 6 - 2.5f) * 2500;
                height = CentralPatrol.Altitude(slot);
                int side = fighter.NetworkHQ == home[0].CurrentHQ ? 0 : 1;
                if (pursuitPoints[side, slot] is GlobalPosition contact && WithinEscortScreen(fighter, contact))
                {
                    height = Mathf.Max(1500, contact.y);
                    destination = new GlobalPosition(contact.x, height, contact.z);
                }
                else if (side == 0 && intel != null && !intel.disabled)
                {
                    var transport = intel.GlobalPosition();
                    height = Mathf.Max(1000, transport.y + 400 + slot * 130);
                    var inbound = new Vector3(extractionDestination.x - transport.x, 0,
                        extractionDestination.z - transport.z).normalized;
                    float along = Distance(fighter.GlobalPosition(), transport) > EscortRendezvousRange
                        ? 1500 : slot % 2 == 0 ? 2500 : -1500;
                    var offset = inbound * along + Vector3.Cross(Vector3.up, inbound) * (lane * .35f);
                    destination = new GlobalPosition(transport.x + offset.x, height, transport.z + offset.z);
                }
                else if (side == 1 && slot % 2 == 0 && Time.time < searchUntil)
                {
                    destination = new GlobalPosition(reportedSearchCenter.x, height, reportedSearchCenter.z + lane);
                }
                else
                {
                    // Cover the reported search area and a second line east of Feldspar.
                    float west = slot % 2 == 0 ? -47000 : -12000;
                    float east = slot % 2 == 0 ? -10000 : 39000;
                    float x = fighter.GlobalPosition().x;
                    if (x <= west + 2500) leg = 1;
                    else if (x >= east - 2500 || leg == 0) leg = -1;
                    destination = new GlobalPosition(leg > 0 ? east : west, height, -6500 + lane);
                }
                return true;
            }

            private void UpdatePursuit(int side, int slot, Aircraft fighter)
            {
                var hq = fighter.NetworkHQ;
                var position = fighter.GlobalPosition();
                bool canGunIntercept = side == 1 && InterceptionLive && fighter.weaponStations.Any(station =>
                    station.Ammo > 0 && station.WeaponInfo.gun && station.WeaponInfo.boresight);
                GlobalPosition? nearest = null;
                float nearestDistance = PursuitRange;
                foreach (var contact in hq.trackingDatabase.Values)
                {
                    if (!contact.TryGetUnit(out var target) || target is not Aircraft aircraft ||
                        aircraft.disabled || aircraft.HasEjected() || aircraft.NetworkHQ == hq ||
                        Support(aircraft) || !hq.IsTargetBeingTracked(aircraft))
                        continue;

                    var trackedPosition = contact.GetPosition();
                    if (!WithinEscortScreen(fighter, trackedPosition)) continue;

                    if (Intelligence(aircraft))
                    {
                        if (!canGunIntercept || !InIntelTrackingRange(hq, aircraft) ||
                            !FastMath.InRange(position, trackedPosition, PursuitRange))
                            continue;
                        nearest = trackedPosition;
                        break;
                    }

                    float distance = Distance(position, trackedPosition);
                    if (distance >= nearestDistance) continue;
                    nearest = trackedPosition;
                    nearestDistance = distance;
                }
                pursuitPoints[side, slot] = nearest;
            }

            internal void TrimBlueBackfill(int pilots) =>
                TrimPatrols(0, LifelineRound.BlueBackfill(lifelineDifficulty, pilots));

            private void TrimPatrols(int side, int count)
            {
                for (int slot = count; slot < fighters.GetLength(1); slot++)
                {
                    var fighter = fighters[side, slot];
                    if (!ReferenceEquals(fighter, null))
                    {
                        plugin.legs.Remove(fighter!);
                        if (fighter != null)
                        {
                            if (!fighter.disabled) fighter.DisableUnit();
                            Object.Destroy(fighter.gameObject, 1);
                        }
                        fighters[side, slot] = null;
                    }
                    pursuitPoints[side, slot] = null;
                    fighterReadyAt[side, slot] = 0;
                }
            }

            private void PatrolFlights(float now, int pilots)
            {
                blueFighter ??= Encyclopedia.i.aircraft.FirstOrDefault(d => d != null && d.jsonKey == "SmallFighter1");
                redFighter ??= Encyclopedia.i.aircraft.FirstOrDefault(d => d != null &&
                    (d.unitName?.Contains("FS-12") == true ||
                     d.aircraftParameters?.aircraftName?.Contains("FS-12") == true)) ?? blueFighter;
                PatrolSide(now, 0, LifelineRound.BlueBackfill(lifelineDifficulty, pilots), blueFighter);
                PatrolSide(now, 1, LifelineRound.RedFighters(lifelineDifficulty, pilots), redFighter);
            }

            private void PatrolSide(float now, int side, int count, AircraftDefinition? definition)
            {
                TrimPatrols(side, count);
                if (definition == null) return;
                var p = definition.aircraftParameters;
                for (int slot = 0; slot < count; slot++)
                {
                    var fighter = fighters[side, slot];
                    if (!ReferenceEquals(fighter, null))
                    {
                        if (fighter != null && !fighter.disabled && !fighter.HasEjected())
                        {
                            if (fighter.radarAlt >= 75) UpdatePursuit(side, slot, fighter);
                            else pursuitPoints[side, slot] = null;
                            continue;
                        }
                        plugin.legs.Remove(fighter!);
                        if (fighter != null && !fighter.disabled) fighter.DisableUnit();
                        fighters[side, slot] = null;
                        pursuitPoints[side, slot] = null;
                        fighterReadyAt[side, slot] = now + 90;
                    }
                    if (now < fighterReadyAt[side, slot] || (side == 0 && now < nextEscortLaunchAt)) continue;

                    var hq = home[side].CurrentHQ;
                    var id = $"{PatrolPrefix}{side}_{slot}";
                    var loadout = p.GetRandomStandardLoadout(definition, hq)?.loadout;
                    if (side == 0)
                    {
                        fighters[side, slot] = LaunchFromHangar(extractionField, id, definition, loadout, slot);
                        nextEscortLaunchAt = now + 4;
                        continue;
                    }

                    var start = new GlobalPosition(redAirStart.x + (slot / 4 - 1) * 700,
                        3000 + (slot / 4) * 350, redAirStart.z + (slot % 4 - 1.5f) * 900);
                    var heading = new Vector3(redSearchOrigin.x - start.x, 0, redSearchOrigin.z - start.z).normalized;
                    fighters[side, slot] = Spawner.i.SpawnAircraft(null, definition.unitPrefab, loadout,
                        1f, default, start, Quaternion.LookRotation(heading), heading * PatrolSpeed(p),
                        null, hq, id, 1f, .7f);
                    fighterReadyAt[side, slot] = now + 3;
                }
            }
        }
    }
}
