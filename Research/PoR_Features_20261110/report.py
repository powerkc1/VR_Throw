"""Korean research report and manual viewport scenarios from preserved experiment records."""
from analyze import *
from checks_and_plots import names,vec,elevation
import html
import matplotlib.pyplot as plt
s=json.loads((ROOT/'all_summary.json').read_text(encoding='utf8'));d=json.loads((ROOT/'diagnostic_summary.json').read_text(encoding='utf8'));p=json.loads((ROOT/'pooled.json').read_text());f=json.loads((ROOT/'freeze.json').read_text(encoding='utf8'));checks=json.loads((ROOT/'checks.json').read_text());patterns=json.loads((ROOT/'pattern_summary.json').read_text());plan=json.loads((ROOT/'capture_plan.json').read_text());records=json.loads((ROOT/'capture_records.json').read_text())
def get(ss,rule,mask=2):return next(x for x in s+d if x['session']==ss and x['rule']==rule and x['mask']==mask)
def table(headers,rows):return '<table><thead><tr>'+''.join('<th>'+html.escape(str(x))+'</th>' for x in headers)+'</tr></thead><tbody>'+''.join('<tr>'+''.join('<td>'+str(x)+'</td>' for x in row)+'</tr>' for row in rows)+'</tbody></table>'
def figure(src,caption):return f'<figure><img loading="lazy" src="{src}"><figcaption>{caption}</figcaption></figure>'
labels=['탐색','검증 1','검증 2']
fig,ax=plt.subplots(figsize=(10,4.8));x=np.arange(3);w=.2
for offset,rule,label,color in [(-w,'neighbor:-1|vertical','한 샘플 앞','#ae7083'),(0,'vertical','수직속도 최고점','#168ca1'),(w,'neighbor:1|vertical','한 샘플 뒤','#ae8b38')]:
    ax.bar(x+offset,[get(ss,rule)['delta'] for ss in SESSIONS],w,label=label,color=color)
ax.axhline(0,c='gray');ax.set_xticks(x,labels);ax.set(ylabel='후보 - Baseline 평균 착지 오차 (m)',title='상하각만 교체 · 선택 시점 앞뒤 한 샘플 민감도');ax.legend();ax.grid(axis='y',alpha=.2);fig.tight_layout();fig.savefig(ROOT/'05_point_sensitivity.png');plt.close(fig)
sections=[]
sections.append('''<h1>Controller History 시점 선택 실험</h1><p class="sub">2026-11-10 · 고정 시간 실험의 후속 연구 · B 구현 전 후보 분석</p>
<h2>결과</h2><p><strong>움직임 특징에 맞춰 시점을 선택해도, 기존 고정 시간 실험을 대체할 만큼 안정적인 보정 규칙은 확인되지 않았다.</strong> 다만 수직 속도 최고점 다음 샘플의 상하각을 사용하는 진단 조건에서는 세 세션 모두 평균이 개선됐다. 이 조건은 추가 검증할 후보로 남긴다. B 알고리즘에는 적용하지 않았다.</p>
<p>평가 목표는 평균 착지 오차다. 모든 Attempt의 개선을 요구하지 않았다. 탐색 60회와 검증 두 세션 각 60회를 사용했으며, 두 검증 세션은 앞선 연구에서 이미 결과를 확인한 자료다. 이번 결과를 새 블라인드 검증이라고 부르지 않는다.</p>''')
rows=[]
for ss,label in zip(SESSIONS,labels):
    a=get(ss,'vertical');b=get(ss,'neighbor:1|vertical');old=get(ss,'fixed:-110')
    rows.append([label,f"{a['baseline']:.3f}",f"{old['mean']:.3f}",f"{a['mean']:.3f}",f"{b['mean']:.3f}",f"{a['improved']}/60",f"{b['improved']}/60"])
