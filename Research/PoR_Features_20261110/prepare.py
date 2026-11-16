"""Freeze the point-selection search before native Unity simulation. No source CSV writes."""
from pathlib import Path
import json, hashlib, datetime, subprocess
ROOT=Path(__file__).parent
if (ROOT/'protocol.json').exists():
    raise FileExistsError('This study is already frozen. Use a new research directory for another run.')
DATA=Path('C:/Users/mompu/AppData/LocalLow/DefaultCompany/VR_Throw')
SESSIONS=['2026-11-04_23-56-45','2026-11-07_22-58-21','2026-11-07_23-26-10']
rules=['peak:'+str(x) for x in [-100,-80,-60,-40,-20,0,20]]+['rise:'+str(x) for x in [.5,.7,.85,.95]]+['stable:.7','stable:.85','vertical']
protocol=dict(created_utc=datetime.datetime.now(datetime.timezone.utc).isoformat(),exploration=SESSIONS[0],validation=SESSIONS[1:],
 rules=rules,masks=list(range(1,8)),peak_window_seconds=.3,
 definitions={'peak':'global calc_v speed maximum within last 300ms; earliest tie. Add offset; clamp request to actual Release, choose last past row.',
 'rise':'walk backwards from peak while preceding speed >= ratio*peak; take first row after the last below-threshold sample. No interpolation.',
 'stable':'among >= ratio*peak-speed rows, select smallest absolute backward elevation difference / dt; latest tie. Single State, no vector averaging.',
 'vertical':'maximum calc_v.y among >=70% peak speed rows; earliest tie.',
 'mask':'speed=1,elevation=2,heading=4. Keep recorded Release pose/spin and unselected velocity components.',
 'oracle':'each actual Controller row in last300ms, all7 masks; descriptive low-error sets, never deployed selection.',
 'zero':'0ms display is recorded Baseline; all feature candidates are explicitly selected Controller rows, even the last pre-Release row.'},
 selection='Rank complete 60/60 conditions by arithmetic mean landing XZ error. Freeze global best single, global best combination, best per family and best per component. Deduplicate. Rank only exploration. Evaluate those unchanged on both previously seen validation sessions. No validation-driven tuning.',
 diagnostics='Leave one scenarioBlock out for parameter/mask selection; report held-out changes, not independent confirmatory evidence. Selected rule +/- one Controller row sensitivity; 200ms vs300ms window diagnostic. Component ablations for selected combination.',
 stop='Do not add outcome-fitted exceptions or extra feature families after validation. No B implementation or interval averaging.',
 sources=[{'url':'https://pubmed.ncbi.nlm.nih.gov/22031769/','use':'time-varying outcome and low-error timing ranges'}, {'url':'https://journals.plos.org/ploscompbiol/article?id=10.1371/journal.pcbi.1006013','use':'timing tolerance; not direct proof for this VR mapping'}, {'url':'https://valvesoftware.github.io/steamvr_unity_plugin/api/Valve.VR.SteamVR_Behaviour_Pose.html','use':'peak-based past State selection implementation precedent'}, {'url':'https://pubmed.ncbi.nlm.nih.gov/36315055/','use':'speed/elevation/height coupling'}])
(ROOT/'protocol.json').write_text(json.dumps(protocol,ensure_ascii=False,indent=2),encoding='utf8')
(ROOT/'job_explore.json').write_text(json.dumps(dict(session=SESSIONS[0],mode='explore',rules=['fidelity','fixed:-110']+rules,masks=list(range(1,8)))),encoding='utf8')
paths=[p for ss in SESSIONS for p in (DATA/ss).rglob('*') if p.is_file() and p.suffix.lower() in ['.csv','.json']]
(ROOT/'source_manifest.json').write_text(json.dumps({str(p):hashlib.sha256(p.read_bytes()).hexdigest() for p in paths},indent=2),encoding='utf8')
repo=ROOT.parents[1]
paths=list((repo/'Assets').rglob('*.cs'))+list((repo/'Assets').rglob('*.unity'))
(ROOT/'workspace_before.json').write_text(json.dumps({str(p):hashlib.sha256(p.read_bytes()).hexdigest() for p in paths},indent=2),encoding='utf8')
print('Frozen',len(rules)*7,'feature conditions;',len(paths),'workspace sources;',len(json.loads((ROOT/'source_manifest.json').read_text())),'input files')
