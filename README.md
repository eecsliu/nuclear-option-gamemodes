# Nuclear Option Gamemodes

A BepInEx plugin and five custom missions for Nuclear Option.

## Install on Windows

1. Install BepInEx in your Nuclear Option game folder and close the game.
2. [Download and extract TankerDuel.zip](./TankerDuel.zip?raw=true). Copy `TankerDuel.dll` into `Nuclear Option\BepInEx\plugins`. Replace any older copy of the plugin.
3. Copy the mission folders you want into `%USERPROFILE%\AppData\LocalLow\Shockfront\NuclearOption\Missions`. Each mission needs its own folder with its mission JSON and `meta.json`. Keep the folder names as provided.
4. Launch Nuclear Option and select a mission from your saved missions. The host runs the mission rules. For multiplayer, use the same plugin version on the host and clients.

## Missions

| Mission | Objective |
| --- | --- |
| **Operation Lifeline** | Blue-only co-op escort. Screen the Intelligence Tarantula while Red fighters start airborne from Broken Atoll. AI wingmen fill open Blue combat slots. They start airborne and rendezvous with the Tarantula. Replacements launch from Blue airfields. Red uses guns against the transport and has ground radar at Broken Atoll and Southgate. |
| **Operation Airlift** | Escort your transports and intercept the other side. First to three successful airdrops wins. |
| **Operation Rearguard** | Evacuate personnel from forward bases and get them home. The team that rescues the most people wins. |
| **TankerDuel** | Defend your team's Tarantula and shoot down the opposing tanker with guns. |
| **Tanker Duel 6v6** | Airborne tanker objectives with AI fighter backfill. |

For aerial resupply in the Operations missions, stay within 2 km of your friendly service tanker for 10 seconds. The optional `dev.tankerduel.host.cfg` goes in `BepInEx\config`. It enables tanker air starts in the standard Duel mission.

## Lifeline difficulty and escorts

On the host, edit `BepInEx/config/dev.tankerduel.host.cfg` under `[Lifeline]`, then restart the game.

- `Difficulty` sets Red pilot skill. Easy uses the stock value, Normal uses 1.25×, and Hard uses 1.6×. Normal is the default.
- `EscortComposition` selects the Blue AI roster. `Fighters` is the default. `EW` adds one jammer-equipped Medusa. `EWAndAWACS` adds that jammer and a radome-equipped Medusa. Support aircraft fill available AI slots first, and Vortex fighters fill the rest.

Blue has six combat slots on every difficulty. Red fields one fighter per Blue AI escort and two per human, capped at twelve. Solo gives you five AI escorts against seven Red fighters.

## Build from source

With the .NET 8 SDK installed, run `dotnet build -c Release -p:NuclearOptionDir="/path/to/Nuclear Option"`. The build uses the game assemblies and BepInEx installed in that game folder. You can override `BepInExDir` to point to another BepInEx installation. The plugin builds to `bin/Release/netstandard2.1/TankerDuel.dll`.

Run `python3 test_mission.py` and `bash test_rules.sh` for the offline checks. Run `python3 operations.py` to regenerate the three Operations missions from the checked-in template.
