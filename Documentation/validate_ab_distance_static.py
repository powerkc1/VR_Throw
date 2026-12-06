"""Static integration checks. Usage: python Documentation/validate_ab_distance_static.py [original.zip].
Does not compile C# or run Unity/Quest. Original ZIP comparison is optional.
"""
from pathlib import Path
from collections import Counter
import json, re, sys, zipfile

root = Path(__file__).resolve().parent.parent
assets = root / 'Assets'
scenes = assets / 'Scenes'
script = assets / 'ThrowResearch/Scripts'
checks = []
def check(condition, label):
    if not condition:
        raise AssertionError(label)
    checks.append(label)
    print('PASS:', label)

def docs(scene):
    text = scene.read_text(encoding='utf-8')
    entries = re.findall(r'^--- !u!(\d+) &(-?\d+)(?: stripped)?\n(.*?)(?=^--- !u!|\Z)', text, re.M|re.S)
    ids = [int(e[1]) for e in entries]
    check(len(ids)==len(set(ids)), scene.name + ' unique local IDs')
    local = {int(x) for x in re.findall(r'\{fileID: (-?\d+)\}', text)} - {0}
    check(not(local-set(ids)), scene.name+' no dangling local refs: '+str(sorted(local-set(ids))))
    return {int(e[1]):e[2] for e in entries}