sections.append(table(['세션','Baseline (m)','기존 -110ms 상하각','수직속도 최고점 상하각','그다음 샘플 상하각','최고점 개선 수','다음 샘플 개선 수'],rows))
a=p['all_sessions'];b=p['next_sample_all'];bv=p['next_sample_validation']
sections.append(f'''<p>180회 전체 평균은 Baseline {a['baseline']:.3f}m → 최고점 {a['candidate']:.3f}m(변화 {a['delta']:+.3f}m), 다음 샘플 {b['candidate']:.3f}m(변화 {b['delta']:+.3f}m)이다. 다음 샘플의 전체 평균 개선은 {-b['delta']/b['baseline']*100:.1f}%다. 검증 두 세션 120회만 합치면 다음 샘플 변화는 {bv['delta']:+.3f}m다.</p>
<p>전체 평균 개선과 세션별 차이를 함께 남긴다. 최고점 조건은 검증 2 평균을 악화시켰다. 다음 샘플 조건은 세 세션 평균이 모두 개선됐지만 탐색·검증 2 각각의 블록 불확실성 구간은 0을 포함한다. 진단 결과를 보고 규칙을 수정하거나 새 임계값을 추가하지 않았다.</p>''')
sections.append(figure('05_point_sensitivity.png','같은 규칙을 앞뒤 한 Controller 샘플 옮겼다. 검증 2의 큰 변동이 핵심 반례다. 샘플은 약 14ms이며 Attempt마다 실제 간격이 다르다.'))
sections.append('''<h2>물리적으로 왜 이 성분과 시점을 보는가?</h2>
<p>공기저항·회전 효과를 제외하고 높이 h에서 속력 v, 상하각 θ로 수평 바닥에 던지는 단순 모델의 사거리는 <code>R = (v cosθ / g) × (v sinθ + √(v² sin²θ + 2gh))</code>다. 따라서 상하각을 높이면 수직 속도와 비행 시간은 늘 수 있지만 수평 속도는 줄어든다. 각도를 무조건 높이는 방식이 항상 목표에 가까워지는 것은 아니다. 이 식은 설명용이며 실제 평가는 Unity 물리 결과를 사용했다.</p>
<p>수직 속도 최고점은 <code>v sinθ</code>가 큰 시점이다. 속력 최고점이나 상하각 최고점과 같을 필요가 없다. 이번 규칙은 충분히 빠른 구간 안에서 상승 성분이 강한 순간을 선택한다는 가설이다. 하지만 검증 2 Attempt 007처럼 지나치게 높은 상하각을 가져오면 높은 궤적과 짧은 수평 이동이 만들어질 수 있다. 캡처에서 이 변화를 확인할 수 있다.</p>
<p>고정 -110ms의 후보 상하각 중앙값은 탐색/검증1/검증2 약 43.3/31.6/57.6°로 달랐다. 같은 시간 차이가 같은 움직임 단계를 의미하지 않는다는 기존 관찰에서 특징 기반 선택을 시험했다. 최고점에 맞춰도 오차가 작은 시점들이 더 모이지 않았다면, 최고점 정렬 자체가 충분한 설명은 아니라는 결과로 남긴다.</p>
<h2>실험 조건과 순서</h2><ol>
<li><code>protocol.json</code>에 14개 규칙·7개 성분 조합·선정 기준·민감도 검사를 기록했다.</li>
<li><code>2026-11-04_23-56-45</code>만 사용해 탐색했다. 실제 Release 이전 300ms의 모든 Controller 샘플을 별도로 재발사해 좋은 시각들의 분포도 계산했다.</li>
<li>탐색 평균으로 대표 규칙을 선정해 <code>freeze.json</code>에 고정했다. 각 규칙에서 7개 성분 조합을 함께 고정하여 결합 효과를 비교했다.</li>
<li><code>2026-11-07_22-58-21</code>, <code>2026-11-07_23-26-10</code>에 같은 조건을 적용했다.</li>
<li>사전 계획한 앞뒤 한 샘플·200ms 범위 민감도를 확인했다. 검증 결과에 따른 재튜닝은 하지 않았다.</li></ol>
<p>0ms는 Ball CSV의 실제 Release 기록 시각이다. 실제 발사 시각과 버튼 판단은 유지했다. 과거 Controller의 <code>calc_v</code>에서 지정한 성분만 가져오고, 나머지 속도 성분과 위치·회전·각속도는 해당 Attempt의 기록된 Release 값을 유지했다. 기본 0ms 화면은 기록 Baseline 그대로이며, 특징 기반 후보는 명시적으로 과거 Controller 샘플을 선택한 결과다.</p>
<p>속력 1, 상하각 2, 수평방향 4의 비트 마스크로 7개 교체 조합을 구성했다. 속력·각도 결합은 속도 벡터로 재구성했다. 위치를 바꾸거나 구간 평균·가중치를 추가하지 않았다. 모든 비행은 기존 ThrowBall과 동일한 Rigidbody·Evaluation 환경을 복제한 독립 PhysicsScene에서 계산했다.</p>
<h2>가설과 구체적 규칙</h2>''')
sections.append(table(['가설','시험한 규칙','관찰 결과'],[
 ['속력 최고점을 기준으로 정렬하면 좋은 시점이 더 일관된다','최고점 기준 -100/-80/-60/-40/-20/0/+20ms. Release 이후 요청은 Release까지로 제한','최고점 정렬이 좋은 시점 분포를 더 좁히지 않았다. 최고점 자체에서 속력 교체는 탐색 평균을 악화시켰다.'],
 ['속력 상승의 같은 단계가 같은 시간 차이보다 유리하다','최고 속력의 50/70/85/95%에 도달하는 연속 상승 부분의 첫 샘플','대표 70% 상하각은 탐색·검증 1 개선, 검증 2 악화.'],
 ['빠른 움직임 중 상하각 변화가 완만한 시점은 안정적이다','최고 속력의 70/85% 이상인 샘플 중 뒤쪽 차분 상하각 변화율 절댓값 최소. 동률이면 나중 시점','상하각만 교체한 탐색 평균도 Baseline보다 나빴다. 완만한 각도와 정확한 각도는 같지 않았다.'],
 ['상승 성분이 강한 시점에서 발사 방향을 얻을 수 있다','속력이 최고점의 70% 이상인 샘플 중 calc_v.y 최대. 동률이면 먼저 나온 시점','탐색의 특징 규칙 중 가장 좋았지만 검증 2 평균 악화. 다음 샘플 조건은 별도 후속 후보.']]))
