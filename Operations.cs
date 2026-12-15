using System.Linq;
using System.Collections.Generic;
using HarmonyLib;
using NuclearOption.ModdingApi;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using NuclearOption.SavedMission.Outcomes;
using UnityEngine;

namespace AirborneLogistics
{
    public sealed partial class Duel
    {
        private Operation? operation;
        private static bool IsLifelineMission =>
            MissionManager.CurrentMission?.missionSettings?.description?.StartsWith("Operation Lifeline [v1] |") == true;

        private static Mode CurrentMode
        {
            get
            {
                if (!MissionManager.IsRunning) return Mode.None;
                if (IsDuel) return Mode.Duel;
                var text = MissionManager.CurrentMission?.missionSettings?.description;
                if (IsLifelineMission) return Mode.Lifeline;
                if (text?.StartsWith("Operation Airlift [v1] |") == true) return Mode.Airlift;
                if (text?.StartsWith("Operation Rearguard [v1] |") == true) return Mode.Rearguard;
                return Mode.None;
            }
        }

        private static float Distance(GlobalPosition a, GlobalPosition b) =>
            new Vector2(a.x - b.x, a.z - b.z).magnitude;

        private sealed partial class Operation
        {
            private readonly Duel plugin;
            private readonly Mode mode;
            private readonly Airbase[] home = new Airbase[2];
            private readonly Aircraft?[] support = new Aircraft?[2];
            private readonly HashSet<PlayerHandle> briefed = new();
            private readonly List<PlayerHandle> players = new();
            private readonly LogisticsOrbitState?[] orbits = new LogisticsOrbitState?[2];
            private AircraftDefinition def = null!;
            private GlobalPosition redAirStart;
            private Airbase extractionField = null!;
            private GlobalPosition extractionDestination;
            private GlobalPosition redSearchOrigin;
            private bool started, ended;
            private float retryAt;
            private int serial;

            internal Operation(Duel plugin, Mode mode)
            {
                this.plugin = plugin;
                this.mode = mode;
            }

            private void Announce(string message)
            {
                plugin.Logger.LogInfo(message);
                try { ServerChat.SendToAll(message, false); }
                catch (System.Exception e) { plugin.Logger.LogWarning(e.Message); }
            }

            private void Win(int side, string message)
            {
                ended = true;
                Announce(message);
                home[side].CurrentHQ.DeclareEndGame(EndType.Victory);
            }

            private bool Prepare()
            {
                def = Encyclopedia.i?.aircraft?.FirstOrDefault(d => d != null &&
                    (d.unitName?.Contains("Tarantula") == true ||
                     d.aircraftParameters?.aircraftName?.Contains("Tarantula") == true))!;
                if (def == null || Spawner.i == null || !Spawner.i.IsServer) return false;
                var bases = MissionManager.GetAllAirbase().Values.Where(b => b != null && b.IsServer &&
                    !b.disabled && !b.AttachedAirbase && b.CurrentHQ != null && b.center != null).ToArray();
                for (int i = 0; i < 2; i++)
                {
                    var team = i == 0 ? "Boscali" : "Primeva";
                    home[i] = bases.FirstOrDefault(b => b.CurrentHQ.faction.factionName == team)!;
                    if (home[i] == null) return false;
                }
                if (mode == Mode.Lifeline)
                {
                    redAirStart = NearestField(1, new GlobalPosition(-74592, 0, -28639)).center.GlobalPosition();
                    redSearchOrigin = NearestField(1, new GlobalPosition(2206, 0, 4153)).center.GlobalPosition();
                }
                return true;
            }

            private Loadout Empty()
            {
                var loadout = new Loadout();
                foreach (var slot in def.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets)
                    loadout.weapons.Add(null);
                return loadout;
            }

            private Aircraft? Launch(Airbase field, string name) =>
                LaunchFromHangar(field, name, def, Empty(), attempt);

