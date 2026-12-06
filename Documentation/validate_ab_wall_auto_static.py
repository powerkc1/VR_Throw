"""Static checks and independent Python simulation; not C# compilation or Unity execution."""
from pathlib import Path
import random, json, zipfile, sys
root=Path(__file__).resolve().parent.parent
s=root/'Assets/ThrowResearch/Scripts'
blocks=json.loads((s/'Scenario/Defaults/scenario_ab_2x2.json').read_text())['blocks']
keys=[(b['distanceM'],b['algorithmId']) for b in blocks]
assert len(keys)==len(set(keys))==12 and sum(b['repetitions'] for b in blocks)==120
assert all(b['task']=='wall' and b['repetitions']==10 for b in blocks)
print('PASS: 12 unique Wall blocks, 120 trials')
orders=set(); max_attempts=0
for seed in range(1000):
    rng=random.Random(seed)
    for attempt in range(1,100001):
        order=sorted(keys); rng.shuffle(order)
        if all(a[0]!=b[0] and a[1]!=b[1] for a,b in zip(order,order[1:])): break
    else: raise AssertionError(seed)
    assert set(order)==set(keys)
    orders.add(tuple(order)); max_attempts=max(max_attempts,attempt)
print(f'PASS: independent Python shuffle model, 1000 seeds, {len(orders)} unique orders, max attempts {max_attempts}; not C# RNG execution')
manager=(s/'TelemetryRecorder/ThrowTrialManager.cs').read_text()
grab=manager.split('private void OnGrabbed(',1)[1].split('private void OnReleased(',1)[0]
assert 'UsesSupportPushScenario' in grab and 'Stage = ThrowTrialStage.WaitingForRecording;' in grab and 'TryArmRecording()' in grab
arm=manager.split('public bool TryArmRecording()',1)[1].split('private void OnGrabbed',1)[0]
assert 'controllerRecorder.BeginTrial' in arm and 'ballRecorder.BeginTrial' in arm and 'ThrowTrialStage.RecordingHeld' in arm
assert 'if (!UsesSupportPushScenario) TryArmRecording();' in manager
print('PASS: grab starts existing dual recorder lifecycle; A-button path preserved outside auto AB')
cal=(s/'TelemetryRecorder/ThrowTrialManager.Calibration.cs').read_text()
assert 'UsesSupportPushScenario ? AutoCalibrationGrabInstruction : CalibrationGrabInstruction' in cal
print('PASS: scoped calibration instruction')
loader=(s/'Scenario/ExperimentScenarioLoader.cs').read_text(); experiment=(s/'Scenario/ScenarioExperiment.cs').read_text()
assert 'source.GroupBy(b => (b.distanceM, b.algorithmId)).Count() != 12' in loader
assert 'order[i].distanceM == order[i - 1].distanceM || order[i].algorithmId == order[i - 1].algorithmId' in loader
assert 'attempt < 100000' in loader and 'sessionRandomSeed.HasValue' in loader
assert experiment.index('loader.Load();')<experiment.index('loader.RandomizeWallSession(')
assert 'Config.blocks = CreateRandomizedWallOrder(Config.blocks, seed)' in loader and 'ScenarioJson = JsonUtility.ToJson(Config, true);' in loader
assert '"randomization.json"' in loader and 'randomSeed = sessionRandomSeed.Value' in loader and 'blockOrder = Config.blocks.Select(b => b.id).ToArray()' in loader
print('PASS: runtime shuffle wiring, bounded retries, session snapshot')
if len(sys.argv)>1:
    with zipfile.ZipFile(sys.argv[1]) as z:
        names=[n for n in z.namelist() if not n.endswith('/')]
        changes={n for n in names if (root/n).read_bytes()!=z.read(n)}
        expected={'Assets/ThrowResearch/Scripts/'+n for n in ['TelemetryRecorder/ThrowTrialManager.cs','TelemetryRecorder/ThrowTrialManager.Calibration.cs','Scenario/ScenarioExperiment.cs','Scenario/ExperimentScenarioLoader.cs','Throw/Editor/SupportPushScenarioEditorChecks.cs']}
        assert changes==expected,changes
        print('PASS: only five original C# files changed; all original scenes, AB algorithm and settings unchanged')
print('Unity/C# compile, Quest runtime and recorder event timing NOT tested.')
