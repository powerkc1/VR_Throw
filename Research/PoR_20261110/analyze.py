from pathlib import Path
import json,collections,csv,numpy as np,matplotlib
matplotlib.use('Agg')
import matplotlib.pyplot as plt
root=Path('Research/PoR_20261110');plt.rcParams.update({'font.family':'Malgun Gothic','axes.unicode_minus':False,'figure.dpi':140})
a=[json.loads(l) for l in (root/'explore.jsonl').open()];d=collections.defaultdict(list)
for r in a:d[r['id']].append(r)
base=np.mean([r['baseline'] for r in d['fidelity']]);fig,ax=plt.subplots(figsize=(10,5))
names={1:'속력',2:'상하각',3:'속력+상하각',4:'수평 방향',5:'속력+수평',6:'상하각+수평',7:'전체 속도'}
for mask in range(1,8):
 vals=sorted([(v[0]['ms'],np.mean([r['error'] for r in v if r['error']>=0])) for v in d.values() if v[0]['kind']=='point' and v[0]['mask']==mask]);ax.plot(*zip(*vals),label=names[mask],lw=2.5 if mask==2 else 1,alpha=1 if mask==2 else .65)
ax.axhline(base,color='black',ls='--',label=f'기록 Baseline {base:.3f}m');ax.set(xlabel='실제 Release 이전 선택 시각 (ms)',ylabel='평균 착지 오차 (m)',title='탐색 60회 · 같은 Release 위치 · 성분별 History 교체')
ax.legend(ncol=2);ax.grid(alpha=.2);fig.tight_layout();fig.savefig(root/'01_components.png');plt.close(fig)
b=d['point_m2_-110'];delta=np.array([r['error']-r['baseline'] for r in b]);fig,ax=plt.subplots(1,2,figsize=(11,4))
ax[0].bar(range(60),delta,color=np.where(delta<0,'#269b68','#d95560'));ax[0].axhline(0,color='gray');ax[0].set(xlabel='Attempt',ylabel='후보 − Baseline (m)',title='−110ms 상하각만 교체 · 개별 개선/악화')
ax[1].scatter([r['baseForward'] for r in b],[r['forward'] for r in b]);lim=[-2.5,1.5];ax[1].plot(lim,lim,'k--');ax[1].axhline(0,color='gray');ax[1].axvline(0,color='gray');ax[1].set(xlabel='Baseline 앞뒤 오차 (m)',ylabel='후보 앞뒤 오차 (m)',title='앞뒤 치우침의 변화 · 음수는 목표 앞')
for x in ax:x.grid(alpha=.2)
fig.tight_layout();fig.savefig(root/'02_individual.png');plt.close(fig)
# Analysis-only CSV, not a Ball telemetry export.
with (root/'exploration_summary.csv').open('w',newline='',encoding='utf-8-sig') as f:
 w=csv.writer(f);w.writerow(['condition','changed_components','requested_ms','valid_n','baseline_mean_m','candidate_mean_m','delta_mean_m','improved_n','estimated_n'])
 for k,v in d.items():
  ok=[r for r in v if r['error']>=0];w.writerow([k,v[0]['mask'],v[0]['ms'],len(ok),np.mean([r['baseline'] for r in ok]),np.mean([r['error'] for r in ok]),np.mean([r['error']-r['baseline'] for r in ok]),sum(r['error']<r['baseline'] for r in ok),sum(r['estimated'] for r in ok)])
