# 작업 3-B — Reference 기반 정량 평가

## 구현 및 사용

ThrowEvaluation의 Reference CSV와 Attempt를 기존 입력란으로 로드하면 해시 대응이 검증된 데이터로 자동 평가한다. 기존 컨트롤 아래에 Baseline / Algorithm C의 RMSE, Impact Error, Release→Impact 시간, 평가 상태, 비교 구간·표본 수와 Reference 비행 시간을 표시한다. Inspector 연결이나 Scene 재생성은 필요 없다.

Reference 스위치는 정적 궤적 표시만 제어한다. OFF/ON 또는 Replay는 평가 결과를 삭제하거나 재계산하지 않는다. 데이터 로드/완료/실패/Attempt·Reference 변경 때만 결과를 갱신한다. 경로 변경/X, 로딩 실패, 해시 불일치/미확인은 이전 수치를 즉시 무효화한다. 데이터 없는 경우 N/A와 원인을 표시한다. 평가 결과 CSV나 새 출력 UI는 만들지 않았다.

### 이번 작업의 파일

- 신규 `Assets/ThrowResearch/Scripts/Evaluation/TrajectoryEvaluation.cs` 및 `.meta`: 순수 결과 평가, 결과/상태 모델. 알고리즘·History·Rigidbody 의존 없음.
- 신규 `Assets/ThrowResearch/Scripts/Evaluation/Editor/TrajectoryEvaluationChecks.cs` 및 `.meta`: 합성 계산 정확도/실제 10개 Attempt 검사. 실행 인자로 실제 Reference 경로를 받는다.
- 수정 `ThrowEvaluationManager.cs`: 입력/결과 수명주기에 평가 갱신 연결. 표시 스위치·Replay에서 계산하지 않음.
- 수정 `EvaluationGameView.cs`: 기존 컨트롤 아래 작은 읽기 전용 평가 표 추가. 버튼·자유 카메라·알림 유지.
- 수정 기존 미커밋 `Editor/ReferenceCsvChecks.cs`: Play Mode의 평가 초기화·갱신·스위치 독립성 검사 추가.
- 문서: 이 보고서, Evaluation README, GPT_Project_Sync_Latest.md 갱신.

기존 3-A 미커밋 수정은 보존했다. 이번에는 Scene, 알고리즘 C, ControllerReplayAdapter, Recorder, TestMode, Rigidbody/Collider/ProjectSettings를 수정하지 않았다.

## 계산 정의

1. 실제 release_event부터 실제 impact_event까지의 정상 완료 비행을 선택한다. Release→regrab은 제외한다. 정상 완료 비행이 여러 개면 임의 선택하지 않고 N/A(대상 선택 필요)다. Release 누락·짝이 맞지 않는 이벤트, 시간 역순, 비정상 좌표, 같은 시각의 상충 위치는 계산 불가다. 동일 시각·동일 위치의 충돌 이벤트 행은 허용한다.
2. 각 flight의 원본 `time - release.time`을 평가용 경과시간으로 사용한다. frame/fixed_time은 대응에 사용하지 않으며 원본 값은 바꾸지 않는다.
3. 정상 완료된 세 궤적이면 `T=min(Tref,Tbaseline,Tproposed)`를 두 방식에 동일 적용한다. 샘플은 `t_i=i×0.020초`, `i=0..floor(T/0.020)`이며 N은 마지막 i+1이다. 정확히 격자에 포함되지 않는 잔여 끝부분은 제외해 간격을 일정하게 유지한다. 경계 수치 허용은 격자 인덱스 1e-9 이하만 적용한다. 외삽은 하지 않는다. 최소 3표본·0.04초 미만이면 RMSE N/A다. Reference 비행은 약 1.0424344초이고 이번 10개 모두 짧은 실제 비행에 의해 구간이 줄었다.
4. 각 평가 시각을 둘러싼 CSV 위치를 선형 보간한다. Unity 로더의 float 위치를 그대로 읽고 보간/누적은 double로 계산한다. RMSE=`sqrt(sum(dx²+dy²+dz²)/N)` (m). 공 중심 위치를 비교하며 발사 위치 차이도 오차에 포함한다. 상대 위치/방향 정렬이나 시간 길이 정규화는 하지 않는다.
5. Impact Error는 별도로 실제 `impact_event`의 `impact_x,impact_z`를 사용한 XZ 거리(m)다. 마지막 공 중심·예상 바닥 교차·화면 마커 위치를 대신 쓰지 않는다. 비교 시간이 짧아 RMSE가 N/A여도 정상 Impact가 있으면 Impact Error와 비행 시간은 표시할 수 있다.
6. 004·008의 Proposed는 실제 Impact가 없으므로 RMSE/Impact Error/Release→Impact가 모두 N/A다. Baseline은 Reference와의 **개별 공통 구간**으로 평가한다. 이 수치는 정상 완료된 세 궤적 공통 비교와 섞어서 성능 순위에 쓰지 않는다. 미완료 진단 RMSE는 추가하지 않았다.

