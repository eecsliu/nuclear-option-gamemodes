using System.Linq;
using HarmonyLib;
using NuclearOption.SavedMission;
using NuclearOption.SavedMission.Outcomes;
using UnityEngine;

namespace AirborneLogistics
{
    public sealed partial class Duel
    {
        private static bool Active => CurrentMode != Mode.None;
        private static bool IsDuel => MissionManager.IsRunning &&
            MissionManager.CurrentMission?.missionSettings?.description?.StartsWith("Tanker Duel [Ground v2] |") == true;
        private static bool RunOriginal() => !Active;
        private readonly Aircraft?[] pair = new Aircraft?[2];
        private readonly FactionHQ?[] teams = new FactionHQ?[2];
        private Mission? mission;
        private float retry;
        private bool finished;
        private Round round = new Round();
        private float nextReport;
        private readonly float?[] strandedSince = new float?[2];
        private BepInEx.Configuration.ConfigEntry<bool> airStart = null!;
        private bool airborne;

        [HarmonyPatch(typeof(GameManager), "FinishGame")]
        [HarmonyPrefix]
        private static void LogFinish(GameResolution __0)
        {
            if (Active) Debug.Log($"[Tanker Duel] FinishGame {__0} via {System.Environment.StackTrace}");
        }

        private void Awake()
        {
            airStart = Config.Bind("Launch", "SpawnTankersInAir", false,
                "Standard Duel starts both AI tankers at 4500 m when enabled. 6v6 always uses air starts. Players still launch from the ground.");
            lifelineDifficulty = Config.Bind("Lifeline", "Difficulty", LifelineDifficulty.Normal,
                "Red pilot skill: Easy, Normal, or Hard. Restart the game after changing this setting.").Value;
            lifelineEscort = Config.Bind("Lifeline", "EscortComposition", LifelineEscort.Fighters,
                "Blue AI roster: Fighters, EW, or EWAndAWACS. Restart the game after changing this setting.").Value;
            patches.PatchAll(typeof(Duel));
            InstallProtection();
            if (BepInEx.Bootstrap.Chainloader.PluginInfos.TryGetValue("dev.airborne-logistics.probe",out var info))
            {
                var update = AccessTools.Method(info.Instance.GetType(),"Update");
                patches.Patch(update,prefix:new HarmonyMethod(typeof(Duel),nameof(RunOriginal)));
                Logger.LogInfo("Airborne Logistics detected. Its Update pauses during Duel and Operations.");
            }
        }

        private void ResetRound()
        {
            operation = null;
            if (patrolHost == this) patrolHost = null;
            legs.Clear();
            lifelineAirStarts.Clear();
            System.Array.Clear(duelRoutes, 0, 2);
            zones.Clear();
            due.Clear();
            mission = null;
            next = retry = 0;
            finished = false;
            round = new Round();
            nextReport = 0;
            System.Array.Clear(strandedSince, 0, strandedSince.Length);
            System.Array.Clear(pair,0,2);
            System.Array.Clear(teams,0,2);
        }

        private Flight Status(int side, float now)
        {
            if (teams[side] == null) return Flight.Waiting;
            var a = pair[side];
            if (a == null || a.disabled || a.HasEjected()) return Flight.Lost;
            if (round.Live && Round.Stranded(now, a.radarAlt, a.speed, ref strandedSince[side]))
            {
                Logger.LogInfo($"Tanker {a.NetworkUniqueName} is stranded at {a.radarAlt:F1} m AGL and {a.speed:F1} m/s.");
                return Flight.Lost;
            }
            return a.radarAlt >= 75f ? Flight.Airborne : Flight.Departing;
        }

        private void Report(int side, Flight status)
        {
            var a = pair[side];
            string label = side == 0 ? "East" : "West";
            if (a == null)
            {
                Logger.LogInfo($"{label} {status} (no aircraft)");
                return;
            }
            var pos = a.GlobalPosition();
            var pilot = a.pilots?.FirstOrDefault(p => p != null);
            Logger.LogInfo($"{label} {status} disabled={a.disabled} pos=({pos.x:F0},{pos.y:F0},{pos.z:F0}) " +
                $"autopilot={a.autopilot?.GetType().Name} local={a.LocalSim} zone={zones.ContainsKey(a)} AGL={a.radarAlt:F0}m speed={a.speed:F1}m/s AI={(pilot == null ? "none" : pilot.GetCurrentState().ToString())}");
        }

