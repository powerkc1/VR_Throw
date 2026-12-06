"""Standalone structural and reference-math checks; NOT a Unity/C# runtime test.
Usage: python Documentation/validate_ab_static.py /path/to/original/VR_Throw.zip
Uses only Python standard library.
"""
from pathlib import Path
import math, random, re, sys, zipfile

root = Path(__file__).resolve().parents[1]
original = Path(sys.argv[1])
scene_old = 'Assets/Scenes/TestMode_2x2.unity'
scene_new = 'Assets/Scenes/TestMode_AB_2x2.unity'
script_root = 'Assets/ThrowResearch/Scripts/Throw/'
count = 0

def check(label, condition):
    global count
    assert condition, label
    count += 1
    print('PASS:', label)

def blocks(s):
    return {int(m.group(1)): m.group(0) for m in re.finditer(r'(?ms)^--- !u!\d+ &(-?\d+).*?\n.*?(?=^--- |\Z)', s)}

with zipfile.ZipFile(original) as z:
    old = z.read(scene_old).decode('utf-8-sig')
    new = (root/scene_new).read_text()
    check('Original R1/V1 scene preserved byte-for-byte', (root/scene_old).read_bytes() == z.read(scene_old))
    changed = [n for n in z.namelist() if not n.endswith('/') and (not (root/n).is_file() or (root/n).read_bytes() != z.read(n))]
    expected = {script_root+'ThrowBall.cs', script_root+'ThrowDecision.cs',
                'Assets/ThrowResearch/Scripts/TelemetryRecorder/ThrowTrialManager.cs', 'ProjectSettings/EditorBuildSettings.asset'}
    check('Only four original files changed: '+', '.join(sorted(changed)), set(changed)==expected)
    a,b=blocks(old),blocks(new)
    check('All removed scene objects are legacy components only', set(a)-set(b)=={1768256334,1768256338,1768256339,1768256340,1768256341,822471668} and not(set(b)-set(a)))
    changed_blocks={i for i in set(a)&set(b) if a[i]!=b[i]}
    print('INFO: Changed scene document IDs:', sorted(changed_blocks))
    check('Original baseline component, grab policy, ball Rigidbody and XRI grab settings preserved', all(a[i]==b[i] for i in [1768256335,1768256336,822471664,822471665] if i in a) and 'm_ThrowVelocityScale: 2' in new and 'm_ThrowSmoothingDuration: 0.25' in new and 'm_Mass: 0.145' in new)
    check('Actual release rule = GripReleased, threshold 0.2', 'releaseRule: 0' in b[1768256335] and 'gripReleaseThreshold: 0.2' in b[1768256335])
    check('All internal scene refs resolve (nonzero local fileIDs)', all(int(i) in b for i in re.findall(r'\{fileID: (-?\d+)\}',new) if int(i)))
    check('A/B scene default and references', all(x in b[1768256342] for x in ['condition: 0','ball: {fileID: 822471667}','baseline: {fileID: 1768256335}','controller: {fileID: 875172905}']))
    check('Trial manager scenario and selector wired to AB', 'algorithm: {fileID: 1768256342}' in b[348042083] and 'manualAlgorithmSelection: 1' in b[348042083] and 'algorithm: {fileID: 1768256342}' in b[1768256343])
    check('Hand is display only', 'fingerModel: {fileID: 0}' in b[822471669] and 'R1VirtualMiddleFingerModel' not in new and 'V1FollowThroughCorrector' not in new)
    for n,id_ in [('SupportPushThrowAlgorithm',1768256342),('SupportPushModeSelector',1768256343)]:
        g=re.search(r'^guid: (\w+)',(root/(script_root+n+'.cs.meta')).read_text(),re.M).group(1)
        check(n+' script GUID matches scene', g in b[id_] and (root/(script_root+n+'.cs')).is_file())
    g=re.search(r'^guid: (\w+)',(root/(scene_new+'.meta')).read_text(),re.M).group(1)
    build=(root/'ProjectSettings/EditorBuildSettings.asset').read_text()
    check('New scene enabled, original scene preserved but disabled in build', f'enabled: 1\n    path: {scene_new}\n    guid: {g}' in build and f'enabled: 0\n    path: {scene_old}' in build)
    guids={}
    for p in (root/'Assets').rglob('*.meta'):
        m=re.search(r'^guid: ([0-9a-f]+)',p.read_text(errors='replace'),re.M)
        if m: guids.setdefault(m.group(1),[]).append(p)
    for p in [root/(scene_new+'.meta'),root/(script_root+'SupportPushThrowAlgorithm.cs.meta'),root/(script_root+'SupportPushModeSelector.cs.meta'),root/(script_root+'Editor/SupportPushEditorChecks.cs.meta')]:
        m=re.search(r'^guid: ([0-9a-f]+)',p.read_text(),re.M)
        check(p.name+' new GUID unique', len(guids[m.group(1)])==1)

# Independent numerical mirror of the documented equations, not execution of C#.
random.seed(20261128)
for _ in range(2000):
    x,y,z=[random.uniform(-20,20) for i in range(3)]
    h=math.hypot(x,z); speed=math.hypot(h,y); pitch=math.atan2(y,h)
    delta=max(0,min(math.radians(10),math.radians(89.9)-pitch))
    target=pitch+delta
    v=(speed*math.cos(target)*x/h,speed*math.sin(target),speed*math.cos(target)*z/h)
    assert abs(math.sqrt(sum(k*k for k in v))-speed)<1e-10
    assert abs(x*v[2]-z*v[0])<1e-9 and x*v[0]+z*v[2]>0
    assert abs(math.atan2(v[1],math.hypot(v[0],v[2]))-target)<1e-10
    # B uses the ORIGINAL vector direction for both A ON and OFF; no lateral contribution.
    d=(x/speed,y/speed,z/speed)
    assert abs(x*d[2]-z*d[0])<1e-9 and x*d[0]+z*d[2]>0
check('Reference math: 2,000 varied velocities, A speed/yaw and B no-lateral invariants', True)

def phase(s,w,t):
    if s=='waiting': return 'finished' if t>.06 else 'pushing' if w>=.8 else s
    return 'finished' if s=='pushing' and w<=.3 else s
s='waiting'
for w,t,expected in [(-2,.01,'waiting'),(3,.02,'pushing'),(.5,.03,'pushing'),(-1,.04,'finished'),(10,.05,'finished')]:
    s=phase(s,w,t); assert s==expected
check('Reference state: delayed onset, hysteresis, reverse stop and no restart', phase('waiting',10,.07)=='finished' and phase('pushing',0,.03)=='finished')
added=0
for w in [35]*20:
    added+=min(max(0,4-added), min(40,3*min(35,max(0,w)))*.02)
check('Reference acceleration integration respects cumulative 4.0 m/s cap', abs(added-4.0)<1e-10)
check('Reference conditions map independent A/B bits', all((i^1)^1==i and (i^2)^2==i for i in range(4)))
check('Strong B defaults and serialized scene values match', all(v in (root/scene_new).read_text() for v in ['accelerationPerRadPerSecond: 3\n','maximumAcceleration: 40\n','maximumAddedSpeed: 4\n']) and all(v in (root/(script_root+'SupportPushThrowAlgorithm.cs')).read_text() for v in ['accelerationPerRadPerSecond = 3f;','maximumAcceleration = 40f;','maximumAddedSpeed = 4f;']))
print(f'\n{count} static/reference checks passed. Unity Editor checks authored but NOT executed; actual compilation, XR detach, input and physics are unverified.')