현재 물리 timestep 실제 값이 명목 0.02초보다 미세하게 작아 Proposed 0.839999668초가 표에서 0.840000초로 반올림될 수 있다. 이 경우 0.840초 격자점은 실제 비행 종료 뒤이므로 포함하지 않아 격자 끝은 0.820초가 된다. 표시 반올림을 근거로 외삽하지 않았다.

## 실제 10개 Attempt 결과

Baseline/Algorithm C 오차는 각각 Reference 대비 값이다. 표시 수치는 소수 6자리 반올림이며 실제 계산은 double이다. 시작 시각은 모두 Release 기준 0초, 간격은 0.020초다. 아래 `grid end`는 실제 평가 마지막 시각, `common end`는 가능한 비행 공통 구간 끝이다. Reference 비행 시간은 전부 1.0424344000002748초다.

|Attempt|B RMSE m|C RMSE m|B impact m|C impact m|grid end s|common end s|N|B flight s|C flight s|Status|
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---|
|001|0.625226|0.872115|1.034758|2.456380|0.820000|0.840000|42|0.968111|0.840000|Complete; three-way common|
|002|1.172303|1.259980|0.486116|1.114871|0.800000|0.820000|41|0.966866|0.820000|Complete; three-way common|
|003|0.798960|0.700438|1.647984|1.790839|0.980000|1.000000|50|1.045021|1.000000|Complete; three-way common|
|004|1.120895|N/A|0.258249|N/A|0.940000|0.944856|48|0.944856|N/A|C incomplete; B individual|
|005|0.729718|0.959067|2.003071|2.748689|0.900000|0.920000|46|0.977871|0.920000|Complete; three-way common|
|006|0.716348|0.955857|1.719672|2.306307|0.800000|0.820000|41|0.878161|0.820000|Complete; three-way common|
|007|0.768993|1.137641|2.426824|3.303015|0.840000|0.860000|43|0.922444|0.860000|Complete; three-way common|
|008|1.280430|N/A|3.172527|N/A|0.940000|0.943924|48|0.943924|N/A|C incomplete; B individual|
|009|0.924369|0.969344|0.382376|1.318853|0.840000|0.860000|43|0.955638|0.860000|Complete; three-way common|
|010|1.164799|1.162437|0.533390|0.956434|0.820000|0.840000|42|0.976680|0.840000|Complete; three-way common|


004·008: 기존 점선 및 Impact 없음 상태 유지. 그 외 8개는 정상 완료된 공통 구간으로 각각 계산했다. 특정 방식 우수성에 대한 결론이나 알고리즘 파라미터 변경은 하지 않았다.

## 월드 좌표계 근거와 제한

- BallTelemetryRecorder는 실제 Ball의 world `transform.position`을 기록하고 Floor 충돌 contact point를 Impact로 기록한다. Proposed도 같은 Ball CSV 계약과 기존 Unity 물리를 사용한다.
- Evaluation의 Ball/Plane/Cube는 TestMode에서 복사된 환경이다. 현재 Plane은 world y=0, X/Z 약 ±25m이며 두 Scene의 해당 환경과 물리 설정을 이번 작업에서 바꾸지 않았다.
- 제공된 Reference의 Release는 약 (-1.359,1.8,-0.377), Impact는 (-1.359,0,-8.39984)이며 현재 Floor 범위/높이와 모순되지 않는다. 따라서 원본 world 좌표 직접 비교가 수치적으로 가능하다.
- metadata에는 sessionId/referenceSource/referenceSha256/throwMode/outcome/timestampUtc/iteration/attempt가 있으나 Reference 생성 당시 Scene 버전·XR origin 변환·좌표 보정 기록은 없다. hash는 동일 파일이라는 근거일 뿐 공통 월드 기준 검증이 아니다. 생성자가 같은 원점/축/단위를 썼는지는 확정하지 못했다.
- 따라서 **모든 값은 원본 월드 좌표를 직접 비교한 결과**다. 확인 안 된 좌표 차이를 임의로 이동·회전·축척 조정하지 않았다. 발사 위치 차이와 최대 40ms 과거 Held pose 사용에 따른 오차도 포함한다. 연구 성능 결론 전에 생성 환경/좌표계 근거를 별도로 확인해야 한다.

## 검증