sections.append('''<p>속력 상승 규칙은 최고점에서 뒤로 걸어가며 직전 샘플이 임계 속력 이상인 동안 이동한다. 즉 최고점으로 이어지는 연속 부분을 선택한다. 안정성 규칙은 각도 차이를 실제 시간 차이로 나눈 값을 사용한다. 이 정의와 비율은 이번 연구의 시험 조건이며 선행 연구가 보장하는 정답은 아니다.</p>''')
sections.append(figure('01_rule_validation.png','대표 규칙의 상하각만 교체한 결과. 최고점-100ms는 검증 2에서 과거 Held History 부족 1회가 있어 n=59, 나머지 막대는 n=60이다. 정식 수치와 짝지은 Baseline은 all_summary.csv에 있다.'))
sections.append('''<h2>Attempt별 좋은 시각과 움직임의 관계</h2><p>각 Controller 샘플에서 재발사한 결과 중 가장 작은 오차와 그 최소값+0.05m 이내인 샘플들을 관찰했다. 이 최소값은 실제 결과를 본 뒤 고른 관찰용 값이며 실행 가능한 시점 선택 규칙의 성능이 아니다. 가까운 두 샘플의 간격에서도 결과가 달라질 수 있다.</p>''')
sections.append(table(['교체 성분','Attempt별 최소 오차 평균(m)','Release 기준 좋은 시점 표준편차(ms)','최고점 기준 표준편차(ms)','연속 저오차 부분 길이 중앙값(ms)'],[[names[x['mask']],f"{x['oracle_mean']:.3f}",f"{x['release_std_ms']:.1f}",f"{x['peak_std_ms']:.1f}",f"{x['median_contiguous_good_ms']:.1f}"] for x in patterns]))
sections.append('''<p>최고점을 기준으로 맞춰도 모든 성분에서 시점 분산이 줄지 않았다. 상하각의 최소 오차 시점은 최고 속력 근처에 일정하게 모이지 않았다. 속력만 교체한 최소점의 속력/최고 속력 비율 중앙값은 약 0.76이었지만, 시점 선택 규칙으로 적용한 결과에는 그 이점이 유지되지 않았다. 개별 결과에 맞는 State가 존재하는 것과 결과를 보지 않고 그 시점을 고르는 것은 별개의 문제다.</p>
<p>상하각의 저오차 샘플 전체가 퍼진 폭 중앙값은 약 111ms였으나, 실제로 연속한 부분의 길이 중앙값은 약 28ms였다. 떨어진 여러 좋은 부분을 하나의 넓은 안정 구간으로 해석하지 않았다. 최소+0.05m는 분포 관찰용이며 시뮬레이션의 재현 오차보다 확실히 작은 개선이라고 주장하지 않는다.</p>''')
sections.append(figure('03_good_times.png','탐색 세션의 상하각 최소 오차 시점 분포. 최고 속력 기준 정렬이나 속력 비율 하나로 설명되는 강한 공통점은 확인하지 못했다.'))
sections.append('''<h2>성분을 결합하면 더 좋아지는가?</h2><p>대표 수직속도 규칙의 같은 선택 시점에서 모든 조합을 비교했다. 상하각+수평방향 조합은 상하각만 교체한 조건보다 세 세션 모두 평균 오차가 컸다. 속력을 추가한 조합도 추가 이점의 근거를 보이지 않았다. 따라서 현재 자료에서는 상하각에 다른 성분을 더해 보정해야 한다는 결론을 내리지 않는다.</p>''')
sections.append(figure('02_components.png','값이 음수면 평균 개선. 검증 2의 속력이 포함된 네 조건에는 실제·추정 Floor Impact 모두 없는 1회가 있어 n=59이다. 실패를 0오차로 대체하지 않았다.'))
sections.append('''<h2>민감도와 후속 후보</h2>''')
rows=[]
for rule,name in [('neighbor:-1|vertical','최고 수직속도 한 샘플 앞'),('vertical','최고 수직속도'),('neighbor:1|vertical','최고 수직속도 한 샘플 뒤'),('window200|vertical','최고 수직속도 · 200ms 탐색 범위')]:
    rows.append([name]+[f"{get(ss,rule)['mean']:.3f}" for ss in SESSIONS])
