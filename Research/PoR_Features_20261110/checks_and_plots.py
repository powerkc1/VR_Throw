"""Independent audit, descriptive pattern analysis and figures from native records."""
from analyze import *
import hashlib,math
import matplotlib
matplotlib.use('Agg')
import matplotlib.pyplot as plt
plt.rcParams.update({'font.family':'Malgun Gothic','axes.unicode_minus':False,'figure.dpi':150})
names={1:'속력',2:'상하각',3:'속력+상하각',4:'수평방향',5:'속력+수평',6:'상하각+수평',7:'전체 속도'}
def vec(d):return np.array([d['x'],d['y'],d['z']])
def elevation(v):return np.degrees(np.arctan2(v[...,1],np.hypot(v[...,0],v[...,2])))
def select(h,rule):
    v=np.array([vec(s['velocity']) for s in h['history']]);t=np.array([s['time'] for s in h['history']]);speed=np.linalg.norm(v,axis=1);end=h['release'];window=.3
    if rule.startswith('window200|'):window=.2;rule=rule.split('|')[1]
    if rule.startswith('neighbor:'):
        prefix,rule=rule.split('|');return np.clip(select(h,rule)+int(prefix.split(':')[1]),0,len(t)-1)
    w=np.flatnonzero((t>=end-window)&(t<=end));p=w[np.argmax(speed[w])]
    if rule=='fidelity':return len(t)-1
    if rule.startswith('sample:'):return int(rule.split(':')[1])
    if rule.startswith('fixed:'):
        available=np.flatnonzero(t<=end+float(rule.split(':')[1])/1000+1e-9);return available[-1] if len(available) else -1
    if rule.startswith('peak:'):
        available=np.flatnonzero(t<=min(end,t[p]+float(rule.split(':')[1])/1000)+1e-9);return available[-1] if len(available) else -1
    if rule.startswith('rise:'):
        ratio=float(rule.split(':')[1]);i=p
        while i>w[0] and speed[i-1]>=ratio*speed[p]:i-=1
        return i
    if rule.startswith('stable:'):
        ratio=float(rule.split(':')[1]);a=elevation(v);w=[i for i in w if i>0 and speed[i]>=ratio*speed[p]]
        return min(w,key=lambda i:(abs(a[i]-a[i-1])/(t[i]-t[i-1]),-i))
    if rule=='vertical':
        w=[i for i in w if speed[i]>=.7*speed[p]];return max(w,key=lambda i:(v[i,1],-i))
    raise ValueError(rule)
hist={ss:{h['index']:h for h in read(ROOT/f'histories_{ss}.jsonl')} for ss in SESSIONS}
allrows=[]
for ss in SESSIONS:
    allrows+=read(ROOT/f"{'explore' if ss==SESSIONS[0] else 'validate'}_{ss}.jsonl")
    allrows+=read(ROOT/f'diagnostic_{ss}.jsonl')
issues=[r for r in allrows if r.get('issue') or r['error']<0]
bad_time=[];bad_index=[];max_metric=0;max_velocity=0
for r in allrows:
    h=hist[r['session']][r['index']];i=select(h,r['rule'])
    if i!=r['sampleIndex']:bad_index.append([r['session'],r['index'],r['rule'],i,r['sampleIndex']])
    if r.get('issue') or r['error']<0:continue
    if r['sampleTime']>r['release']+1e-9:bad_time.append(r)
    if r['error']>=0:max_metric=max(max_metric,abs(np.linalg.norm((vec(r['impact'])-vec(r['target']))[[0,2]])-r['error']))
    if r['rule']=='fidelity':expected=vec(h['velocity'])
    else:
        base=vec(h['velocity']);v=vec(h['history'][i]['velocity']);mask=r['mask']
        s=np.linalg.norm(v if mask&1 else base);theta=np.radians(elevation(v if mask&2 else base));d=v if mask&4 else base;phi=np.arctan2(d[0],d[2]);expected=s*np.array([np.cos(theta)*np.sin(phi),np.sin(theta),np.cos(theta)*np.cos(phi)])
    max_velocity=max(max_velocity,float(np.linalg.norm(expected-vec(r['velocity']))))
