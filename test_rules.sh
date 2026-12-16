#!/usr/bin/env bash
set -eu
temp=$(mktemp -d)
cp CentralPatrol.cs LifelineRound.cs Mode.cs Race.cs Round.cs "$temp/"
cd "$temp"
cat > tests.csproj <<'PROJECT'
<Project Sdk="Microsoft.NET.Sdk">
<PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><Nullable>enable</Nullable></PropertyGroup>
</Project>
PROJECT
cat > Program.cs <<'CS'
using AirborneLogistics;
using System;
void Check(bool condition, string reason)
{
    if (!condition) throw new Exception(reason);
}
Check(!OperationRules.Arrived(74, 0) && !OperationRules.Arrived(2500,2001) && OperationRules.Arrived(2500,2000), "arrival");
Check(OperationRules.AllowDamage(false, true, 1, 0), "intel gun");
Check(!OperationRules.AllowDamage(false, true, 1, 1), "intel missile");
Check(!OperationRules.AllowDamage(false, true, 0, 0), "intel blast");
Check(!OperationRules.AllowDamage(true, false, 1, 0), "support immunity");
Check(OperationRules.AllowDamage(false, false, 1, 1), "regular combat");
var life = new LifelineRound();
Check(!life.CanLaunch(88, false), "wait for a Blue pilot");
Check(life.CanLaunch(89, true), "Blue pilot starts co-op");
for (int pilots = 0; pilots <= LifelineRound.MaxBlueCombatAircraft; pilots++)
{
    Check(LifelineRound.BlueBackfill(pilots) + pilots == 6, "six Blue combat slots");
    Check(LifelineRound.RedFighters(pilots) == 6 + pilots, "Red matches AI wingmen and doubles humans");
}
Check(LifelineRound.BlueBackfill(7) == 0 && LifelineRound.RedFighters(7) == 12, "roster limits");
Check(LifelineRound.RedSkill(LifelineDifficulty.Easy) < LifelineRound.RedSkill(LifelineDifficulty.Normal) &&
      LifelineRound.RedSkill(LifelineDifficulty.Normal) < LifelineRound.RedSkill(LifelineDifficulty.Hard), "skill scales by difficulty");
Check(LifelineRound.BlueRole(LifelineEscort.Fighters, 0) == EscortRole.Fighter &&
      LifelineRound.BlueRole(LifelineEscort.EW, 0) == EscortRole.EW &&
      LifelineRound.BlueRole(LifelineEscort.EW, 1) == EscortRole.Fighter &&
      LifelineRound.BlueRole(LifelineEscort.EWAndAWACS, 0) == EscortRole.EW &&
      LifelineRound.BlueRole(LifelineEscort.EWAndAWACS, 1) == EscortRole.AWACS &&
      LifelineRound.BlueRole(LifelineEscort.EWAndAWACS, 2) == EscortRole.Fighter, "escort slots");
life.Launched(89);
Check(life.Observe(100, Flight.Departing) == Result.Wait, "taxi");
Check(life.Observe(186, Flight.Lost) == Result.Replace, "departure loss");
Check(!life.CanLaunch(195, true) && life.CanLaunch(196, false), "retry during player respawn");
life.Launched(196);
life.Observe(210, Flight.Airborne);
life.Observe(214, Flight.Departing);
Check(life.Observe(216, Flight.Airborne) == Result.Wait, "interrupted climb");
Check(life.Observe(217, Flight.Lost) == Result.Replace, "early climb loss");
life.Launched(218);
Check(life.Observe(230, Flight.Airborne) == Result.Wait, "fresh climb");
Check(life.Observe(235, Flight.Airborne) == Result.Live, "confirmed departure");
Check(life.Observe(236, Flight.Departing) == Result.Live, "low flight stays live");
Check(life.Observe(237, Flight.Lost) == Result.WestWins, "intercept");
var ditching = new LifelineRound();
ditching.Launched(100);
ditching.Observe(100, Flight.Airborne);
ditching.Observe(105, Flight.Airborne);
Check(!ditching.IsStranded(110, 0, 0.3f), "ditch starts stranded timer");
Check(!ditching.IsStranded(124, 0, 1.9f), "short contact does not end Lifeline");
Check(ditching.IsStranded(125, 0, 1.9f) &&
      ditching.Observe(125, Flight.Lost) == Result.WestWins, "stranded transport ends live round");