            private Aircraft? LaunchFromHangar(Airbase field, string name, AircraftDefinition definition,
                Loadout? loadout, int hangarOffset)
            {
                var deferred = AccessTools.Field(typeof(Hangar), "waitForOpenBeforeSpawn");
                var slots = field.hangars.Where(h => h != null && !h.Disabled && deferred.GetValue(h) is false &&
                    h.CanSpawnAircraft(definition)).ToArray();
                if (slots.Length == 0) return null;
                var slot = slots[hangarOffset % slots.Length];
                var hq = field.CurrentHQ;
                bool credit = hq.GetUnitSupply(definition) == 0;
                if (credit) hq.ModifyUnitSupply(definition, 1);
                try
                {
                    if (!slot.TrySpawnAircraft(null, definition, default, loadout, 1f).Allowed) return null;
                    var obj = (GameObject)AccessTools.Field(typeof(Hangar), "spawnedObject").GetValue(slot);
                    var a = obj.GetComponent<Aircraft>();
                    a.NetworkUniqueName = name;
                    plugin.Logger.LogInfo($"Taxi requested for {name}");
                    return a;
                }
                finally
                {
                    if (credit && hq.GetUnitSupply(definition) > 0) hq.ModifyUnitSupply(definition, -1);
                }
            }

            private static float Cruise(AircraftParameters p) =>
                Mathf.Min(p.maxSpeed, Mathf.Max(p.takeoffSpeed * 1.5f, p.landingSpeed * 1.6f));

            private void ServiceFlight(int side)
            {
                var a = support[side];
                float sign = side == 0 ? 1 : -1;
                var center = new GlobalPosition(sign * 37000, 4500, -32000);
                var speed = Cruise(def.aircraftParameters);
                float radius = Mathf.Max(2200, speed * speed / 3.18f);
                if (a == null || a.disabled || a.HasEjected())
                {
                    if (!ReferenceEquals(a, null)) plugin.zones.Remove(a!);
                    string id = $"Ops_Service_{side}_{++serial}";
                    var rot = Quaternion.Euler(0, 90, 0);
                    a = Spawner.i.SpawnAircraft(null, def.unitPrefab, Empty(), 1f, default,
                        center + Vector3.forward * radius, rot, Vector3.right * speed, null,
                        home[side].CurrentHQ, id, .5f, .5f);
                    if (a == null) return;
                    a.NetworkUniqueName = id;
                    support[side] = a;
                    orbits[side] = new LogisticsOrbitState(center, radius, speed);
                    plugin.Logger.LogInfo($"Support tanker {id} on station.");
                }
                if (!AircraftResupplyZone.CanAttach(a, a.NetworkHQ)) return;
                var pilot = a.pilots.First(p => p != null && !p.dead && !p.ejected);
                if (pilot.currentState != orbits[side]) pilot.SwitchState(orbits[side]!);
                if (!plugin.zones.ContainsKey(a))
                    plugin.zones.Add(a, new AircraftResupplyZone(a, a.NetworkHQ, 2000, _ => true));
            }

            private readonly LifelineRound extraction = new();
            private Aircraft? intel;
            private LogisticsOrbitState? route;
            private float nextTelemetry, nextReminder;
            private int attempt;
            private string lastSample = "no sample";

            private bool BlueReady() =>
                (GameManager.GetLocalPlayer(out Player host) && ReadyPilot(host)) ||
                players.Any(handle => ReadyPilot(handle.GetInternalPlayer()));

            private bool ReadyPilot(Player player)
            {
                if (player == null || player.HQ != home[0].CurrentHQ ||
                    player.AircraftSpawnPending || player.PilotDismounted != null) return false;
                var a = player.Aircraft;
                return a != null && !a.disabled && a.Player == player && a.NetworkHQ == player.HQ &&
                    a.pilots != null && a.pilots.Any(p => p != null && p.player == player && !p.dead && !p.ejected);
            }

