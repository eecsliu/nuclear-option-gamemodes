using UnityEngine;

namespace AirborneLogistics
{
    public sealed partial class Duel
    {
        private sealed partial class Operation
        {
            // Ignus sites remain closed to player spawns.
            private static readonly (string Name, GlobalPosition Point)[,] Sites =
            {
                { ("Bridgehead", new GlobalPosition(18393, 9, 778)), ("Riven Beach", new GlobalPosition(17063, 6, 8739)) },
                { ("Camp Westpoint", new GlobalPosition(-13590, 7, -912)), ("Southgate", new GlobalPosition(-13217, 10, -4234)) }
            };

            private readonly Race race = new();
            private readonly Aircraft?[] transports = new Aircraft?[2];
            private readonly LogisticsOrbitState?[] routes = new LogisticsOrbitState?[2];
            private readonly float[] retryLaunch = new float[2];
            private float nextScore, startTime;
            private bool Evacuation => mode == Mode.Rearguard;

            // There is exactly one operational field per faction in these missions.
            private Airbase NearestField(int side, GlobalPosition site)
            {
                var nearest = home[side];
                foreach (var b in MissionManager.GetAllAirbase().Values)
                    if (b != null && b.IsServer && !b.disabled && !b.AttachedAirbase &&
                        b.CurrentHQ == home[side].CurrentHQ && b.center != null &&
                        Distance(b.center.GlobalPosition(), site) < Distance(nearest.center.GlobalPosition(), site))
                        nearest = b;
                return nearest;
            }

            private void Logistics(float now)
            {
                int goal = race.Goal;
                if (!Evacuation || now - startTime < Race.Duration)
                    for (int i = 0; i < 2; i++) Fly(i, now);
                int winner = Evacuation ? race.EvacuationWinner(now - startTime) : race.Winner();
                if (winner == Race.Draw)
                {
                    ended = true;
                    Announce($"Draw. {Score()} Host can restart the mission.");
                    return;
                }
                if (winner >= 0)
                {
                    Win(winner, $"{home[winner].CurrentHQ.faction.factionName} wins! {Score()}");
                    return;
                }
                if (race.Goal != goal) Announce("Simultaneous delivery! One more shipment required.");
                if (now >= nextScore)
                {
                    Announce(Score());
                    nextScore = now + 120;
                }
            }

            private string Score() => Evacuation ?
                $"Evacuated | Boscali {race.Teams[0].Score} - Primeva {race.Teams[1].Score} | {Mathf.Max(0, Mathf.CeilToInt((Race.Duration - Time.time + startTime) / 60))} min left" :
                $"Shipments to FOBs | Boscali {race.Teams[0].Score} - Primeva {race.Teams[1].Score} | Goal {race.Goal}";

            private void Fly(int side, float now)
            {
                var team = race.Teams[side];
                var site = Sites[side, Evacuation ? 0 : team.Score % 2];
                var faction = home[side].CurrentHQ.faction.factionName;
                if (!team.Flying)
                {
                    if (!team.Available(now) || now < retryLaunch[side]) return;
                    retryLaunch[side] = now + 3;
                    var plane = Launch(NearestField(side, site.Point), $"Ops_Flight_{side}_{++serial}");
                    if (plane == null) { plugin.Logger.LogWarning($"Waiting for {faction} hangar."); return; }
                    transports[side] = plane;
                    team.Depart();
                    Announce($"{faction} departing for {site.Name}.");
                    return;
                }
                var a = transports[side];
                bool lost = a == null || a.disabled || a.HasEjected();
                if (!lost)
                {
                    var destination = team.Aboard == 0 ? site.Point :
                        NearestField(side, site.Point).center.GlobalPosition();
                    if (!Navigate(a!, destination, ref routes[side])) return;
                    if (Evacuation && team.Aboard == 0)
                    {
                        team.Pickup();
                        var field = NearestField(side, site.Point).center.GlobalPosition();
                        routes[side]!.Redirect(new GlobalPosition(field.x, 2500, field.z));
                        Announce($"{faction} picked up {team.Aboard} at {site.Name}. Returning to base.");
                        return;
                    }
                }
                team.Complete(now, !lost, Evacuation);
                routes[side] = null;
                transports[side] = null;
                nextScore = now;
                Announce(lost ? $"{faction} transport lost." : Evacuation ?
                    $"{faction} evacuation flight reached home." : $"{faction} delivered to {site.Name}.");
                if (!lost)
                {
                    a!.DisableUnit();
                    Object.Destroy(a.gameObject, 1);
                }
            }
        }
    }
}