var search = new LifelineRound();
search.Launched(10);
search.Observe(11, Flight.Airborne);
search.Observe(16, Flight.Airborne);
Check(!search.ShouldReportSearchArea(69, false), "search report waits 60 seconds from launch");
Check(search.ShouldReportSearchArea(70, false), "undetected transport triggers search report");
Check(!search.ShouldReportSearchArea(71, false), "one search report per flight");

var tracked = new LifelineRound();
tracked.Launched(1);
Check(!tracked.ShouldReportSearchArea(2, true), "track before interception suppresses report");
tracked.Observe(3, Flight.Lost);
tracked.Launched(13);
tracked.Observe(14, Flight.Airborne);
tracked.Observe(19, Flight.Airborne);
Check(!tracked.ShouldReportSearchArea(40, true), "tracked replacement suppresses report");
Check(!tracked.ShouldReportSearchArea(80, false), "losing a track does not restore report eligibility");
Check(CentralPatrol.SixVsSix("Tanker Duel [Ground v2] | 6v6 with AI backfill."), "recognize 6v6");
Check(!CentralPatrol.SixVsSix("Tanker Duel [Ground v2] | Launch") && !CentralPatrol.SixVsSix(null), "scope patrol");
foreach (int side in new[] {0, 1})
{
    int sign = side == 0 ? 1 : -1;
    int leg = CentralPatrol.Leg(sign*74000, 0);
    Check(leg == -sign, "inbound heading");
    Check(CentralPatrol.Leg(-sign*5000, leg) == leg, "cross through center");
    Check(CentralPatrol.Leg(-sign*9500, leg) == sign, "patrol reversal");
    Check(sign*CentralPatrol.OrbitX(side, 3300) - 3300 == 2500, "orbit separation");
}
float? stranded = null;
Check(!Round.Stranded(10, 0, .2f, ref stranded), "brief water contact");
Check(!Round.Stranded(24, 0, .2f, ref stranded), "stranded delay");
Check(Round.Stranded(25, 0, .2f, ref stranded), "stranded tanker loss");
Check(!Round.Stranded(26, 0, 80, ref stranded) && stranded == null, "recovered airspeed");
var duel = new Round();
Check(duel.Check(Flight.Departing, Flight.Lost) == Result.Replace, "duel retry");
Check(duel.Check(Flight.Airborne, Flight.Airborne) == Result.Live, "duel activation");
Check(duel.Check(Flight.Lost, Flight.Airborne) == Result.WestWins, "duel winner");
var race = new Race();
var east = race.Teams[0];
east.Depart();
east.Complete(10, false, false);
Check(!east.Available(69) && east.Available(70) && east.Score == 0, "loss cooldown");
for (int i = 1; i <= 3; i++) {
    foreach (var t in race.Teams) {
        t.Depart();
        t.Complete(i*100, true, false);
        t.Complete(i*100, true, false);
        Check(t.Score == i && !t.Available(i*100+59), "one delivery per flight");
    }
    Check(race.Winner() == -1, "no side bias");
}
Check(race.Goal == 4, "overtime");
east.Depart();
east.Complete(400, true, false);
Check(race.Winner() == 0, "airlift winner");
var evac = new Race();
var blue = evac.Teams[0];
blue.Depart();
blue.Complete(1, false, true);
Check(blue.Waiting == 60 && blue.Score == 0, "empty flight loss");
Check(evac.EvacuationWinner(Race.Duration) == Race.Draw, "exact draw");
for(int i = 1; i <= 3; i++) {
    foreach(var t in evac.Teams) {
        t.Depart();
        t.Pickup();
        t.Pickup();
        Check(t.Waiting == 60-i*20 && t.Aboard == 20, "pickup");
        Check(evac.EvacuationWinner(i*100) == -1, "loaded flight pending");
        t.Complete(i*100, t != blue || i != 1, true);
    }
    Check(evac.EvacuationWinner(Race.Duration) == 1, "time limit");
}
Check(!blue.Available(500) && blue.Score == 40 && evac.EvacuationWinner(300) == 1, "casualties");
var tie = new Race();
foreach(var t in tie.Teams) {
    t.Depart(); t.Pickup(); t.Complete(t == tie.Teams[0] ? 100 : 110, true, true);
}
Check(tie.EvacuationWinner(Race.Duration) == 0, "earlier return");
Console.WriteLine("Duel, Lifeline, Airlift and Rearguard rules passed.");
CS
dotnet run