source=json.loads((ROOT/'source_manifest.json').read_text());changed=[p for p,h in source.items() if hashlib.sha256(Path(p).read_bytes()).hexdigest()!=h]
workspace=json.loads((ROOT/'workspace_before.json').read_text());workspace_changed=[p for p,h in workspace.items() if not Path(p).exists() or hashlib.sha256(Path(p).read_bytes()).hexdigest()!=h]
write('checks.json',dict(records=len(allrows),native_simulations=sum(json.loads(p.read_text()).get('simulations',0) for p in ROOT.glob('*_done.json')),missing_impacts_or_issues=len(issues),future_samples=len(bad_time),independent_selection_mismatches=bad_index,max_independent_error_difference_m=max_metric,max_independent_velocity_difference_mps=max_velocity,source_files=len(source),source_changes=changed,workspace_cs_scene_changes=workspace_changed))
# Compare the existing fixed-lag runs, preserving their raw files.
old=ROOT.parent/'PoR_20261110';repeat=[]
for ss in SESSIONS:
    previous=read(old/('explore.jsonl' if ss==SESSIONS[0] else ss+'.jsonl'));p={r['index']:r for r in previous if r['id']=='point_m2_-110'}
    now=[r for r in allrows if r['session']==ss and r['rule']=='fixed:-110' and r['mask']==2]
    repeat.append(dict(session=ss,max_error_change=max(abs(r['error']-p[r['index']]['error']) for r in now)))
write('fixed_repeat_check.json',repeat)
summary=json.loads((ROOT/'all_summary.json').read_text(encoding='utf8'));freeze=json.loads((ROOT/'freeze.json').read_text(encoding='utf8'));primary=freeze['primary']
def get(ss,rule,mask):return next(s for s in summary if s['session']==ss and s['rule']==rule and s['mask']==mask)
fig,axes=plt.subplots(1,3,figsize=(14,4.4),sharey=True)
for ax,ss,label in zip(axes,SESSIONS,['탐색','검증 1','검증 2']):
    rules=['fixed:-110','vertical','peak:-100','rise:0.7','stable:.7']; vals=[get(ss,r,2) for r in rules];base=vals[0]['baseline']
    ax.bar(range(len(rules)),[x['mean'] for x in vals],color=['#777','#168ca1','#779c55','#aa7755','#865bb0']);ax.axhline(base,c='#2ba36c',ls='--',label=f'Baseline {base:.3f}m');ax.set_xticks(range(len(rules)),['고정\n-110ms','수직속도\n최고점','속력최고점\n-100ms','상승\n70%','상하각\n완만']);ax.set_title(label);ax.legend(fontsize=8);ax.grid(axis='y',alpha=.2)
axes[0].set_ylabel('평균 착지 오차 (m) · 상하각만 교체');fig.tight_layout();fig.savefig(ROOT/'01_rule_validation.png');plt.close(fig)
fig,axes=plt.subplots(1,3,figsize=(13,4),sharey=True)
for ax,ss,label in zip(axes,SESSIONS,['탐색','검증 1','검증 2']):
    vals=[get(ss,'vertical',m) for m in range(1,8)];ax.bar(range(7),[v['delta'] for v in vals],color=['#168ca1' if v['delta']<0 else '#cf5964' for v in vals]);ax.axhline(0,c='gray');ax.set_xticks(range(7),[names[i].replace('+','\n+') for i in range(1,8)],rotation=35,ha='right',fontsize=8);ax.set_title(label)
axes[0].set_ylabel('候補 - Baseline (m)'.replace('候補','후보'));fig.suptitle('동일한 수직속도 최고점에서 성분 교체 및 결합');fig.tight_layout();fig.savefig(ROOT/'02_components.png');plt.close(fig)
# Per-Attempt error-minimizing sample is a descriptive oracle, not an executable rule.
train=[r for r in allrows if r['session']==SESSIONS[0]];oracle=[]
for mask in [1,2,4,7]:
    for i,h in hist[SESSIONS[0]].items():
        rs=[r for r in train if r['index']==i and r['mask']==mask and r['rule'].startswith('sample:') and r['error']>=0]
        best=min(rs,key=lambda r:r['error']);good=[r for r in rs if r['error']<=best['error']+.05]
        p=select(h,'peak:0');tpeak=(h['history'][p]['time']-h['release'])*1000
        v=vec(h['history'][best['sampleIndex']]['velocity']);maxspeed=np.linalg.norm(vec(h['history'][p]['velocity']))
        runs=[];run=[]
        for r in sorted(good,key=lambda r:r['sampleIndex']):
            if run and r['sampleIndex']!=run[-1]['sampleIndex']+1:runs.append(run);run=[]
            run.append(r)
        if run:runs.append(run)
        contiguous=max(x[-1]['selectedMs']-x[0]['selectedMs'] for x in runs)
        oracle.append(dict(index=i,mask=mask,baseline=h['baseline'],best_error=best['error'],best_ms=best['selectedMs'],peak_ms=tpeak,relative_peak_ms=best['selectedMs']-tpeak,speed_fraction=np.linalg.norm(v)/maxspeed,good_count=len(good),good_span_ms=max(r['selectedMs'] for r in good)-min(r['selectedMs'] for r in good),longest_contiguous_good_ms=contiguous))