            private void Sample(float now, Aircraft a, bool force)
            {
                try
                {
                    var pos = a.GlobalPosition();
                    var pilot = a.pilots?.FirstOrDefault(p => p != null);
                    lastSample = $"t={now:F1} pos=({pos.x:F0},{pos.y:F0},{pos.z:F0}) AGL={a.radarAlt:F1}m " +
                        $"speed={a.speed:F1}m/s AI={pilot?.currentState?.GetType().Name ?? "none"} " +
                        $"disabled={a.disabled} ejected={a.HasEjected()}";
                    if (!force && now < nextTelemetry) return;
                    nextTelemetry = now + (extraction.Live ? 15 : 3);
                    plugin.Logger.LogInfo($"Ops_Intel #{attempt} {lastSample}");
                }
                catch (System.Exception e) { plugin.Logger.LogWarning($"Ops_Intel telemetry unavailable: {e.Message}"); }
            }

            private Aircraft? LaunchIntelligenceFlight()
            {
                // Keep both approaches a similar distance from the scramble field.
                float bearing = (Random.value < .5f ? Random.Range(-32f, -22f) : Random.Range(-12f, 6f))
                    * Mathf.Deg2Rad;
                float distance = Random.Range(42000f, 46000f);
                var start = new GlobalPosition(redSearchOrigin.x - Mathf.Cos(bearing) * distance, 3000,
                    redSearchOrigin.z + Mathf.Sin(bearing) * distance);
                extractionField = NearestField(0, start);
                var field = extractionField.center.GlobalPosition();
                extractionDestination = new GlobalPosition(field.x, 2500, field.z);
                var heading = new Vector3(field.x - start.x, 0, field.z - start.z).normalized;
                return Spawner.i.SpawnAircraft(null, def.unitPrefab, Empty(), 1f, default,
                    start, Quaternion.LookRotation(heading), heading * Cruise(def.aircraftParameters),
                    null, home[0].CurrentHQ, IntelName, 1f, .7f);
            }

            private static readonly string[] SearchDirections =
                { "north", "northeast", "east", "southeast", "south", "southwest", "west", "northwest" };

            private void UpdateRedSearch(float now, Aircraft transport)
            {
                if (!extraction.SearchPending) return;
                var red = home[1].CurrentHQ;
                bool tracked = red.IsTargetBeingTracked(transport) && InIntelTrackingRange(red, transport);
                if (!extraction.ShouldReportSearchArea(now, tracked)) return;

                var position = transport.GlobalPosition();
                float angle = Mathf.Atan2(position.x - redSearchOrigin.x, position.z - redSearchOrigin.z)
                    * Mathf.Rad2Deg;
                int sector = Mathf.RoundToInt(Mathf.Repeat(angle, 360f) / 45f) % 8;
                int low = Mathf.FloorToInt(Distance(position, redSearchOrigin) / 20000) * 20;
                float bearing = sector * 45 * Mathf.Deg2Rad;
                float mid = (low + 10) * 1000;
                reportedSearchCenter = redSearchOrigin +
                    new Vector3(Mathf.Sin(bearing) * mid, 0, Mathf.Cos(bearing) * mid);
                searchUntil = now + 45;
                plugin.Logger.LogInfo($"Primeva patrols search {low}–{low + 20} km {SearchDirections[sector]} of Feldspar.");
            }