sections.append(table(['상하각만 교체','탐색 평균(m)','검증 1 평균(m)','검증 2 평균(m)'],rows))
sections.append('''<p>한 샘플 뒤 조건은 시점 분석을 마무리하면서 보관할 구체적인 후보다. 정의는 ‘실제 Release 이전 300ms의 최고 속력 70% 이상인 샘플 중 수직 속도 최대 시점을 찾고, 그 다음 기록 샘플의 상하각을 사용한다. 다음 샘플이 없으면 마지막 과거 샘플을 사용한다’다. 모든 정보는 실제 Release 때 이미 존재한다. 다만 이 진단 결과를 확인한 자료로 다시 선택했으므로 새 독립 세션에서의 확인은 남아 있다.</p>
<p>반례도 크다. 검증 2 Attempt 007은 최고점에서 3.193m, 다음 샘플에서 1.557m지만 Baseline은 0.684m다. Attempt 050은 최고점 0.284m에서 다음 샘플 0.972m로 악화된다. 한 샘플 뒤가 각 Attempt의 정답이라는 해석은 성립하지 않는다.</p>''')
sections.append(figure('04_uncertainty.png','탐색에서 고정한 대표 조건들의 평균 변화와 블록 불확실성 구간. 세션을 합친 평균 개선과 조건별 안정성은 함께 확인해야 한다.'))
sections.append('''<h2>수치의 의미와 검증 범위</h2><p>착지 오차는 Reference Impact와 후보 Impact의 XZ 평면 거리다. 평균 변화는 동일 Attempt의 후보 오차-Baseline 오차를 평균했다. 성분 결합은 같은 규칙·같은 Attempt끼리 비교한다. Impact 추정은 기존 방식대로 포함했고 별도 성능 지표로 나누지 않았다.</p>
<p>블록별 10회 평균 6개를 20,000회 재표집한 95% percentile 구간(seed=7110)을 제공한다. 전체 평균은 세션마다 6개 블록을 따로 재표집하고 세 세션을 같은 비중으로 평균했다. 블록 수가 적고 같은 사용자의 조건별 기록이므로 참가자 모집단에 대한 보장으로 해석하지 않는다. 탐색 중 다수 조건에서 최솟값을 선택한 효과도 포함된다.</p>
<p>내부 6개 블록을 하나씩 빼고 규칙을 다시 고르는 검사에서는 3개 블록에서 개선, 3개에서 악화였다. 이는 같은 탐색 세션 안에서도 조건 선택이 안정적이지 않았다는 보조 결과다. 외부 검증을 대신하지 않는다.</p>''')
sections.append(table(['평균 변화(m)','180회 전체','검증 120회만'],[
 ['수직속도 최고점',f"{p['all_sessions']['delta']:+.3f} [{p['all_sessions']['ci'][0]:+.3f}, {p['all_sessions']['ci'][1]:+.3f}]",f"{p['validation_only']['delta']:+.3f} [{p['validation_only']['ci'][0]:+.3f}, {p['validation_only']['ci'][1]:+.3f}]"],
 ['그다음 샘플',f"{p['next_sample_all']['delta']:+.3f} [{p['next_sample_all']['ci'][0]:+.3f}, {p['next_sample_all']['ci'][1]:+.3f}]",f"{p['next_sample_validation']['delta']:+.3f} [{p['next_sample_validation']['ci'][0]:+.3f}, {p['next_sample_validation']['ci'][1]:+.3f}]"],]))