savecsv('oracle_descriptive.csv',oracle)
fig,axes=plt.subplots(1,3,figsize=(13,4))
o=[r for r in oracle if r['mask']==2]
axes[0].scatter([r['peak_ms'] for r in o],[r['best_ms'] for r in o],c=[r['baseline'] for r in o],cmap='viridis');axes[0].set(xlabel='속력 최고점 (Release 기준 ms)',ylabel='오차 최소 상하각 시점 (ms)',title='최고점과 좋은 시점의 관계')
axes[1].hist([r['relative_peak_ms'] for r in o],bins=12,color='#168ca1');axes[1].set(xlabel='좋은 시점 - 최고점 (ms)',ylabel='Attempt 수',title='같은 운동 시점에 모이는가?')
axes[2].hist([r['speed_fraction'] for r in o],bins=12,color='#8b69b0');axes[2].set(xlabel='좋은 시점 속력 / 최고 속력',title='같은 속력 단계에 모이는가?')
fig.tight_layout();fig.savefig(ROOT/'03_good_times.png');plt.close(fig)
pattern=[]
for mask in [1,2,4,7]:
    o=[r for r in oracle if r['mask']==mask];pattern.append(dict(mask=mask,oracle_mean=np.mean([r['best_error'] for r in o]),release_std_ms=np.std([r['best_ms'] for r in o]),peak_std_ms=np.std([r['relative_peak_ms'] for r in o]),median_good_span_ms=np.median([r['good_span_ms'] for r in o]),median_contiguous_good_ms=np.median([r['longest_contiguous_good_ms'] for r in o]),speed_fraction_median=np.median([r['speed_fraction'] for r in o]),speed_fraction_iqr=np.quantile([r['speed_fraction'] for r in o],[.25,.75]).tolist()))
write('pattern_summary.json',pattern)
# Paired deltas and uncertainty for all frozen representatives.
fig,axes=plt.subplots(1,3,figsize=(13,4.4),sharey=True)
for ax,ss,label in zip(axes,SESSIONS,['탐색','검증 1','검증 2']):
    vals=[get(ss,x['rule'],x['mask']) for x in freeze['selected']];x=np.arange(len(vals));y=np.array([s['delta'] for s in vals]);lo=y-np.array([s['ci_low'] for s in vals]);hi=np.array([s['ci_high'] for s in vals])-y
    ax.errorbar(x,y,yerr=[lo,hi],fmt='o',capsize=3,c='#168ca1');ax.axhline(0,c='gray');ax.set_xticks(x,[f"{s['rule']}\n{names[s['mask']]}" for s in vals],rotation=55,ha='right',fontsize=7);ax.set_title(label);ax.grid(axis='y',alpha=.2)
axes[0].set_ylabel('평균 변화 (m), 블록 부트스트랩 95% 구간');fig.tight_layout();fig.savefig(ROOT/'04_uncertainty.png');plt.close(fig)
# Diagnostics: selected point +/- one native sample, and 200ms feature window.
diag=[]
for ss in SESSIONS:
    diag+=summarize(read(ROOT/f'diagnostic_{ss}.jsonl'))
