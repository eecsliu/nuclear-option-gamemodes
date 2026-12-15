using NuclearOption.Networking;
using System.Linq;
using System.Collections.Generic;
using BepInEx;
using HarmonyLib;
using UnityEngine;

namespace AirborneLogistics
{
    [BepInPlugin("dev.tankerduel.host","Tanker Duel","0.3.8")]
    [BepInDependency("dev.airborne-logistics.probe",BepInDependency.DependencyFlags.SoftDependency)]
    public sealed partial class Duel : BaseUnityPlugin
    {
        private readonly Dictionary<Aircraft, AircraftResupplyZone> zones = new();
        private readonly Dictionary<Aircraft,float> due = new();
        private float next;
        private readonly Harmony patches = new("dev.tankerduel.host");

        private void OnDestroy()
        {
            ResetRound();
            patches.UnpatchSelf();
        }

        private static bool Objective(Unit u) => Active && u != null &&
            (u.NetworkUniqueName == "Duel_East_01" || u.NetworkUniqueName == "Duel_West_01");

        [HarmonyPatch(typeof(Missile), "SetTarget", new[]{typeof(Unit)})]
        [HarmonyPrefix]
        private static bool AllowTarget(Unit __0) => !Objective(__0) && !Protected(__0);

        private void Update()
        {
            if (!Active || !GameManager.GetLocalPlayer(out Player host) ||
                host == null || !host.IsServer)
            {
                if (mission != null) ResetRound();
                return;
            }
            if (mission != MissionManager.CurrentMission)
            {
                ResetRound();
                mission = MissionManager.CurrentMission;
                Config.Reload();
                bool sixVsSix = CentralPatrol.SixVsSix(mission?.missionSettings?.description);
                if (sixVsSix || CurrentMode == Mode.Lifeline) patrolHost = this;
                airborne = sixVsSix || airStart.Value;
                Logger.LogInfo($"Starting {CurrentMode}");
            }
            float now = Time.time;
            if (now < next) return;
            next = now + .5f;
            if (CurrentMode != Mode.Duel)
            {
                operation ??= new Operation(this, CurrentMode);
                operation.Tick(now);
            }
            else
            {
                if (!Ready(now)) return;
                TrackDuelTankers();
            }
            Service(host, now);
        }

        private readonly LogisticsOrbitState?[] duelRoutes = new LogisticsOrbitState?[2];

        private void TrackDuelTankers()
        {
            for (int side = 0; side < pair.Length; side++)
            {
                // The host already owns the exact spawned references. Resupply eligibility
                // and the replicated aircraft name must never gate flight control.
                var a = pair[side];
                if (a == null || a.disabled || !a.IsServer || !a.LocalSim || a.Player != null ||
                    a.autopilot == null || a.radarAlt < 75) continue;
                var pilot = a.pilots?.FirstOrDefault(p => p != null && !p.dead && !p.ejected && !p.playerControlled);
                if (pilot == null) continue;
                var state = duelRoutes[side];
                if (state == null)
                {
                    if (!airborne && !LogisticsOrbitState.InCruise(pilot)) continue;
                    var p = a.GetAircraftParameters();
                    if (p == null) continue;
                    float speed = Mathf.Min(p.maxSpeed, Mathf.Max(p.takeoffSpeed * 1.35f, p.landingSpeed * 1.45f));
                    if (a.autopilot is AutopilotTiltwing) speed = Mathf.Max(speed, p.cornerSpeed);
                    float radius = Mathf.Max(2200, speed * speed / 3.18f);
                    var center = new GlobalPosition(CentralPatrol.OrbitX(side, radius), 4500, patrolHost == this ? 0 : -28580);
                    state = new LogisticsOrbitState(center, radius, speed);
                    state.Redirect(center);
                    duelRoutes[side] = state;
                    Logger.LogInfo($"Tracking {a.NetworkUniqueName} at {speed} m/s to ({center.x},4500,{center.z})");
                }
                if (state.Failure != null)
                {
                    Logger.LogError($"Tanker route failed: {state.Failure}");
                    duelRoutes[side] = null;
                    continue;
                }
                if (pilot.currentState != state) pilot.SwitchState(state);
                if (!zones.ContainsKey(a) && AircraftResupplyZone.CanAttach(a, teams[side]!))
                    zones.Add(a, new AircraftResupplyZone(a, teams[side]!, 2000, _ => true));
            }
        }

        private void Service(Player host, float now)
        {
            var inside = new HashSet<Aircraft>();
            foreach(var player in UnitRegistry.playerLookup.Values.Append(host).Distinct())
            {
                if(player==null || !player.IsServer || player.AircraftSpawnPending || player.PilotDismounted!=null) continue;
                var a=player.Aircraft;
                if(a==null || a.disabled || !a.networked || !a.IsServer || a.Player!=player ||
                    a.radarAlt<=10 || player.HQ==null || a.NetworkHQ!=player.HQ ||
                    a.pilots==null || !a.pilots.Any(p=>p!=null && p.player==player && !p.dead && !p.ejected)) continue;
                if(!zones.Values.Any(z=>z.IsValid && z.Aircraft.NetworkHQ==player.HQ && z.Zone.Contains(a.GlobalPosition()))) continue;
                inside.Add(a);
                if(!due.TryGetValue(a,out float time)) due[a]=now+10;
                else if(now>=time)
                {
                    due[a]=now+2;
                    if(a.GetFuelLevel()+.01f<=a.fuelLevel) a.Refuel(null);
                    NativeRearm.TrySend(a,-2,null,out _,automatic:true,fullPayload:true);
                }
            }
            foreach(var a in due.Keys.Where(a=>!inside.Contains(a)).ToArray()) due.Remove(a);
        }
    }
}