sections.append(f'''<p>총 {checks['records']:,}개 조건-시도 기록을 만들었고, 같은 샘플·성분 조합의 결과를 재사용해 실제 독립 Rigidbody 시뮬레이션은 {checks['native_simulations']:,}회였다. 화면 캡처를 위한 재현 계산은 이 횟수에 포함하지 않는다. 미래 샘플 사용 0건, Python으로 독립 재선택한 샘플 불일치 0건, 독립 XZ 거리 차이 최대 {checks['max_independent_error_difference_m']:.2g}m, 속도 재구성 차이 최대 {checks['max_independent_velocity_difference_mps']:.2g}m/s였다.</p>
<p>기존 -110ms 상하각 실험을 세 세션에서 다시 실행한 값은 앞선 연구 결과와 모두 일치했다. 원본 CSV/metadata 561개 해시는 보존됐고 프로젝트의 C#·Scene 파일 변경도 없었다. B는 빈 State 생성 상태를 유지했다. Unity Runtime/Editor 컴파일, Play Mode, 두 Scene의 프레임워크·물리 대응 검사를 통과했다.</p>
<p>전체 기록 중 25건은 계산 불가 또는 Impact 미기록이다. 검증 2 Attempt 019에서 최고점-100ms 요청이 해당 Held History보다 앞선 경우 9건(7개 조합+범위 진단 2개), 검증 2 Attempt 004에서 속력 교체 시 Impact가 없었던 경우 16건이다. 이 Attempt 004는 과거 10개 묶음의 004와 다른 기록이다. 여기의 Controller calc_v 최고 속력은 약 53m/s였다. 값을 고치거나 Attempt를 삭제하지 않았고, 해당 조건은 N/A와 유효 n을 남겼다. 주 후보와 다음 샘플 상하각 조건은 각 세션 60/60이다.</p>
<p>기록 Release State를 재발사한 착지점과 원본 착지점은 세션별 평균 약 0.028/0.065/0.059m, 최대 약 0.065/1.040/1.269m 차이가 난다. 일부 큰 재현 차이가 있고 과거 Capture의 모든 물리 설정을 확정할 자료도 부족하다. 기존 얇은 바닥의 Impact 추정과 원본 기록의 특성은 유지했다. 실제 XR·사용자 입력 감각·Player 빌드는 이번 검증 범위가 아니다. 시작 시 기존 SearchDatabase 예외와 XR runtime unavailable 진단은 별도 기록됐다.</p>''')
sections.append('''<h2>실제 Game View 캡처</h2><p>아래는 복제 Unity의 실제 Play Mode 화면이다. 각 캡처에서 선택한 Attempt의 후보 오차가 저장된 실험값과 0.0001m 이내인지 검사했다. 개선·악화 사례를 함께 선택했으며, 캡처 사례는 전체 평균을 대표하는 표본으로 사용하지 않는다.</p>
<p>화면의 시점 입력은 전체 목록에 공통 적용된다. 아래 캡처의 오른쪽 선택 Attempt만 해당 특징 규칙의 결과와 맞춘 것이다. 옆의 다른 Attempt 변화 열이나 ‘전체’ 표시를 특징별 일괄 결과로 읽지 않는다. 특징 규칙을 전체 Attempt에 각각 적용한 결과는 연구 JSONL/요약표에 있다.</p>''')
capturetable=[]
for k,(item,r) in enumerate(zip(plan['items'],records)):
    label=labels[SESSIONS.index(item['session'])];caption=f"{label} Attempt {item['index']:03d} · {html.escape(item['rule'])} · 선택 {r['selectedMs']:.3f}ms · {r['baseline']:.3f} → {r['error']:.3f}m"
    sections.append(figure(item['file'],caption))
    if k in [0,4,6,8,9,10]:sections.append(figure(f'case_history_{k}.png','같은 Attempt의 실제 Controller History. 점선은 선택 시점, 녹색 점선은 속력 최고점이다.'))
    capturetable.append([label,f"{item['index']:03d}",html.escape(item['rule']),f"{r['selectedMs']+.05:.3f}",f"{r['baseline']:.3f}",f"{r['error']:.3f}"])