        private bool Ready(float now)
        {
            if (finished) return false;
            var east = Status(0, now);
            var west = Status(1, now);
            bool wasLive = round.Live;
            var result = round.Check(east, west);
            if (now >= nextReport || east == Flight.Lost || west == Flight.Lost)
            {
                nextReport = now + (round.Live ? 15 : 5);
                try { Report(0, east); Report(1, west); }
                catch (System.Exception ex) { Logger.LogWarning($"Telemetry unavailable: {ex.Message}"); }
            }
            if (result == Result.Live)
            {
                if (!wasLive) Logger.LogInfo("Both tankers above departure threshold. Victory checks enabled.");
                return true;
            }
            if (result == Result.Replace)
            {
                for (int i = 0; i < 2; i++)
                {
                    if ((i == 0 ? east : west) != Flight.Lost) continue;
                    var old = pair[i];
                    if (!ReferenceEquals(old, null)) zones.Remove(old!);
                    pair[i] = null;
                    duelRoutes[i] = null;
                    teams[i] = null;
                    Logger.LogWarning($"Departure loss on {(i == 0 ? "East" : "West")}. Retry in 10s.");
                }
                retry = now + 10;
                return false;
            }
            if (result != Result.Wait)
            {
                finished = true;
                Logger.LogInfo($"Duel outcome: {result}");
                if (result == Result.Draw) Logger.LogWarning("Both tankers lost. Restart round.");
                else teams[result == Result.EastWins ? 0 : 1]!.DeclareEndGame(EndType.Victory);
                return false;
            }
            if (teams[0] != null && teams[1] != null) return true;
            if(now<retry) return false;
            retry=now+3;
            try
            {
                var def=Encyclopedia.i?.aircraft?.FirstOrDefault(d=>d!=null &&
                    (d.unitName?.Contains("Tarantula")==true || d.aircraftParameters?.aircraftName?.Contains("Tarantula")==true));
                if(def==null) { Logger.LogWarning("Waiting for Tarantula definition."); return false; }
                var fields=MissionManager.GetAllAirbase().Values.Where(b=>b!=null && b.IsServer &&
                    !b.disabled && !b.AttachedAirbase && b.CurrentHQ!=null && b.center!=null &&
                    (airborne || b.IsSuitable(new RunwayQuery{RunwayType=RunwayQueryType.Takeoff,MinSize=def.aircraftParameters.takeoffDistance})))
                    .OrderByDescending(b=>b.center.GlobalPosition().x).ToArray();
                if(fields.Length!=2 || fields[0].CurrentHQ==fields[1].CurrentHQ)
                { Logger.LogWarning("Waiting for two suitable opposing bases."); return false; }
                var deferred=AccessTools.Field(typeof(Hangar),"waitForOpenBeforeSpawn");
                var spawned=AccessTools.Field(typeof(Hangar),"spawnedObject");
                var slots=airborne ? System.Array.Empty<Hangar>() : fields.Select(b=>b.hangars.FirstOrDefault(h=>h!=null &&
                    deferred.GetValue(h) is false && h.CanSpawnAircraft(def))).ToArray();
                if(!airborne && Enumerable.Range(0,2).Any(i=>teams[i]==null && slots[i]==null))
                { Logger.LogWarning("Waiting for free tanker hangars."); return false; }
                for(int i=0;i<2;i++)
                {
                    if(teams[i]!=null) continue;
                    var hq=fields[i].CurrentHQ;
                    var loadout=new Loadout();
                    foreach(var slot in def.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets)
                        loadout.weapons.Add(null);
                    if (airborne)
                    {
                        var spawner = Spawner.i;
                        if (spawner == null || !spawner.IsServer) return false;
                        var site = fields[i].center.GlobalPosition();
                        var pos = new GlobalPosition(site.x, 4500f, site.z);
                        var rot = patrolHost == this
                            ? Quaternion.LookRotation(new Vector3(-site.x, 0, -site.z))
                            : Quaternion.Euler(0f, i == 0 ? 270f : 90f, 0f);
                        var p = def.aircraftParameters;
                        float speed = Mathf.Min(p.maxSpeed, Mathf.Max(p.takeoffSpeed * 1.3f, p.cornerSpeed));
                        string id = i == 0 ? "Duel_East_01" : "Duel_West_01";
                        var tanker = spawner.SpawnAircraft(null, def.unitPrefab, loadout, 1f, default,
                            pos, rot, rot * Vector3.forward * speed, null, hq, id, 0.5f, 0.5f);
                        if (tanker == null) { Logger.LogWarning($"Waiting for air spawn {id}"); continue; }
                        tanker.NetworkUniqueName = id;
                        pair[i] = tanker;
                        teams[i] = hq;
                        Logger.LogInfo($"Air start {id} at ({site.x:F0},4500,{site.z:F0})");
                        continue;
                    }
                    bool credit=hq.GetUnitSupply(def)==0;
                    if(credit) hq.ModifyUnitSupply(def,1);
                    try
                    {
                        if(!slots[i].TrySpawnAircraft(null,def,default,loadout,1f).Allowed)
                        { Logger.LogWarning("Hangar declined launch, retrying."); continue; }
                        teams[i]=hq;
                        var a=((GameObject)spawned.GetValue(slots[i])).GetComponent<Aircraft>();
                        pair[i]=a;
                        a.NetworkUniqueName=i==0?"Duel_East_01":"Duel_West_01";
                        Logger.LogInfo($"Taxi requested for {a.NetworkUniqueName}");
                    }
                    finally { if(credit && hq.GetUnitSupply(def)>0) hq.ModifyUnitSupply(def,-1); }
                }
            }
            catch(System.Exception e) { finished=true; Logger.LogError($"Launch failed. Restart round. {e}"); }
            return false;
        }
    }
}
