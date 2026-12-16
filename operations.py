"""Generate the Operations missions from the checked-in Ignus Duel template."""
import json
from pathlib import Path
from math import hypot

LIFELINE_RADAR_SITES = {
    'PALA_fuel4': 'Lifeline_BrokenAtollRadar',
    'ammoDump_1': 'Lifeline_SouthgateRadar',
}

def write(mode, briefing):
    d = json.loads(Path('TankerDuel/TankerDuel.json').read_text())
    name = 'Operation ' + mode
    settings = d['missionSettings']
    spawn = 'Humans join Blue only. Your first sortie starts airborne.' if mode == 'Lifeline' else 'Airfield spawns only.'
    version = '0.4.1' if mode == 'Lifeline' else '0.3.0'
    settings['description'] = (f'{name} [v1] | {briefing} {spawn} '
        f'For resupply stay within 2 km of your support tanker at 4500 m for 10 seconds. Requires Tanker Duel {version}.')
    settings['cameraStartPosition']['IsOverride'] = False
    if mode == 'Lifeline':
        for tag in settings['Tags']:
            if tag['Tag'] == 'Multiplayer':
                tag['Tag'] = 'Co-op'
        next(f for f in d['factions'] if f['factionName'] == 'Primeva')['preventJoin'] = True
        city = next(b for b in d['airbases'] if b['UniqueName'] == 'City Airport')
        city.update(Disabled=False, faction='Primeva')
        next(b for b in d['airbases'] if b['UniqueName'] == 'NE Airbase')['Disabled'] = False
        for building in d['buildings']:
            p = building['globalPosition']
            if hypot(*(city['Center'][k]-p[k] for k in 'xz')) < 2500:
                building['faction'] = 'Primeva'
            radar_name = LIFELINE_RADAR_SITES.get(building['UniqueName'])
            if radar_name:
                # Reuse existing grounded building sites. The radars operate independently of airbases.
                building.update(type='radarStation1', faction='Primeva', UniqueName=radar_name,
                                Airbase='', capturable=False)
    out = Path(name)
    out.mkdir(exist_ok=True)
    (out / (name+'.json')).write_text(json.dumps(d, indent=2))
    (out / 'meta.json').write_text(json.dumps({'FileName': name}))

write('Lifeline', 'Co-op escort. Screen the Intelligence Tarantula from west of Feldspar to its nearest friendly airbase. The host selects Red pilot skill and the Blue AI escort composition. AI wingmen start airborne, then take off from Blue airfields on later sorties. Primeva scales its fighter patrols to the Blue roster. Red fighters start airborne over Broken Atoll and attack the transport with guns. Red ground radar covers approaches near Broken Atoll and Southgate.')
write('Airlift', 'Ground routes are cut. Escort your AI Tarantulas to isolated FOBs. Boscali supplies Bridgehead and Riven Beach. Primeva supplies Camp Westpoint and Southgate. First to 3 airdrops wins. New flights after 60 seconds.')
write('Rearguard', 'Escort AI Tarantulas from Ashwood to Bridgehead or Broken Atoll to Camp Westpoint and back. Each side has 60 people awaiting rescue. Flights carry 20. Replacements after 60 seconds. Most saved in 45 minutes wins. Earlier final delivery breaks ties.')