sections.append('''<h2>직접 따라 하는 뷰포트 관찰</h2><ol>
<li>ThrowEvaluation에서 Play를 누르고 CSV Load에 세션 폴더 전체 경로를 입력한다. 대응 Reference가 연결됐는지 확인한다.</li>
<li>State Analysis → 시점 분석으로 들어간다. 발사 위치는 실제 Release, 속력·좌우 고정은 ON, 상하 고정은 OFF로 둔다.</li>
<li>아래 표의 Attempt를 선택한다. 먼저 0ms를 적용해 기록 Baseline과 후보가 같은지 확인한다.</li>
<li>아래 ‘입력 ms’를 넣고 적용한다. 표는 해당 샘플을 안정적으로 선택하도록 실제 샘플 시각보다 0.05ms 뒤를 입력하게 했다. 한 샘플 뒤 조건도 원래 실제 Release 이전 샘플만 사용한다.</li>
<li>오른쪽은 ‘선택’으로 두고 Baseline·후보 착지와 상하각 변화를 비교한다. 우클릭 회전, 우클릭+WASD 이동, Q/E 높이, Shift 가속으로 관찰할 수 있다.</li>
<li>검증 2 Attempt 007의 최고점/다음 샘플, Attempt 050의 최고점/다음 샘플을 비교한다. 하나는 개선하지만 다른 하나는 악화한다.</li>
<li>다른 Attempt로 넘어갈 때에는 manual_observation.csv의 해당 행 시각을 새로 입력한다. 같은 입력 ms를 유지하면 그 Attempt의 특징 시점과는 다를 수 있다.</li>
<li>observed_error_m와 note에 직접 확인한 값을 기록한다. 0.001m 이상 다르면 세션·Attempt·고정 옵션·입력 ms·Reference 대응부터 확인한다.</li></ol>''')
sections.append(table(['세션','Attempt','조건','입력 ms','Baseline (m)','후보 (m)'],capturetable))
sections.append('''<p>전체 180회의 시각과 관찰 기록칸은 <a href="manual_observation.csv">manual_observation.csv</a>에 있다. 속력만 또는 수평방향만 확인하려면 그 성분의 고정만 해제하고 나머지를 고정한다. 해당 수치는 all_summary.csv 및 원시 JSONL의 mask=1 또는 4와 대조한다.</p>
<h2>이번 연구에서 남기는 판단</h2><ul>
<li>과거 Controller State를 통째로 쓰는 것보다 성분을 나눠 확인하는 것이 필요했다. 현재 자료에서는 상하각이 가장 유망했다.</li>
<li>최고 속력은 유용한 분석 기준이지만, 해당 시점이 착지 오차의 공통 최적점이라는 근거는 얻지 못했다.</li>
<li>상하각과 다른 성분의 결합에서 추가 이점은 확인하지 못했다.</li>
<li>수직 속도 최고점 다음 샘플의 상하각 선택은 평균 개선이 관찰된 후속 후보로 보관한다. 강한 시점 민감도와 기존 자료 재사용을 함께 명시한다.</li>
<li>이 범위에서 시점 분석을 마무리할 수 있다. B 구현 또는 새 독립 세션 검증을 시작하기 전까지 추가 임계값·예외 조건을 늘리지 않는다.</li></ul>
<h2>근거 문헌과 자료</h2><ul>
<li><a href="https://pubmed.ncbi.nlm.nih.gov/22031769/">Cohen &amp; Sternad (2012)</a>: 시점별 결과와 좋은 Release 시간 범위 분석.</li>
<li><a href="https://journals.plos.org/ploscompbiol/article?id=10.1371/journal.pcbi.1006013">Zhang 외 (2018)</a>: 손의 움직임과 시간 오차에 대한 허용 범위.</li>
<li><a href="https://pubmed.ncbi.nlm.nih.gov/36315055/">Soltani &amp; Morice (2023)</a>: VR 투척의 속력·발사각·거리 조건 관계.</li>
<li><a href="https://valvesoftware.github.io/steamvr_unity_plugin/api/Valve.VR.SteamVR_Behaviour_Pose.html">Valve 공식 Pose API</a>: 과거 최고 속력 State 선택 구현 근거. XRI 기본 스무딩과 동일한 규칙이라는 의미는 아니다.</li>
<li><a href="../PoR_20261110/REPORT.html">앞선 고정 시점 연구</a>, <a href="protocol.json">실험 계획</a>, <a href="freeze.json">탐색 후 고정 조건</a>, <a href="all_summary.csv">전체 조건 요약</a>, <a href="diagnostic_summary.csv">민감도 요약</a>, <a href="checks.json">독립 검증</a>.</li></ul>''')
css='body{font:16px/1.75 "Malgun Gothic",sans-serif;max-width:1120px;margin:36px auto;padding:0 24px;color:#22323b}h1,h2{line-height:1.35}h2{margin-top:40px}strong{color:#0d7180}.sub,figcaption{color:#586976}table{border-collapse:collapse;width:100%;font-size:13px;margin:20px 0}th,td{border:1px solid #ccd6dd;padding:8px;text-align:right}th:first-child,td:first-child{text-align:left}figure{margin:28px 0}img{max-width:100%;border:1px solid #d3dde4}figcaption{font-size:13px}code{background:#eef2f5;padding:2px 4px}a{color:#166d92}@media print{figure,table{break-inside:avoid}}'
(ROOT/'REPORT.html').write_text('<!doctype html><html lang="ko"><meta charset="utf-8"><title>History 특징 기반 시점 분석</title><style>'+css+'</style>'+''.join(sections)+'</html>',encoding='utf8')
print('REPORT COMPLETE',p)