old = docs(scenes/'TestMode_AB_2x2.unity')
new = docs(scenes/'TestMode_AB_2x2_Scenario.unity')
test = docs(scenes/'TestMode.unity')
check(set(old) <= set(new), 'AB scene components retained')
changed = {i for i in old if old[i] != new[i]}
check(changed == {348042083, 1768256343, 1926000102, 9223372036854775807}, 'only AB trial manager, selector, title and scene roots altered in copied scene: '+str(changed))
check(set(new)-set(old) == set(range(1912100000,1912100006)), 'Scenario object and five components copied')
check(new[1768256342]==old[1768256342], 'A/B serialized parameters byte-identical')
check(new[1768256335]==old[1768256335], 'baseline component unchanged')
check(new[875172911]==old[875172911], 'controller links unchanged')
check(new[77189357]==test[77189357] and new[77189360]==test[77189360], 'floor matches TestMode')
check(new[822471666]==test[822471666], 'impact recorder matches TestMode')
check('calibrateBeforeScenario: 1' in new[348042083] and 'manualAlgorithmSelection: 0' in new[348042083] and 'scenarioExperiment: {fileID: 1912100005}' in new[348042083], 'calibration and automatic scenario links')
check('m_Enabled: 0' in new[1768256343] and 'm_Enabled: 1' in old[1768256343], 'automatic selector disabled; manual selector retained')
check('supportPushScenario: 1' in new[1912100003], 'separate AB scenario config flag')
check('floor: {fileID: 77189357}' in new[1912100005] and 'target: {fileID: 1912100004}' in new[1912100005] and 'loader: {fileID: 1912100003}' in new[1912100005], 'scenario references')
conditions=['A0B0','A1B0','A0B1','A1B1']
check(re.findall(r'  - id: (\w+)\n    algorithm: \{fileID: (\d+)\}',new[1912100002])==[(c,'1768256342') for c in conditions], 'registry four IDs resolve one AB component')
base=script/'Scenario/Defaults'
source=json.loads((base/'scenario.json').read_text())
ab=json.loads((base/'scenario_ab_2x2.json').read_text())
check(ab['version']==2 and len(ab['blocks'])==12, '12 default blocks')
check(sum(b['repetitions'] for b in ab['blocks'])==120, '120 default completed trials')
check(len({b['id'] for b in ab['blocks']})==12, 'unique block IDs')
wall_tasks=[b for b in source['blocks'] if b['task']=='wall']
check([b['distanceM'] for b in wall_tasks]==[5,10,15], 'original wall distance order')
check(all(b['task']=='wall' and b['repetitions']==10 for b in ab['blocks']), 'wall only, ten repetitions per block')
for i, b in enumerate(ab['blocks']):
    original=wall_tasks[i//4]
    check(b['algorithmId']==conditions[i%4] and all(b[k]==v for k,v in original.items() if k not in ('id','algorithmId','repetitions')), 'preserved original task settings: '+b['id'])
cat=json.loads((base/'gt_references.json').read_text())
for dist in (5,10,15):
    check(any(c['distanceM']==dist and c['recordedHit'] and c['participant']!='P6' for c in cat['candidates']), f'GT candidates exist for {dist}m wall')
guid_map={}
for p in assets.rglob('*.meta'):
    m=re.search(r'^guid: ([a-f0-9]{32})',p.read_text(encoding='utf-8',errors='replace'),re.M)
    if m: guid_map.setdefault(m[1],[]).append(p)
check(all(len(v)==1 for v in guid_map.values()), 'asset GUIDs unique')
for ident in range(1912100002,1912100006):
    guid=re.search(r'm_Script: .*?guid: ([a-f0-9]{32})',new[ident])[1]
    check(guid in guid_map, 'scenario component script GUID '+str(ident))
cguid=re.search(r'^guid: (\w+)',(base/'scenario_ab_2x2.json.meta').read_text(),re.M)[1]
check(cguid in new[1912100003], 'bundled AB JSON GUID correct')
sguid=re.search(r'^guid: (\w+)',(scenes/'TestMode_AB_2x2_Scenario.unity.meta').read_text(),re.M)[1]
build=(root/'ProjectSettings/EditorBuildSettings.asset').read_text()
check(re.findall(r'  - enabled: 1\n    path: (.*?)\n    guid: (\w+)',build)==[('Assets/Scenes/TestMode_AB_2x2_Scenario.unity',sguid)], 'new scene only enabled for build')
manager=(script/'TelemetryRecorder/ThrowTrialManager.cs').read_text()
check(manager.index('throwController.ResetManagedThrow();',manager.index('private IEnumerator PrepareIteration')) < manager.index('scenarioExperiment.ApplyAlgorithmCondition') < manager.index('throwController.SetScenarioAlgorithm(calibrationPending'), 'condition application after reset and before grab')
check('recordedConditionName = conditionInfo?.ConditionName' in manager and 'conditionName = recordedConditionName' in manager and 'scenarioExperiment.SaveTask(currentOutputFolder, outcome)' in manager and 'ab.SaveDiagnostics(currentOutputFolder, outcome)' in manager, 'condition, task and AB diagnostic save paths present')
loader=(script/'Scenario/ExperimentScenarioLoader.cs').read_text()
check('Path.Combine(ThrowCsvStorage.Root, "Config", "AB_2x2_Wall10")' in loader and 'condition.ToString() != id' in loader, 'isolated config path and exact condition parsing')
experiment=(script/'Scenario/ScenarioExperiment.cs').read_text()
check('sharedReferences.Clear()' in experiment and 'key.id = null' in experiment and 'key.algorithmId = null' in experiment and 'key.repetitions = 0' in experiment and 'reference.Sha256 != cached.trajectory.Sha256' in experiment and 'ThrowCsvStorage.WriteNew(path, csv)' in experiment, 'reference reuse and hash guard code present (not runtime-tested)')
if len(sys.argv)>1:
    with zipfile.ZipFile(sys.argv[1]) as z:
        names=[n for n in z.namelist() if not n.endswith('/')]
        check(all((root/n).is_file() for n in names),'all original files retained')
        changes={n for n in names if z.read(n)!=(root/n).read_bytes()}
        allowed={
            'Assets/ThrowResearch/Scripts/Scenario/ExperimentScenarioLoader.cs',
            'Assets/ThrowResearch/Scripts/Scenario/ScenarioExperiment.cs',
            'Assets/ThrowResearch/Scripts/Scenario/ThrowTrialManager.Scenario.cs',
            'Assets/ThrowResearch/Scripts/TelemetryRecorder/ThrowTrialManager.cs',
            'Assets/ThrowResearch/Scripts/Throw/VelocitySupportPushAlgorithm.cs',
            'ProjectSettings/EditorBuildSettings.asset'}
        check(changes==allowed, 'only six intended original files modified; original scenes/config/GT unchanged')
        original=z.read('Assets/ThrowResearch/Scripts/Throw/VelocitySupportPushAlgorithm.cs').decode().replace('\r\n','\n')
        current=(script/'Throw/VelocitySupportPushAlgorithm.cs').read_text()
        a='    private void Append(Sample s)'
        check(original[original.index(a):]==current[current.index(a):], 'AB release math, tracking, B updates, and diagnostic save code unchanged')
print(f'{len(checks)} static checks passed. Unity import, C# compile, reference generation and Quest playback NOT tested.')
