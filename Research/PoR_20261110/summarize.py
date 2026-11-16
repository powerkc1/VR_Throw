# Extend the reproducible analysis of saved Unity experiment records.
from pathlib import Path
import json,collections,csv,html,numpy as np,matplotlib
matplotlib.use('Agg')
import matplotlib.pyplot as plt
root=Path(__file__).parent
plt.rcParams.update({'font.family':'Malgun Gothic','axes.unicode_minus':False,'figure.dpi':150})
sessions=['2026-11-04_23-56-45','2026-11-07_22-58-21','2026-11-07_23-26-10'];files=['explore','2026-11-07_22-58-21','2026-11-07_23-26-10']
allrows=[];groups=[];summary=[]
for session,file in zip(sessions,files):
 rows=[json.loads(l) for l in (root/(file+'.jsonl')).open()];allrows+=rows;d=collections.defaultdict(list)
 for r in rows:d[r['id']].append(r)
 groups.append(d)
 for id,v in d.items():
  valid=[r for r in v if r['error']>=0];delta=np.array([r['error']-r['baseline'] for r in valid]);blocks=collections.defaultdict(list)
  for r in valid:
   path=Path('C:/Users/mompu/AppData/LocalLow/DefaultCompany/VR_Throw')/session/f"attempt_{r['index']:03d}"/'trial_metadata.json'
   block=json.loads(path.read_text(encoding='utf-8-sig'))['scenarioBlock'];blocks[block].append(r['error']-r['baseline'])
  blockmeans=np.array([np.mean(b) for b in blocks.values()]);rng=np.random.default_rng(7110);boot=rng.choice(blockmeans,(20000,len(blockmeans)),replace=True).mean(axis=1);ci=np.quantile(boot,[.025,.975])
  summary.append(dict(session=session,condition=id,n=len(valid),failed=len(v)-len(valid),baseline=np.mean([r['baseline'] for r in valid]),candidate=np.mean([r['error'] for r in valid]),delta=delta.mean(),median_delta=np.median(delta),improved=sum(delta<0),estimated=sum(r['estimated'] for r in valid),ci_low=ci[0],ci_high=ci[1]))
(root/'summary.json').write_text(json.dumps(summary,indent=2,default=lambda x:x.item()),encoding='utf8')
with (root/'all_conditions_summary.csv').open('w',newline='',encoding='utf-8-sig') as f:
 w=csv.DictWriter(f,fieldnames=list(summary[0]));w.writeheader();w.writerows(summary)
primary=[next(s for s in summary if s['session']==ss and s['condition']=='point_m2_-110') for ss in sessions]
print('PRIMARY',json.dumps(primary,indent=2,default=lambda x:x.item()))
fig,ax=plt.subplots(1,2,figsize=(11,4.8));x=np.arange(3)
ax[0].bar(x-.17,[r['baseline'] for r in primary],.34,label='기록 Baseline',color='#40bd7d');ax[0].bar(x+.17,[r['candidate'] for r in primary],.34,label='-110ms 상하각',color='#ff8428');ax[0].set_xticks(x,['탐색','별도 세션 1','최종 검증']);ax[0].set(ylabel='평균 착지 오차 (m)',title='고정한 후보의 세션별 검증');ax[0].legend()
y=np.array([r['delta'] for r in primary]);lo=y-np.array([r['ci_low'] for r in primary]);hi=np.array([r['ci_high'] for r in primary])-y
ax[1].errorbar(x,y,yerr=[lo,hi],fmt='o',capsize=6,color='#246f9c');ax[1].axhline(0,c='gray');ax[1].set_xticks(x,['탐색','별도 세션 1','최종 검증']);ax[1].set(ylabel='후보 - Baseline (m)',title='평균 변화와 블록 부트스트랩 95% 구간')
for a in ax:a.grid(axis='y',alpha=.2)
fig.tight_layout();fig.savefig(root/'03_validation.png');plt.close(fig)
def angle(v):return np.degrees(np.arctan2(v['y'],np.hypot(v['x'],v['z'])))
fig,ax=plt.subplots(1,2,figsize=(11,4.8))
baseangles=[[angle(r['baselineVelocity']) for r in g['point_m2_-110']] for g in groups];candangles=[[angle(r['velocity']) for r in g['point_m2_-110']] for g in groups]
for i in range(3):
 ax[0].scatter(np.full(60,i-.12),baseangles[i],s=12,alpha=.5,color='#40bd7d');ax[0].scatter(np.full(60,i+.12),candangles[i],s=12,alpha=.5,color='#ff8428')
 ax[0].plot([i-.12,i+.12],[np.median(baseangles[i]),np.median(candangles[i])],c='black',lw=3)
 ax[1].scatter(candangles[i],[r['error']-r['baseline'] for r in groups[i]['point_m2_-110']],s=18,alpha=.65,label=['탐색','별도 세션 1','최종 검증'][i])