savecsv('diagnostic_summary.csv',diag);write('diagnostic_summary.json',diag)
# Common observation ledger: each feature uses a different relative time for each Attempt.
ledger=[]
for ss in SESSIONS:
    rs=sorted([r for r in allrows if r['session']==ss and r['rule']=='vertical' and r['mask']==2],key=lambda r:r['index'])
    for r in rs:
        h=hist[ss][r['index']];ledger.append(dict(session=ss,attempt=f"{r['index']:03d}",rule='vertical',point_input_ms=round(r['selectedMs']+.05,3),actual_sample_ms=r['selectedMs'],baseline_error_m=r['baseline'],candidate_error_m=r['error'],delta_m=r['error']-r['baseline'],baseline_elevation_deg=float(elevation(vec(h['velocity']))),candidate_elevation_deg=float(elevation(vec(r['velocity']))),observed_error_m='',note=''))
savecsv('manual_observation.csv',ledger)
# Pool with equal session weights, resampling six scenario blocks inside each session.
boots=[];pooled=[]
for j,ss in enumerate(SESSIONS):
    rs=[r for r in allrows if r['session']==ss and r['rule']=='vertical' and r['mask']==2]
    bm=[np.mean([r['error']-r['baseline'] for r in rs if hist[ss][r['index']]['block']==b]) for b in range(1,7)]
    boots.append(np.random.default_rng(7110+j).choice(bm,(20000,6)).mean(axis=1))
    pooled+=rs
def pooled_stats(rs,b):return dict(n=len(rs),baseline=np.mean([r['baseline'] for r in rs]),candidate=np.mean([r['error'] for r in rs]),delta=np.mean([r['error']-r['baseline'] for r in rs]),improved=sum(r['error']<r['baseline'] for r in rs),ci=np.quantile(np.mean(b,axis=0),[.025,.975]).tolist())
nextrows=[];nextboots=[]
for j,ss in enumerate(SESSIONS):
    rs=[r for r in allrows if r['session']==ss and r['rule']=='neighbor:1|vertical' and r['mask']==2]
    nextrows+=rs;bm=[np.mean([r['error']-r['baseline'] for r in rs if hist[ss][r['index']]['block']==b]) for b in range(1,7)]
    nextboots.append(np.random.default_rng(7110+j).choice(bm,(20000,6)).mean(axis=1))
write('pooled.json',dict(all_sessions=pooled_stats(pooled,boots),validation_only=pooled_stats([r for r in pooled if r['session']!=SESSIONS[0]],boots[1:]),next_sample_all=pooled_stats(nextrows,nextboots),next_sample_validation=pooled_stats([r for r in nextrows if r['session']!=SESSIONS[0]],nextboots[1:])))
# Actual recorded histories of the preselected capture cases, not generated trajectory illustrations.
plan=json.loads((ROOT/'capture_plan.json').read_text());records=json.loads((ROOT/'capture_records.json').read_text())
for k,(item,r) in enumerate(zip(plan['items'],records)):
    h=hist[item['session']][item['index']];v=np.array([vec(s['velocity']) for s in h['history']]);t=np.array([s['time']-h['release'] for s in h['history']])*1000
    peak=select(h,'peak:0');s=np.linalg.norm(v,axis=1);a=elevation(v);p=np.degrees(np.unwrap(np.arctan2(v[:,0],v[:,2])))
    fig,axes=plt.subplots(3,1,figsize=(10,6),sharex=True)
    for ax,y,c,label in zip(axes,[s,a,p],['#16a4ae','#e68a26','#9866c7'],['Controller 속력 (m/s)','Controller 상하각 (°)','Controller 수평방향 (°, 연속화)']):
        ax.plot(t,y,c=c);ax.axvline(r['selectedMs'],c='#555',ls='--',label='선택 시점');ax.axvline(t[peak],c='#229a60',ls=':',label='최고 속력');ax.axvline(0,c='black',lw=1);ax.set_ylabel(label,fontsize=9);ax.grid(alpha=.2);ax.set_xlim(-300,0)
    axes[0].axhline(.7*s[peak],c='#aaa',lw=.8);axes[0].legend(loc='upper left',fontsize=8,ncol=2);axes[-1].set_xlabel('실제 Release 기준 (ms)')
    fig.suptitle(f"{['탐색','검증 1','검증 2'][SESSIONS.index(item['session'])]} Attempt {item['index']:03d} · {item['rule']} · {r['baseline']:.3f} → {r['error']:.3f}m")
    fig.tight_layout();fig.savefig(ROOT/f'case_history_{k}.png');plt.close(fig)
print('CHECKS',json.loads((ROOT/'checks.json').read_text()));print('PATTERNS',pattern)