- Runtime/Editor C# 컴파일 통과.
- Unity 별도 복제 프로젝트에서 `TrajectoryEvaluationChecks.Run` 통과: 동일 궤적 0, 고정 (3,4,0)m 오프셋 RMSE 5m / XZ Impact 3m, 다른 시작 시각·샘플 간격, 선형 보간, 공통 구간 축소·균일 끝점 처리, 최소 구간, 누락·이벤트 오류·NaN·미검증·미완료 입력.
- 실제 Reference와 10개 Attempt 계산 성공. 독립 Python 구현을 이용해 10개 결과가 C# 출력과 1e-6m 이내로 일치함을 확인했다.
- Unity headless Play Mode `ReferenceCsvChecks.Run` 통과: 해시 불일치/경로 변경/Attempt 교체 후 평가 N/A 및 정상 데이터 복구, Reference 표시 스위치가 결과 객체를 재계산하지 않음, 기존 3개 궤적·실제 Release/Impact 마커·미완료 점선·Replay·카메라 유지, CSV/metadata 해시 보존.
- 코드/Scene/데이터 보호 파일의 작업 후 해시도 별도 확인했다. `git diff --check` 통과. 원본 및 기존 Proposed 파일 생성·수정·삭제·덮어쓰기 없음.
- 검증 로그: `Temp/QuantitativeWork3B/Calculation.log`, `Calculation-Report.md`, `Independent-Oracle.txt`, `PlayMode.log`. 알려진 Unity Editor SearchDatabase의 ArgumentOutOfRangeException은 기존 환경 오류로 Play Mode 로그에 남아 있다. 의도된 잘못된 CSV 테스트의 예외 알림도 있으므로 로그 전체가 무오류라고 주장하지 않는다.
- **미검증:** 실제 Game View 픽셀·작은 창/해상도에서 평가 표 가독성·마우스/키보드 수동 조작, XR 장비, Player 빌드. 이번 평가 검사는 기존 CSV를 읽으며 Algorithm C 새 실행이나 바닥 충돌 해결을 수행하지 않았다.

## 이후 Precision을 위한 데이터

현재 10개를 통제된 동일 조건 반복 실험으로 간주하지 않는다. Precision에는 같은 Reference/환경/좌표계/투척 조건을 통제한 여러 반복과 참가자·조건·반복 식별, 성공/미완료 판정, 실제 Impact 데이터가 필요하다. Live에서는 Baseline/Proposed 조건 각각을 참가자가 수행한 기록이 필요하다. 바닥 Collider 통일은 팀원 A와 별도 후속 작업이다. Precision은 이번에 구현하지 않았다.

## 평가 UI A시안 적용

평가 영역을 화면 오른쪽 기존 범례 아래의 반투명 패널로 이동했다. 기본 표는 `궤적 오차 (RMSE)`, `착지 오차 (Impact Error)`, `반복 일관성 (Precision)` 세 행이며 Precision은 현재 양쪽 N/A다. 헤더 Baseline/Proposed와 궤적 식별 색은 유지한다. 양쪽 모두 유효한 오차가 있고 표시값이 다르면 작은 값만 청록색·굵게·↓로 강조한다. 표시 소수 3자리 동률 및 N/A에는 강조하지 않는다. 이는 현재 단일 Attempt 오차 비교이며 통계적 우수성 판정이 아니다.

`▸ 평가 상세`는 기본 접힘이다. 클릭하면 평가 상태·공통 구간/표본 수·시간 간격·비행 시간·좌표계 제한·Precision N/A 이유를 펼치고, 짧은 창에서는 상세 영역을 스크롤한다. 상세 접기/펼치기는 계산이나 Replay를 다시 실행하지 않는다. 평가 패널 위에서는 자유 카메라의 우클릭 조작 시작을 차단한다. 기존 왼쪽 입력/Reference/CSV Load/Replay 및 알림은 유지한다.

구현 변경은 EvaluationGameView.cs와 기존 ReferenceCsvChecks.cs뿐이며 Scene·알고리즘·평가 계산·CSV는 바꾸지 않았다. 기존 미커밋 작업은 보존했다.


A시안 검증: Runtime/Editor C# 컴파일 및 Unity headless Play Mode 통과. 640×480/1280×720/1920×1080 패널 배치, 상세 기본 접힘·전환 시 결과 객체 유지, 작은 값/표시 동률/N/A 강조 정책, 패널의 카메라 입력 차단, 실제 10개 Attempt 기존 Replay/Reference 회귀 검사 통과. 보호 파일 66개 변경 0. 로그 `Temp/QuantitativeWork3B/Panel-A.log`. 실제 렌더링 가독성·스크롤/마우스 클릭은 수동 미검증이며 기존 SearchDatabase 환경 예외는 남아 있다.