ax[0].set_xticks(x,['탐색','별도 세션 1','최종 검증']);ax[0].set(ylabel='상하각 (도)',title='초록: Baseline · 주황: -110ms 선택값\n검정선: 중앙값 연결')
ax[1].axhline(0,c='gray');ax[1].set(xlabel='선택한 과거 상하각 (도)',ylabel='후보 - Baseline 착지 오차 (m)',title='같은 지연이 같은 발사각을 뜻하지 않음');ax[1].legend()
for a in ax:a.grid(alpha=.2)
fig.tight_layout();fig.savefig(root/'04_angles.png');plt.close(fig)
refine=[json.loads(l) for l in (root/'refine.jsonl').open()];rd=collections.defaultdict(list)
for r in refine:rd[r['id']].append(r)
fig,ax=plt.subplots(figsize=(9,4.5))
points=sorted((v[0]['ms'],np.mean([r['error'] for r in v])) for k,v in groups[0].items() if v[0]['kind']=='point' and v[0]['mask']==2)
ax.plot(*zip(*points),'o-',label='상하각만 교체');ax.axhline(primary[0]['baseline'],color='black',ls='--',label='기록 Baseline');ax.axvspan(-150,-100,color='#26a991',alpha=.1,label='주변 시점에서도 탐색 평균 개선')
ax.set(xlabel='선택 시각 (ms)',ylabel='평균 착지 오차 (m)',title='탐색의 시간 민감도 · 0ms는 원본 기록 기준');ax.grid(alpha=.2);ax.legend();fig.tight_layout();fig.savefig(root/'05_timing.png');plt.close(fig)
# Experiment ledger, including refinement conditions.
with (root/'refinement_summary.csv').open('w',newline='',encoding='utf-8-sig') as f:
 w=csv.writer(f);w.writerow(['condition','n','mean_error_m','baseline_m','delta_m','improved'])
 for k,v in rd.items():w.writerow([k,len(v),np.mean([r['error'] for r in v]),np.mean([r['baseline'] for r in v]),np.mean([r['error']-r['baseline'] for r in v]),sum(r['error']<r['baseline'] for r in v)])
# All original input files remain unchanged.
import hashlib
manifest=json.loads((root/'source_manifest.json').read_text());changed=[p for p,h in manifest.items() if not Path(p).exists() or hashlib.sha256(Path(p).read_bytes()).hexdigest()!=h]
(root/'integrity.json').write_text(json.dumps({'checked_files':len(manifest),'changed_files':changed,'unity_simulations':len(allrows)+len(refine),'baseline_record_reuse_at_zero':True,'algorithm_b_implemented':False},indent=2),encoding='utf8');assert not changed
print('integrity',len(manifest),'simulations',len(allrows)+len(refine))
# Human-readable report, with real Unity frames and a replay protocol.
def table(rows,keys):
 return '<table><tr>'+''.join('<th>'+html.escape(k)+'</th>' for k in keys)+'</tr>'+''.join('<tr>'+''.join('<td>'+html.escape(f'{r[k]:.3f}' if isinstance(r[k],float) else str(r[k]))+'</td>' for k in keys)+'</tr>' for r in rows)+'</table>'
