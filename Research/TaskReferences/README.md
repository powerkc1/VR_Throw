# 현실 투척 기록 기반 과제용 Ref

## 현재 Evaluation 배치

원 연구는 5·10·15m 거리에서 세로 타겟을 향한 오버핸드 투척을 기록했다. 대응이 확인된 380건은 각 조건이 116·135·129건이다. 공의 측정된 발사 높이와 전방·수직 속도를 유지하고, 손 기록은 Release 부근의 움직임을 확인하는 데 사용했다. [Bennett, Thomas & Wilson (2024)](https://journals.plos.org/plosone/article?id=10.1371/journal.pone.0301320) · [원본 데이터](https://osf.io/5aj3w/)

| 원 연구 조건 | 공통 과제 거리 | 바닥 Ref | 벽 Ref | 벽 원 중심 높이 |
| --- | ---: | --- | --- | ---: |
| 5m | 9.483m | [P1_attempt_000](source-conditions/floor_05_P1_attempt_000_reference_ball.csv) | [P8_attempt_003](source-conditions/wall_05_P8_attempt_003_reference_ball.csv) | 1.848m |
| 10m | 15.054m | [P1_attempt_022](source-conditions/floor_10_P1_attempt_022_reference_ball.csv) | [P4_attempt_020](source-conditions/wall_10_P4_attempt_020_reference_ball.csv) | 2.052m |
| 15m | 20.776m | [P1_attempt_050](source-conditions/floor_15_P1_attempt_050_reference_ball.csv) | [P4_attempt_054](source-conditions/wall_15_P4_attempt_054_reference_ball.csv) | 2.484m |

- 380개를 Unity 6000.3.24f1 Play Mode에서 바닥과 각 원 연구 조건에 대응하는 벽으로 각각 발사했다. 바닥 접촉 최소 거리는 약 9.45·14.53·20.78m였다. 가까운 바닥 후보 세 개를 기준으로 같은 조건에서 벽 앞면에 먼저 닿는 별도 Attempt를 골랐다. 바닥 Ref 세 개는 모두 P1의 서로 다른 기록이다.
- 발사에는 측정된 공의 상태를 사용한다. 너비 방향의 속도와 각속도는 0이고, 재구성된 손 기록은 선정된 6건 모두 발사 직전 약 50ms 동안 전방 이동을 보였다. 실제 VR 참가자의 도달 가능 거리나 난이도는 이번 검증에서 측정하지 않았다.
- 거리는 공통 시작선 `Z=0.3`에서 전방 `−Z`로 잰다. 타겟 원 반지름은 0.65m다. 최종 씬에서 여섯 CSV의 Release 상태를 각각 다시 발사하여 지정한 면의 첫 접촉점과 타겟 중심을 검증했다.

[380건 바닥·벽 첫 접촉 검사표](source-conditions/attempt_contacts.csv) · [선택한 Ref의 좌표·출처·해시](source-conditions/task_reference_manifest.json) · [380건 원본 손 기록 대조표](attempt_audit.csv)

## 이전 좌우 분리 배치

Evaluation의 왼쪽 바닥과 오른쪽 표지판에서 각각 근·중·원거리 Ref를 선정했다. 각 타겟 원 중심은 해당 Ref의 첫 접촉점에 맞췄다. 거리는 시작선 `Z=0.3`에서 전방 `−Z`로 잰다. 원의 반지름은 0.65m다.

| 과제 | 타겟 중심 거리 | 타겟 중심 높이 | 선택한 원본 Attempt |
| --- | ---: | ---: | --- |
| 바닥 근거리 | 9.483m | 바닥면 | [P1_attempt_000](distance-bands/floor_near_P1_attempt_000_reference_ball.csv) |
| 바닥 중거리 | 12.437m | 바닥면 | [P8_attempt_004](distance-bands/floor_mid_P8_attempt_004_reference_ball.csv) |
| 바닥 원거리 | 16.123m | 바닥면 | [P7_attempt_018](distance-bands/floor_far_P7_attempt_018_reference_ball.csv) |
| 표지판 근거리 | 5m | 2.185m | [P4_attempt_011](distance-bands/wall_near_P4_attempt_011_reference_ball.csv) |
| 표지판 중거리 | 10m | 2.448m | [P3_attempt_005](distance-bands/wall_mid_P3_attempt_005_reference_ball.csv) |
| 표지판 원거리 | 15m | 2.820m | [P5_attempt_036](distance-bands/wall_far_P5_attempt_036_reference_ball.csv) |

5m 바닥에 가장 가까운 실제 접촉은 약 9.45m였다. 바닥 타겟은 세 접촉 거리에 맞춰 배치했다. 표지판은 앞면의 거리 5·10·15m에서 판과 원을 함께 올렸고, 지지대는 바닥에서 판까지 닿는다.

### 손 기록과 Release 점검

- 참가자 7명의 기록 380개에서 손 CSV, 공의 단일 Release 행, Release 시각 JSON의 대응을 확인했다. 원본 관절 자료에서 재구성한 손의 시작·끝 위치와 원본 공 Release 표의 값도 대조했다. 손의 위치 범위, 이동 경로, 끝 구간 진행 방향, 최고 속력과 최고 높이 시점을 검사표에 남겼다. [Bennett, Thomas & Wilson (2024)](https://journals.plos.org/plosone/article?id=10.1371/journal.pone.0301320) · [원본 데이터](https://osf.io/5aj3w/)
- 손은 72Hz로 재구성된 시간열을 사용한다. 마지막 손 표본은 추정 Release보다 0.05~13.80ms 앞선다. 공의 카메라 Release 시각은 별도로 확인했다. 손·공의 위치가 동일한 좌표에 있다고 가정해 강제로 맞추지 않았다.
- P6의 59개는 Release 직전 손의 전방 진행이 다른 참가자들과 달랐다. 원본 관절 자료에서도 같은 양상이어서 확인 필요로 표시했다. 후보 선별에서는 지정한 면에 먼저 닿고 손 기록에 확인 필요 표시가 없는 경우를 우선했다. 선정된 6개에서 손은 전체 기록 동안 전방으로 0.95~1.34m 이동했고 최고 속력은 추정 Release보다 3.0~16.4ms 앞에 있었다.

### Unity에서 재현한 조건

- 공의 측정된 발사 높이와 전방·수직 속도를 유지했다. 좌우 위치는 해당 과제 중심선, 좌우 속도는 0으로 두었고 각속도는 관측 자료가 없어 0으로 두었다. CSV의 비행 경로와 첫 접촉점은 이 설정으로 Unity에서 얻은 값이다.
- Unity 6000.3.24f1 Play Mode에서 기존 ThrowBall로 바닥 경로와 표지판 경로를 380개씩 총 760회 발사했다. 표지판 CSV는 **세 판이 모두 켜진 상태**에서 지정한 판 앞면의 원에 먼저 닿은 경우만 선정했다. 다른 판·기둥·협탁 접촉은 명중에서 제외했다. 원 중심 오차는 바닥은 XZ, 표지판은 XY 거리다.
- 선택된 여섯 파일은 기존 23열 `BallCsvLoader.LoadReference`를 통과했다. `ThrowEvaluation` Game View의 Reference 칸에 해당 파일 경로를 입력할 수 있다. 벽 접촉의 높이는 CSV에 보존되어 있다. 현재 HUD의 Impact 마커는 바닥에 투영되고 착지 오차는 XZ 기준이므로, 벽 명중은 CSV 또는 아래 검사 자료에서 확인한다.

[380개 첫 접촉·후보 검사표](distance-bands/attempt_contacts.csv) · [이전 배치 좌표·출처·해시](distance-bands/task_reference_manifest.json) · [380개 손 기록 상세](attempt_audit.csv) · [기존 5·10·15m 고정 배치 선별](task_reference_manifest.json)
