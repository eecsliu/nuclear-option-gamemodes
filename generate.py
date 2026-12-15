import json, sys
from pathlib import Path
if len(sys.argv) != 2:
    sys.exit("Usage: python3 generate.py /path/to/CurrentMission.json")
source = Path(sys.argv[1])
d=json.loads(source.read_text())
assert d['JsonVersion']==6 and d['MapKey']['Path']=='Terrain_naval'
s=d['missionSettings']
s.update(description='Tanker Duel [Ground v2] | Launch from your base and defend your tanker at 4500 m. Destroy the opposing tanker with guns. Hold within 2 km of your tanker for 10 seconds for free resupply. Requires Tanker Duel host plugin.',allowRespawn=True,playerStartingRank=5)
s['Tags']=[t for t in s['Tags'] if t['Tag'] in ('Multiplayer','Day','Ignus Archipelago')]
for k in ['aircraft','vehicles','ships','containers','missiles','pilots']: d[k]=[]
d['buildings']=[b for b in d['buildings'] if b['type'] in ('hangar_med','shelter1','revetment1','storageTank','ammoDump','ammunitionBunker')]
for b in d['airbases']:
    b.update(Capturable=False,Disabled=b['UniqueName'] not in ['SE Airbase','SW Airbase'])
start=d['objectives'][0]
assert start['UniqueName']=='Mission Start'
start['Outcomes']=[]
d['objectives']=[start]
d["outcomes"]=[]
for team in ("Boscali","Primeva"):
    f=next(f for f in d['factions'] if f['factionName']==team)
    f.update(preventJoin=False,startingBalance=100000,playerJoinAllowance=10000,startingWarheads=0,reserveWarheads=0,AIAircraftLimit=0,addAIPerEnemyPlayer=0,reduceAIPerFriendlyPlayer=0,
             supplies=[dict(UnitType=k,Count=100) for k in ['COIN','CAS1','VTOLTrainer1','SmallFighter1']])
out=Path('TankerDuel')
out.mkdir(exist_ok=True)
(out/'TankerDuel.json').write_text(json.dumps(d,indent=2))
(out/'meta.json').write_text('{"FileName":"TankerDuel"}')