def pic(name,title):return f'<figure><img src="{name}"><figcaption>{title}</figcaption></figure>'
body='''<h1>PoR 이전 History 선택 실험</h1><p>2026-11-10 · B 구현 전 관찰 프로토타입 · Unity 6000.3.24f1</p>
<h2>결론부터</h2><p><strong>상하각 교체는 유효한 실험 변수였지만, -110ms 고정 규칙과 구간 평균은 최종 검증에서 실패했다.</strong> B에 적용하지 않고 연구 후보로만 보관한다. 최종 검증 결과에 맞춘 재튜닝은 하지 않았다.</p>
<p>원래 Release 입력 판단·시각은 유지한다. 0ms는 Ball CSV의 Release 기록 시각이며 Controller 마지막 행이 아니다. 기본 화면은 기록된 Baseline 궤적·State를 그대로 사용한다. 음수 시점에서 지정한 성분만 과거 Controller calc_v의 속력·상하각·수평 방향으로 교체한다. 교체하지 않는 성분은 해당 Attempt의 기록값이다. 기본 위치·회전·각속도는 Ball Release 기록값을 유지한다. 과거 위치 실험에서는 선택 샘플 위치·회전을 쓴다.</p>
<h2>실험과 검증의 분리</h2><p>11/04 세션 60회를 탐색에 사용했다. 20개 시점(-200~-10ms, 10ms 간격) × 속도 성분의 7개 조합을 실험하고, 5ms 간격 재탐색·구간 폭 20/40/80ms·균등/최근/과거 가중·위치·속력 최고점 기준을 추가했다. 그 뒤 -110ms 상하각만 교체를 주 후보, [-150,-110]ms 균등 평균 상하각을 보조 후보로 고정했다. freeze.json은 별도 두 세션의 결과를 계산하기 전에 작성했다. 세 세션은 서로 다른 Reference 해시를 가진다. Calibration 폴더는 Attempt에서 제외했다.</p>
<h2>전체 결과</h2>'''+table(primary,['session','n','baseline','candidate','delta','improved','ci_low','ci_high'])+pic('03_validation.png','각 세션 60회. 음수는 개선. 모든 주 후보 계산은 유효한 착지 오차를 얻었다.')+'''
<h2>어떤 성분이 유효했나</h2><p>탐색 Baseline 평균 0.907m. 각 성분 조합의 탐색 최저 평균은 속력 1.603m, 상하각 0.768m, 수평 방향 1.024m, 속력+상하각 2.054m, 속력+수평 1.684m, 상하각+수평 0.964m, 전체 속도 2.167m였다. 이 표는 각 조합의 유리한 시점을 골랐음에도 상하각 외 조합은 탐색 평균을 개선하지 못했음을 뜻한다. 모든 대상·시점에서 해당 변수가 무효라는 결론은 아니다.</p>'''+pic('01_components.png','동일 위치, 같은 실제 Release 시각에서 선택 성분만 교체.')+pic('02_individual.png','탐색 -110ms: 42/60 개선. 최악 악화 약 0.860m도 함께 남겼다.')+pic('05_timing.png','탐색에서는 한 샘플에만 의존한 효과는 아니었다. 하지만 세션 간 재현은 별개였다.')+'''
<h2>반복 실험에서 확인한 것</h2><p>[-150,-110]ms 균등 평균은 탐색 0.766m, 최근 강조 가중치는 0.765m였다. 점 선택 0.768m 대비 수 mm 차이로, 복잡한 가중치가 더 좋다고 주장할 근거가 부족하다. 과거 위치까지 쓴 -110ms는 1.262m로 악화됐다. Release 이전 300ms의 속력 최고점에서 상하각을 선택한 조건도 탐색 2.196m, 별도 세션 1에서 3.927m, 최종 세션에서 2.186m로 개선되지 않았다. 이것은 검토한 단순 최고점 규칙의 결과이며 가능한 모든 History 특징을 부정하는 결과는 아니다.</p>
<h2>왜 마지막 세션에서 실패했나</h2><p>Baseline→후보 평균 상하각은 탐색 23.8→42.5도, 별도 세션 1은 16.7→31.6도, 최종 세션은 27.2→36.1도였다. 그러나 최종 세션의 후보 중앙값은 57.6도이고 전체 범위는 -82.5~80.1도로 넓었다. 평균 하나로는 이 분포를 설명할 수 없다. 같은 -110ms가 같은 운동 상태를 선택하지 않는다는 관찰 근거다. 최종 세션의 평균 앞뒤 오차는 -1.262→-2.969m로 더 짧아졌다. 높은/음수의 발사각이 섞여 비행 결과가 달라졌지만, 참가자 습관이나 모션 속도 중 무엇이 원인인지는 확정하지 않았다. 새로운 필터·보정 규칙을 검증 데이터에 맞춰 만들지 않았다.</p>'''+pic('04_angles.png','과거 값의 분포 차이를 관찰한 결과. 분포만으로 인과관계를 확정하지 않는다.')+'''
<h2>재현 오차와 평가 범위</h2><p>기록된 Release State를 그대로 재발사한 검사에서 실제 Baseline 착지점과의 XZ 차이는 세션별 평균 0.028/0.065/0.059m, 최대 0.065/1.040/1.269m였다. 두 후속 세션에는 15cm 이상 차이 사례가 각각 4회/3회 있다. 따라서 기록 행을 정확한 Native detach 초기 State라고 단정하거나 미세한 개선을 성능으로 확정하면 안 된다. 이 사례를 일시적으로 제외하는 민감도 확인에서도 주 후보 변화는 -0.565m / +1.454m로 검증 실패 방향이 유지됐다. 공식 표에는 모두 포함했다.</p>
<p>Impact 추정은 기존 Evaluation 방식으로 포함했다. 주요 실험의 실제/추정 여부는 JSONL과 CSV의 estimated 필드에 남겼다. 물리 조건은 현재 Evaluation 환경을 복제한 별도 PhysicsScene이며 TestMode와의 현재 설정 대응 검사를 통과했다. 과거 Capture 때의 전체 물리 설정을 증명하는 자료는 부족하다. 실제 사용자의 UX 효과나 참가자 전체에 대한 일반화는 이번 결과로 주장하지 않는다.</p>
<p>평균 차이는 같은 Attempt의 후보 오차-Baseline 오차의 평균이다. 신뢰구간은 metadata scenarioBlock별 10회 평균을 6개 블록 단위로 20,000회 재표집한 percentile 구간이다(seed=7110). 블록 수가 적고 무작위 참가자 표본이 아니므로 기술적인 불확실성 요약이다. 탐색의 다수 조건에서 최솟값을 골랐으므로 탐색 구간은 확인적 검정으로 해석하지 않는다. 동일 규칙을 고정한 후속 세션 결과가 판단 기준이다.</p>
<h2>사용자가 직접 따라 하는 시나리오</h2><ol>
<li>ThrowEvaluation 실행 → CSV Load에 세션 상위 폴더 경로를 입력한다. 60개 Attempt와 해당 동적 Reference가 연결됐는지 확인한다.</li>
<li>State Analysis → 시점 분석 → 시간 입력 0ms 후 적용. 발사 위치는 실제 Release. 후보는 Baseline 기록과 같아야 한다.</li>
<li>속력 고정 ON, 상하 고정 OFF, 좌우 고정 ON. 시간 입력 -110ms → 적용. 선택 시각과 실제 Release 흰 선은 별개다. 실제 발사 시각은 그대로 유지된다.</li>
<li>탐색 세션 Attempt 028: Baseline 약 1.618m → 후보 약 0.387m 개선을 확인한다. Attempt 012는 약 0.860m 악화한 반례다. 한 사례로 전체를 판단하지 않는다.</li>
<li>시간을 -140/-110/-80ms로 바꾸고 선택 Attempt와 전체 보기에서 비교한다. 오른쪽 미리보기는 우클릭+WASD, Q/E, Shift, Esc로 조작한다. 숫자 오차와 착지 마커를 함께 본다.</li>
<li>속력만 실험하려면 속력 OFF/상하 ON/좌우 ON으로 바꾸고 -60ms를 적용한다. 탐색에서 평균 악화했던 조건이다. 다시 상하각 조건으로 복구한 뒤 비교한다.</li>
<li>구간 분석: 속력/좌우 고정 ON, 실제 Release 위치. 시작 -150ms/끝 -110ms, 네 가중치 모두 1로 설정한다. 점 선택 대비 차이가 큰지 작은지 관찰한다. 구간 끝은 HUD 숫자를 확인하면서 드래그한다.</li>
<li>분석창을 닫고 11/07 22:58 세션을 로드해 같은 설정을 반복한다. 이후 23:26 세션에 똑같이 적용한다. 마지막 세션 Attempt 009 등에서 큰 악화를 확인하고 평균 결과표와 비교한다.</li>
<li>관찰은 Attempt/설정/앞뒤·좌우 변화/예상과 일치 여부로 기록한다. 설정을 바꿨다면 별도 탐색으로 표시한다. 원본·Proposed Ball CSV를 생성/수정할 필요는 없다.</li></ol>
<h2>실제 Unity 화면</h2><p>아래는 복제 프로젝트의 실제 Play Mode/Game View를 Unity ScreenCapture로 기록한 화면이다. 설명용 생성 이미지가 아니다. 프레임 수치와 별도 계산 결과가 대응하는지 확인했다. 물리 마우스·키보드 입력 전체 동작은 별도 확인이 필요하다.</p>'''
for name,title in [('viewport_0.png','탐색 · 변경 없는 0ms 기본 상태'),('viewport_1.png','탐색 Attempt 028 · -110ms 상하각만 교체 · 큰 개선'),('viewport_2.png','탐색 Attempt 012 · 같은 규칙의 악화 사례'),('viewport_4.png','탐색 · 구간 분석 · [-150,-110]ms 균등 가중'),('holdout_viewport_1.png','최종 검증 Attempt 009 · 같은 -110ms 규칙의 실패')]:body+=pic(name,title)
body+='''<h2>근거와 파일</h2><p>상태-시간에 따른 오차 관찰의 연구 배경: <a href="https://pmc.ncbi.nlm.nih.gov/articles/PMC3349626/">Cohen &amp; Sternad, 2012</a>. 이 연구의 단순화된 가상 투척과 현재 VR 시스템은 동일 과제가 아니다.</p><p>전체 수치: all_conditions_summary.csv / exploration_summary.csv / refinement_summary.csv. 실제 Unity 개별 계산: explore.jsonl, refine.jsonl, 세션별 jsonl. 후보 고정: freeze.json. 입력 보존: source_manifest.json, integrity.json. 본 보고서의 수치는 저장된 계산 결과로 다시 생성할 수 있다. B State Generator는 비어 있으며 이번 규칙은 설치하지 않았다.</p>'''
(root/'REPORT.html').write_text('<!doctype html><html lang="ko"><meta charset="utf-8"><title>PoR History 선택 실험</title><style>body{font:16px/1.75 "Malgun Gothic",sans-serif;max-width:1100px;margin:40px auto;padding:0 24px;color:#21313c}h1,h2{line-height:1.3}h2{margin-top:40px}table{border-collapse:collapse;width:100%;font-size:14px}td,th{padding:8px;border:1px solid #ccd6df;text-align:right}img{max-width:100%;border:1px solid #d6dde3}figure{margin:30px 0}figcaption{color:#526674;font-size:14px}strong{color:#9e362c}</style>'+body+'</html>',encoding='utf8')
