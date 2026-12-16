import json,math
from pathlib import Path
d=json.loads(Path('TankerDuel/TankerDuel.json').read_text())
assert not d['aircraft'] and not d['outcomes'] and not d['objectives'][0]['Outcomes']
assert d['missionSettings']['allowRespawn']
marker=d['missionSettings']['description'].split('|')[0]+'|'
assert marker=='Tanker Duel [Ground v2] |' and marker in Path('Launch.cs').read_text()
bases=[b for b in d['airbases'] if not b['Disabled']]
assert sorted(b['faction'] for b in bases)==['Boscali','Primeva']
assert {b['UniqueName'] for b in bases}=={'SE Airbase','SW Airbase'}
def horizontal(p): return p['x'],p['z']
for b in bases:
    assert not b['Capturable']
    assert any(u['type']=='hangar_med' and u['faction']==b['faction'] and
        math.dist(horizontal(u['globalPosition']),horizontal(b['Center']))<2500 for u in d['buildings'])
distance=math.dist(*(horizontal(b['Center']) for b in bases))
assert 149200<distance<149300
print(f'Mission checks passed. Base separation {distance:.1f} m')

for mode in ('Lifeline', 'Airlift', 'Rearguard'):
    name = 'Operation ' + mode
    folder = Path(name)
    assert json.loads((folder/'meta.json').read_text()) == {'FileName': name}
    mission = json.loads((folder/(name+'.json')).read_text())
    marker = name+' [v1] |'
    settings = mission['missionSettings']
    assert marker in Path('Operations.cs').read_text() and settings['description'].startswith(marker)
    assert settings['allowRespawn'] and not mission['aircraft']
    assert not mission['outcomes'] and not mission['objectives'][0]['Outcomes']
    assert not any(f['AIAircraftLimit'] for f in mission['factions'])
    locked_factions = {f['factionName'] for f in mission['factions'] if f['preventJoin']}
    assert locked_factions == ({'Primeva'} if mode == 'Lifeline' else set())
    fields = {b['UniqueName']: b for b in mission['airbases'] if not b['Disabled']}
    expected = {'SE Airbase':'Boscali','SW Airbase':'Primeva'}
    radars = [b for b in mission['buildings'] if b['type'] == 'radarStation1']
    if mode == 'Lifeline':
        assert {b['UniqueName'] for b in radars} == {'Lifeline_BrokenAtollRadar', 'Lifeline_SouthgateRadar'}
        assert all(b['faction'] == 'Primeva' and not b['Airbase'] and not b['capturable'] for b in radars)
        expected.update({'City Airport': 'Primeva', 'NE Airbase': 'Boscali'})
        assert 'Co-op' in {tag['Tag'] for tag in settings['Tags']}
        assert 'attack the transport with guns' in settings['description']
        assert 'Humans join Blue only' in settings['description']
        assert 'first sortie starts airborne' in settings['description']
        assert math.dist(horizontal(fields['City Airport']['Center']), horizontal(fields['SE Airbase']['Center'])) > 75000
    else:
        assert not radars
        for key in ['Camp_Westpoint', 'Shorepoint_East', 'riven_beach', 'Southgate_CBD']:
            site = next(b for b in mission['airbases'] if b['UniqueName'] == key)
            x,z = horizontal(site['Center'])
            assert f'GlobalPosition({round(x)},' in Path('Logistics.cs').read_text()
            assert f', {round(z)})' in Path('Logistics.cs').read_text()
    assert {k:b['faction'] for k,b in fields.items()} == expected
    for b in fields.values():
        assert not b['Capturable']
        assert any(u['type']=='hangar_med' and u['faction']==b['faction'] and
            math.dist(horizontal(u['globalPosition']),horizontal(b['Center']))<2500 for u in mission['buildings'])
    print(name, 'mission checks passed')

six = json.loads(Path('Tanker Duel 6v6/Tanker Duel 6v6.json').read_text())
description = six['missionSettings']['description']
assert description.startswith('Tanker Duel [Ground v2] | 6v6') and 'start airborne' in description
assert six['missionSettings']['allowRespawn'] and not six['aircraft']
assert all(f['AIAircraftLimit'] == 7 and f['reduceAIPerFriendlyPlayer'] == 1 for f in six['factions'])
assert six['airbases'] == d['airbases']
print("6v6 mission checks passed")