            private void Lifeline(float now)
            {
                PlayerHandle.GetAll(players);
                foreach (var player in players)
                {
                    var hq = player.GetInternalPlayer()?.HQ;
                    if (hq == home[0].CurrentHQ && briefed.Add(player))
                        ServerChat.SendToPlayer(player, "Escort the Intelligence Tarantula to the nearest friendly airbase. Your first sortie starts airborne.", false);
                }
                if (ReferenceEquals(intel, null))
                {
                    if (now < retryAt) return;
                    if (!extraction.CanLaunch(now, BlueReady()))
                    {
                        if (!extraction.Started && now >= nextReminder)
                        {
                            nextReminder = now + 30;
                            Announce("Lifeline waiting for a Blue pilot to spawn.");
                        }
                        return;
                    }
                    retryAt = now + 3;
                    intel = LaunchIntelligenceFlight();
                    if (intel == null) { plugin.Logger.LogWarning("Waiting for intelligence flight spawn."); return; }
                    extraction.Launched(now);
                    searchUntil = 0;
                    attempt++;
                    lastSample = "no sample";
                    nextTelemetry = now;
                    Announce($"Lifeline difficulty: {lifelineDifficulty}. Intelligence transport inbound from west of Feldspar.");
                }

                bool stranded = intel != null && extraction.IsStranded(now, intel.radarAlt, intel.speed);
                bool lostCrew = intel != null && extraction.Live &&
                    intel.pilots?.Any(p => p != null && !p.dead && !p.ejected) != true;
                if (intel == null || intel.disabled || intel.HasEjected() || stranded || lostCrew)
                {
                    plugin.Logger.LogWarning($"Ops_Intel #{attempt} loss t={now:F1} live={extraction.Live} " +
                        $"removed={intel == null} stranded={stranded} crewLost={lostCrew}. Last sample: {lastSample}");
                    if (intel != null) Sample(now, intel, true);
                    if (extraction.Observe(now, Flight.Lost) == Result.WestWins)
                    {
                        Win(1, "Intelligence transport lost. Primeva wins.");
                        return;
                    }
                    var failed = intel;
                    intel = null;
                    route = null;
                    Announce($"Intelligence transport departure failed. Replacement in {LifelineRound.RetrySeconds} seconds.");
                    if (failed != null)
                    {
                        if (!failed.disabled) failed.DisableUnit();
                        Object.Destroy(failed.gameObject, 1);
                    }
                    return;
                }
                PatrolFlights(now, CountLifelinePlayers(home[0].CurrentHQ));
                bool arrived = Navigate(intel, extractionDestination, ref route, airborneStart: true);
                bool wasLive = extraction.Live;
                bool cruising = route != null && route.Failure == null && intel.radarAlt >= 75 &&
                    intel.pilots != null && intel.pilots.Any(p => p != null && !p.dead && !p.ejected && p.currentState == route);
                extraction.Observe(now, cruising ? Flight.Airborne : Flight.Departing);
                Sample(now, intel, wasLive != extraction.Live);
                if (!wasLive && extraction.Live) Announce("Interception is live. Keep Primeva's fighters away from the Intelligence Tarantula.");
                if (arrived && extraction.Live)
                {
                    Win(0, "Intelligence team reached a friendly airbase. Boscali wins.");
                    return;
                }
                UpdateRedSearch(now, intel);
            }

            private bool Navigate(Aircraft a, GlobalPosition destination, ref LogisticsOrbitState? state, bool airborneStart = false)
            {
                if (!a.LocalSim || a.radarAlt < 75 || !AircraftResupplyZone.CanAttach(a, a.NetworkHQ)) return false;
                var pilot = a.pilots.First(p => p != null && !p.dead && !p.ejected);
                if (state == null)
                {
                    if (!airborneStart && !LogisticsOrbitState.InCruise(pilot)) return false;
                    var point = new GlobalPosition(destination.x, 2500, destination.z);
                    state = new LogisticsOrbitState(point, 500, Cruise(def.aircraftParameters), followTerrain: airborneStart);
                    state.Redirect(point);
                }
                if (state.Failure != null)
                {
                    plugin.Logger.LogError($"Route failed for {a.NetworkUniqueName}: {state.Failure}");
                    state = new LogisticsOrbitState(new GlobalPosition(destination.x, 2500, destination.z),
                        500, Cruise(def.aircraftParameters), followTerrain: airborneStart);
                    state.Redirect(new GlobalPosition(destination.x, 2500, destination.z));
                }
                if (pilot.currentState != state) pilot.SwitchState(state);
                return OperationRules.Arrived(a.radarAlt, Distance(a.GlobalPosition(), destination));
            }

            internal void Tick(float now)
            {
                if (ended) return;
                if (!started)
                {
                    if (now < retryAt) return;
                    if (!Prepare()) { retryAt = now + 3; plugin.Logger.LogWarning("Waiting for operation bases and Tarantula."); return; }
                    started = true;
                    startTime = now;
                }
                ServiceFlight(0);
                if (mode == Mode.Lifeline) Lifeline(now);
                else
                {
                    ServiceFlight(1);
                    Logistics(now);
                }
            }
        }
    }
}
