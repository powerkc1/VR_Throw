# VR Throw — GPT 작업 맥락 동기화

확인일: 2026-10-19 (한국 시간)
저장소: `C:/Users/mompu/Documents/GitHub/VR_Throw`
기준 branch: `feature/throw-data`
기준 commit: `cc99eb6` — `feat: correcting camera zoom or view`
확인 시 기존 작업 트리는 깨끗했다. 이 문서는 해당 시점의 코드와 대화에서 확인된 사실을 전달하는 스냅샷이며, 새 아키텍처 제안이나 구현 요청이 아니다. 이후 작업은 최신 코드·커밋과 다시 대조한다.

## 1. 협업 방식과 기준 문서

- 사용자는 GPT에서 기획·설계 방향, 결과에 대한 평가·수정을 진행하고 Codex에는 구현, 테스트, 빌드, 오류 분석, 프로젝트 파일 접근 작업을 요청하기로 했다.
- 작업 단위와 기대 결과, 필요한 제약 및 검증 범위를 Codex에 전달한다.
- Codex는 구현에 필요한 세부 연결을 기존 구조 안에서 처리한다. 데이터 부족, 요구사항 충돌, 연구 의미 또는 아키텍처 변경이 필요한 사항은 근거와 함께 보고한다.
- 이 프로젝트의 아키텍처와 기존 프롬프트는 GPT에서 논의한 내용을 바탕으로 시작했다. 프로젝트 구조를 처음부터 다시 설계할 필요는 없다.
- 저장소에서 확인되는 기준 문서는 루트의 `VR_Throw_Architecture_Handoff.md`다. 사용자가 언급한 별도 ‘최종 아키텍처.md’라는 파일명은 현재 저장소에서 확인되지 않았다. GPT에만 있는 문서와 동일하다고 단정하지 않는다.
- 구현 세부 안내는 `Assets/ThrowResearch/Scripts/Evaluation/README.md`에 있다. 일부 이전 설명이 남아 있으므로 충돌 시 아래의 최신 코드 확인 내용과 실제 구현을 확인한다.

## 2. 연구 프레임워크 — 서로 다른 두 작업

### 개발 및 알고리즘 검증: Offline Replay

보정 없는 XRI 투척에서 얻은 동일 Trial의 Controller CSV와 Baseline Ball CSV를 사용한다.

`Controller CSV → 순차 replay → Proposed 알고리즘 → Unity Ball simulation → Proposed Ball CSV`

Baseline은 Capture의 Ball CSV 자체다. 향후 Baseline / Proposed / Reference를 비교하여 동일 입력에 서로 다른 mapping을 적용한 결과를 확인한다. 이 과정은 개발·디버깅·알고리즘 튜닝용이다.

### 최종 사용자 평가: Live VR Throw

실제 참가자가 Baseline 조건과 Proposed 조건에서 각각 직접 던진다. 사용자가 각 mapping을 경험했을 때 Reference 재현의 정확도와 반복 일관성이 개선되는지 평가한다.

Offline의 동일 입력 비교 결과만으로 Live 참가자 평가가 완료되었다고 보지 않는다.

## 3. 반드시 유지할 책임과 계약

- `IThrowAlgorithm.TryDecide(ThrowMotionHistory, out ThrowDecision)` 계약을 유지한다.
- 알고리즘이 release timing과 ThrowState를 결정한다. Grab Policy는 grab과 re-arm을 담당한다.
- ThrowState는 `position / rotation / velocity / angularVelocity` 네 필드다.
- `ThrowBall`이 기존 Ball의 Rigidbody에 결정된 상태를 적용한다. 별도 물리 Projectile 시스템을 만들지 않는다.
- Baseline의 XRI smoothing/native throw를 복제하거나 Controller CSV로 다시 계산하지 않는다.
- 알고리즘에는 현재까지 입력된 제한된 Motion History만 제공한다. 전체 CSV를 미리 넘기거나 future sample을 사용하지 않는다.
- 기존 Capture Scene, ThrowController, Controller Recorder, Trial Manager, Grab Policy를 불필요하게 변경하지 않는다.
- 기존 CSV header를 임의로 바꾸지 않는다. Baseline 결과를 Proposed의 pose·속도·release 판단 입력으로 전달하지 않는다.
- 기존 Controller/HMD Debug Visualizer는 Evaluation의 핵심 의존성이 아니다.

## 4. 현재 Scene과 실제 파일 구조

Unity 버전은 `6000.3.24f1`이며 New Input System을 사용한다.

- `Assets/Scenes/TestMode.unity`: 실제 VR Capture / Runtime. 현재 저장된 ThrowController mode는 Baseline이다.
- `Assets/Scenes/Visualizer.unity`: 기존 Controller/HMD motion inspection 및 디버깅.
- `Assets/Scenes/ThrowEvaluation.unity`: Algorithm Evaluation과 Result 표시를 한 Scene에 연결한 환경.

실제 스크립트 경로:

- `Assets/ThrowResearch/Scripts/Throw/`: Input, Grab Policy, Motion History, 알고리즘 계약, ThrowController, ThrowBall 등.
- `Assets/ThrowResearch/Scripts/Throw/Test/TestBacktrackThrowAlgorithm.cs`: 파이프라인 테스트 알고리즘.
- `Assets/ThrowResearch/Scripts/TelemetryRecorder/`: Controller/Ball Recorder와 Trial Manager.
- `Assets/ThrowResearch/Scripts/Visualizer/`: 기존 Loader, 데이터 모델, Debug Visualizer.
- `Assets/ThrowResearch/Scripts/Evaluation/`: 새 Evaluation 기능.

## 5. 현재까지 작업 흐름

1. Handoff, 실제 Capture 코드·Scene·sample CSV를 조사했다.
2. Algorithm Evaluation과 결과 표시를 `ThrowEvaluation.unity`에 연결했다. 기존 계약을 유지하며 replay 지원 API를 최소한으로 추가했다.
3. Baseline Ball CSV 로딩, segment 분리, Proposed 실행·저장 경로 및 시각화 구조를 만들었다.
4. 실제 sample에는 held pose를 정확히 재현할 정보가 부족함을 확인했다. 기본 설정에서 Proposed는 실행을 차단하고, 가짜 pose나 xri_select 값을 만들지 않는다.
5. 팀원 제공 Reference CSV와 Assets.zip을 검토한 대화 이력은 있으나, Reference 자동 로딩·비교 및 팀원 Algorithm C는 현재 branch에 통합되지 않았다.
6. 한때 Controller–Ball 상대 위치·회전을 명시하는 개발용 attach 테스트 모드를 요청했지만, 사용자가 해당 작업 전체를 실행 취소하도록 요청했다. 현재 개발용 추정 attach 모드는 없다. 과거 승인만으로 구현된 것으로 취급하지 않는다.
7. 이후 카메라 3시점, 한글 안내, playback 공, 표시 필터와 마커를 순차 수정했다. 최신 동작은 아래와 같다.

## 6. Evaluation 컴포넌트와 기존 API 재사용

| 컴포넌트 | 현재 책임 |
|---|---|
| ThrowEvaluationManager | 로딩·replay·알고리즘 호출·local physics·저장·결과 재생·관찰 UI 및 카메라 조율 |
| ControllerReplayAdapter | 현재 Controller row의 motion/input 및 근거가 있는 held Ball pose를 기존 Motion History에 공급 |
| BallCsvLoader | 현재 Ball CSV schema 로딩 |
| BallTrajectoryData / BallFlightSegment | sample·release·regrab·impact 구간 데이터 보관 |
| BallTrajectoryVisualizer | 결과 선·마커와 playback 전용 공 표시 |
| ThrowEvaluationSceneBuilder | TestMode의 Ball·Cube·Plane·light를 복사해 Evaluation Scene 구성 |
| ThrowEvaluationPlayModeChecks | 합성 입력 기반 Play Mode 검사 |

기존 파일에는 `ThrowMotionHistory.BeginReplay / AppendReplaySample`, `ThrowBall.ExecuteReplayThrow`, `BallTelemetryRecorder` replay lifecycle·clock·sample API, `CsvThrowLoader.LoadPath`가 추가되어 있다.

## 7. 실제 CSV 계약과 sample 상태

Controller CSV는 실제 header 기준 42열이다. 과거 대화에서 43열로 언급된 적이 있다면 이 확인 결과로 정정한다.

```csv
time,frame,sample_interval,sample_hz,world_px,world_py,world_pz,world_rx,world_ry,world_rz,world_rw,head_px,head_py,head_pz,head_rx,head_ry,head_rz,head_rw,local_px,local_py,local_pz,local_rx,local_ry,local_rz,local_rw,runtime_vx,runtime_vy,runtime_vz,runtime_avx,runtime_avy,runtime_avz,calc_vx,calc_vy,calc_vz,calc_avx,calc_avy,calc_avz,grip,trigger,xri_select,is_tracked,tracking_state
```

Ball CSV는 23열이다. Handoff의 예시 `held`와 달리 실제 이름은 `is_held`이며, 실제 구현에는 `release_event`도 있다. 문서 예시에 맞추려고 이를 변경하지 않는다.

```csv
time,fixed_time,frame,sample_interval,px,py,pz,rx,ry,rz,rw,vx,vy,vz,avx,avy,avz,is_held,release_event,impact_event,impact_x,impact_y,impact_z
```

- 기본 sample: `Assets/ThrowResearch/ThrowData/Test/20261005_215221_908_trial_001_controller.csv` 및 같은 ID의 `_ball.csv`.
- Controller 672행, Ball 375행. Controller의 xri_select는 모두 0이다. 현재 TestMode의 Controller Recorder interactor가 비어 있는 상태도 확인된다. 가짜 값으로 보정하지 않았다.
- Ball에는 release 약 21.63784초 → regrab, release 약 25.06615초 → impact 약 25.73608초의 두 비행 구간이 있다.
- 두 구간을 데이터에는 보존한다. 최신 화면은 실제 release_event로 시작하고 impact로 끝난 구간만 그리므로 sample에서는 궤적 1개·release 마커 1개·impact 마커 1개를 표시한다.
- Controller는 LateUpdate, Ball은 FixedUpdate와 충돌 callback에서 기록한다. 두 CSV의 time은 같은 실행의 realtime 초 단위다. 단위가 다른 것이 아니라 sampling 주기와 실제 row 시각이 다르다. Ball의 fixed_time은 별도의 물리 시계다.
- Handoff의 ‘처음 held=0부터 전체를 하나의 비행’이라는 예시는 현재 regrab sample 처리에 그대로 적용하지 않는다.

## 8. Proposed — 연결되어 있으나 기본 sample로는 아직 실행 불가

`Controller row → ControllerReplayAdapter.Feed → ThrowMotionHistory.AppendReplaySample → IThrowAlgorithm.TryDecide → ThrowDecision.Override → ThrowBall.ExecuteReplayThrow → Rigidbody Physics → BallTelemetryRecorder`

- Controller timestamp를 순서대로 한 행씩 처리하고 그때마다 알고리즘을 호출한다. 현재 History window는 0.35초다.
- 기본 알고리즘은 기존 `TestBacktrackThrowAlgorithm`이다. grip과 trigger가 모두 0.2 이하이면 현재 row에서 결정하고, 약 0.05초 전과 가장 가까운 과거 history sample의 Ball pose 및 hand velocity/angular velocity로 ThrowState를 만든다. 실제 연구 알고리즘이 아니다.
- 과거 pose를 선택하더라도 시뮬레이션 시작 시각은 현재 decision timestamp다. 과거 시각으로 세계 전체를 되돌리는 방식이 아니다.
- Inspector의 heldStartTime은 실제 Controller timestamp를 명시해야 하며 현재 기본값은 -1이다.
- Controller CSV만으로는 Capture의 실제 interactor attach·Ball held pose를 정확히 알 수 없다. handPosition을 Ball position으로 대체하지 않는다.
- 현재 adapter의 두 옵션은 정확한 Controller 시각별 별도 held-pose CSV(`time,px,py,pz,rx,ry,rz,rw`) 또는 독립적으로 검증된 고정 Controller–Ball 상대 pose다. 기본 Scene에는 이를 충족할 입력·검증 설정이 없다.
- 속도 입력은 CalculatedWorld가 기본이며 RuntimeAsRecorded 옵션도 있다. 임의 fallback이나 확인되지 않은 좌표 변환은 하지 않는다.
- 출력은 기존 Ball schema의 `<trial_id>_proposed_ball.csv`다. Evaluation Manager는 같은 출력 파일이 있으면 실행을 거부해 덮어쓰기를 방지한다.

## 9. Physics와 환경

- Evaluation은 Capture의 Ball, Rigidbody·Collider·material·layer, Cube, Plane을 복사한다. 빨간 Cube는 초기 공의 받침대이며 물리 충돌 환경의 일부다. 사용자는 Cube/Plane을 유지하기로 했다.
- Ball과 복사한 환경을 local Physics Scene으로 옮겨 `PhysicsScene.Simulate(0.02)`로 계산한다. 기본 중력 `(0,-9.81,0)`, Time Scale 1이다.
- Playback은 physics를 다시 계산하는 것이 아니라 기록 결과를 표시한다.
- 첫 Proposed flight sample은 ThrowState를 Rigidbody에 적용한 후 기록한다. timeout은 가짜 impact 없이 종료한다.
- 같은 설정을 복사했다는 사실이 Capture의 fixed-step phase나 native smoothing까지 동일하게 재현했다는 검증은 아니다.
- 표시용 공·마커에는 활성 Collider나 Rigidbody가 없으며 물리 결과에 영향을 주지 않는다.

## 10. 최신 UI·카메라·결과 표시

- 상단 기존 네 버튼: Load Baseline / Run Proposed / Playback Results / Show All. 버튼 이름은 유지하고 설명·상태·오류 안내는 한글이다.
- 하단 얇은 바: 측면 / 대각선 위 / 사용자 시점의 세 버튼. 기존 네 버튼을 아래로 이동하지 않는다.
- 측면은 반대쪽 측면으로 옮긴 뒤 수평 8도·높이 3도의 약한 사선을 적용한 직교 카메라다.
- 대각선은 기존 방향을 유지하며 가까이, 화면 오른쪽으로 조금 이동한 원근 카메라다.
- 측면·대각선은 관찰 viewport 위에서 마우스 휠로 확대·축소하고 시점별 줌을 유지한다. 기본 정규화 휠 입력을 다시 120으로 나누던 문제를 수정했고, 줌 계수는 0.3이다. Windows 원시 입력 설정일 때만 120으로 나눈다.
- 사용자 시점은 첫 Controller sample의 HMD 위치를 사용한 고정 관찰 시점이다. 실제 HMD 동작 재생이 아니다. 기본 FOV 90도, 자동 보정 최대 110도, 기본 추가 아래보기 12도다.
- 사용자 시점의 ‘수평’은 좌우 방향 자동 조준이 아니라 roll 제거다. HMD의 좌우 기울기를 제거해 카메라 오른쪽 축을 바닥과 수평으로 만들고 기록 heading은 유지한다. 사용자 시점에는 휠 줌을 적용하지 않는다.
- Baseline 청록색, Proposed 주황색, Reference 표시 슬롯은 초록색이다.
- release 구는 같은 계열의 어두운 색이다. impact는 Ball과 같은 크기·원래 궤적 색의 구를 바닥에 절반 묻힌 형태다. collision contact offset 때문에 표시 중심만 Floor 평면에 투영하며 CSV impact 좌표는 바꾸지 않는다.
- 움직이는 공은 Playback Results에서만 표시한다. held pose는 Ball CSV의 world 좌표를 따르며 초기 미보유 상태에는 숨긴다. impact 때 움직이는 공을 숨기고 반 구만 남긴다.
- 실제 시뮬레이션 Ball의 Renderer는 Proposed 계산 중에도 숨긴다. 물리 계산은 유지한다. README의 과거 ‘계산 중 Renderer 표시’ 문장보다 현재 코드가 우선한다.
- release→regrab 또는 impact 없는 불완전 비행에는 선과 release 마커를 표시하지 않는다. Playback 공의 held/flight 이동 데이터 자체를 삭제하는 것은 아니다.

## 11. Reference와 평가 — 존재/제공 예정과 통합 완료를 구분

- 사용자는 팀원으로부터 실제 사용할 Reference CSV와 초기 연구 알고리즘을 제공받았다고 밝혔다.
- Reference는 임의 사람 투척 기록이 아니라, 실제 overhand throw에서 가능한 초기 state를 설정하고 벡터로 발사해 만든 궤적이다. 향후 CSV로 제공된다는 전제를 유지한다.
- 이전에 제공된 외부 파일명: `20261009_210618_398_a50dec75e14540ed936c470992686a2c_reference_ball.csv`, `Assets.zip`.
- 현재 저장소에는 팀원 Algorithm C나 해당 Reference CSV가 통합되어 있지 않다. 외부 첨부의 과거 검토와 현재 branch 구현을 혼동하지 않는다.
- `BallTrajectoryData`와 `ThrowEvaluationManager.SetReference` 확장 지점은 있다. Reference 파일 선택·자동 로딩·시간 정렬·평가 화면이 완성된 상태는 아니다.
- RMSE, Impact Error, 반복 Trial dispersion/Precision 계산은 아직 구현되지 않았다. Reference가 없어서 실행만 막힌 완성 기능으로 설명하지 않는다.

## 12. 검증 상태와 남아 있는 사실

- 과거 합성 입력 기반 데이터 계약·local physics·Floor 충돌·CSV round-trip 검사 이력이 있다. README에 과거 PASS가 기록되어 있다.
- 최신 카메라·줌·표시 변경은 Unity 번들 C# 컴파일러와 프로젝트 참조로 Runtime 및 Editor 컴파일을 통과했다고 직전 작업에서 보고했다.
- Play Mode 검사 코드에는 줌, 사용자 시점 줌 무시·수평, 완료 구간 필터, marker 크기·색, playback 공 표시 검사도 추가되어 있다. 최신 변경에 대한 해당 검사 전체 실행과 실제 Game 렌더링·휠 동작 확인은 완료했다고 주장하지 않는다.
- 실제 sample의 Proposed end-to-end 결과, held pose의 Capture 동등성, Quest의 실제 XR 조작, 최신 대상 기기 빌드 및 연구 성능 개선은 검증 완료 상태가 아니다.
- 이 동기화 문서를 작성하면서는 코드·Scene·CSV header·저장 경로 관련 설정을 읽었다. 코드를 수정하거나 테스트·빌드를 새로 실행하지 않았다.

## 13. GPT가 다음 작업을 요청할 때 유지할 상태

현재 완료된 환경은 ‘Baseline 로딩·결과 재생·카메라·시각화 + 근거 있는 입력을 요구하는 Proposed 실행 기반’이다. 기본 sample에서 Proposed 연구 결과가 이미 생성되었다고 가정하지 않는다. 취소된 개발용 attach 모드, 미통합 Algorithm C, 미구현 Reference 평가를 완료 항목으로 포함하지 않는다.

다음 구현 요청은 목표 동작, 이번 범위와 제외 범위, 유지할 계약, 완료 확인 조건을 기능 단위로 명시한다. Codex의 변경·검증 보고를 받은 뒤 이 스냅샷도 최신화한다.

---

## 14. 추가 동기화 — Remote main 병합 및 알고리즘 현황 (2026-10-19)

이하 내용은 기존 1~13절을 수정하지 않고 추가한 최신 상태다. 기존 문장의 ‘Algorithm C 미통합’은 병합 전 상태를 설명한다. 현재 상태를 판단할 때는 이 추가 내용을 우선한다.

### 14.1 팀 구분과 실제 병합

- 사용자가 정한 팀 호칭: A는 TestMode 및 실험환경 개발 담당, B는 아키텍처 및 문헌 조사 담당이다. 사용자까지 총 3명이다.
- 최신 Remote main을 fetch하여 검사한 뒤 현재 `feature/throw-data` branch에 병합했다.
- 병합한 main commit: `59861d41c18e9841e7b8513a30416de465f29354` (`Merge pull request #1 from powerkc1/feature/proposedAlgorithm`).
- 실제 merge commit: `475195830c4bcca0aa1dc0285c6f1d39acc8107c`.
- 텍스트 충돌 없이 병합되었다. 로컬의 카메라·휠·마커·playback 수정도 보존되었다.
- Remote로 push하지 않았다. 기존에 있던 이 동기화 문서에는 아래 내용을 추가하는 작업만 수행했다.

### 14.2 Algorithm C — 파일은 들어왔고 Scene에는 연결하지 않음

다음 파일과 각각의 .meta가 `Assets/ThrowResearch/Scripts/Throw/`에 추가되었다.

- `ProposedCThrowAlgorithm.cs`
- `CThrowReleaseDetector.cs`
- `CThrowMotionDetector.cs`
- `CThrowVelocityEstimator.cs`
- `IThrowHistoryRequirement.cs`

사용자의 요청은 ‘파일을 프로젝트에 병합하되 현재 TestMode와 ThrowEvaluation에는 활성화하지 않는다’이다. 이번 작업에서 해당 컴포넌트를 Scene에 추가하거나 알고리즘 참조를 바꾸지 않았다.

| Scene | 병합 후 현재 설정 |
|---|---|
| `Assets/Scenes/TestMode.unity` | ThrowController는 Baseline mode. Baseline 알고리즘은 XriBaselineThrowAlgorithm, 기존 Proposed 슬롯은 TestBacktrackThrowAlgorithm 그대로 유지 |
| `Assets/Scenes/ThrowEvaluation.unity` | Proposed Algorithm 슬롯은 TestBacktrackThrowAlgorithm 그대로 유지. Algorithm C 미연결 |

두 Scene의 파일 해시가 병합 전후 완전히 동일함을 확인했다. Algorithm C 스크립트 파일의 존재만으로 실행 알고리즘이 바뀌지는 않는다. Scene Builder도 여전히 TestBacktrackThrowAlgorithm을 배치한다.

main 병합은 새 파일 5개만 추가한 것은 아니다. 관련 공용 코드인 ThrowBall, ThrowController, ThrowDecision, ThrowMotionHistory 변경도 포함된다. Cancel 결정·복귀 처리, 요구 History 길이·pin 지원이 들어왔지만, 기존 Scene의 mode와 알고리즘 참조는 유지했다. IThrowAlgorithm과 ThrowState 네 필드는 그대로이며, ThrowDecision의 execution type에는 Cancel이 추가되었다.

Scene 변경은 없지만 `Assets/XR/Settings/OpenXR Package Settings.asset`의 Metro 타깃 설정 추가는 병합에 포함된다. ‘Scene을 변경하지 않음’과 ‘프로젝트의 모든 설정 파일이 동일함’을 혼동하지 않는다.

### 14.3 ThrowEvaluation의 알고리즘 최신화는 아직 별도 구현 대상

현재 상태는 ‘최신 알고리즘 소스를 로컬 프로젝트에 확보했지만 Evaluation 실행 알고리즘은 교체하지 않은 상태’다. 향후 Algorithm C를 연결하려면 다음 기술적 미연결 사항을 먼저 다뤄야 한다. 이번 병합에서는 수정하지 않았다.

1. Algorithm C는 `Time.frameCount`로 기본 3 post-release Update frame을 기다린다. Evaluation은 한 Unity frame 안에 여러 Controller CSV sample을 처리할 수 있어, 현재 그대로 연결하면 CSV 진행과 실제 Unity frame 진행이 일치하지 않는다. replay 속도·Editor framerate에 따라 판단 시점이 달라질 수 있다.
2. Algorithm C의 계산 실패는 `ThrowDecision.Cancel()`이다. Live ThrowController는 이를 처리하지만 Evaluation Manager는 true 결과를 바로 ExecuteReplayThrow에 넘긴다. 해당 API는 OverrideState만 허용하므로 Cancel이 들어오면 오류 종료한다.
3. Algorithm C의 기본 RequiredHistorySeconds는 약 0.45초다. Live ThrowController에는 EnsureMinimumHistorySeconds 호출이 있지만 Evaluation Manager에는 없어 기본 0.35초가 유지된다. pin 이전의 필요한 sample이 이미 제거될 수 있다.
4. 기존 Controller CSV의 held Ball pose 증거 부족, heldStartTime=-1, 정확한 attach 관계 미확정은 알고리즘 파일 병합으로 해결되지 않는다. 기본 sample의 Proposed 실행은 계속 검증에서 차단된다.

Algorithm C가 요구하는 계산 후 관찰 구간을 기존 TestBacktrack 방식과 같다고 가정하지 않는다. 현재 단계에서 Algorithm C가 실제 CSV로 성공적으로 replay되거나 연구 결과를 생성했다고 설명하지 않는다.

## 15. 추가 동기화 — 현재 CSV 파일 위치와 저장·로딩 경로

### 15.1 Capture 저장 위치와 Evaluation 입력 위치는 서로 다름

현재 branch의 TestMode 녹화 결과는 두 Recorder가 `Application.persistentDataPath/ThrowTelemetry`에 저장한다. Windows Editor의 현재 Company/Product 설정 기준 위치는 다음이다.

```text
C:/Users/mompu/AppData/LocalLow/DefaultCompany/VR_Throw/ThrowTelemetry/
```

Quest 실행 결과는 PC 폴더가 아니라 기기 내부의 앱 persistentDataPath에 저장된다. 이번 main 병합에는 Recorder 저장 위치 변경이 포함되지 않았다.

현재 ThrowEvaluation의 기본 입력은 다음 두 경로다. 클래스 기본값과 Scene의 직렬화된 Inspector 값이 모두 이 sample을 가리킨다.

```text
Assets/ThrowResearch/ThrowData/Test/20261005_215221_908_trial_001_controller.csv
Assets/ThrowResearch/ThrowData/Test/20261005_215221_908_trial_001_ball.csv
```

이 두 파일은 `3bb4f71` (2026-10-05, ‘버그 수정 및 CSV 추가’) commit에서 프로젝트에 추가되었다. 그 당시 Recorder도 persistentDataPath/ThrowTelemetry를 사용했다. 따라서 Assets 경로는 Capture 자동 저장 위치가 바뀌어서 남은 폴더라는 근거가 없으며, 저장소에 포함된 테스트 입력이다. 실제로 누가 어떤 복사 절차로 옮겼는지는 Git만으로 증명할 수 없다.

새 Trial을 Capture해도 Assets/Test에 자동 복사하거나 Evaluation 입력을 자동 교체하지 않는다. 현재 Manager의 Controller Csv Path와 Baseline Csv Path에는 동일 Trial의 절대 파일 경로도 지정할 수 있으므로, 새 데이터를 읽기 위해 Capture 저장 위치부터 변경해야 하는 것은 아니다. 파일 선택/자동 탐색 기능과 팀의 저장 정책 통일은 아직 별도 작업이다.

### 15.2 발견된 DevelopmentAttach 결과 — 현재의 정상 연구 결과로 취급하지 않음

확인 당시 ThrowTelemetry 바로 아래에는 CSV가 없고, 다음 하위 파일 하나가 남아 있었다.

```text
C:/Users/mompu/AppData/LocalLow/DefaultCompany/VR_Throw/ThrowTelemetry/DevelopmentAttach/20261005_215221_908_trial_001_proposed_ball.csv
```

- 마지막 수정: 2026-10-10 20:31:56. 806행, release 1개, impact 없음.
- 파일명의 20261005는 입력 Trial ID이며, 해당 출력 파일 생성일을 의미하지 않는다.
- release 시각은 21.632020103854984초이며, 약 50ms 전 sample(21.578586403854843초)의 위치와 calc velocity가 발사 상태에 일치했다. 해당 위치는 Controller 위치와 같았다.
- 대화 이력과 이 수치로 보아 취소했던 개발용 attach / TestBacktrack 테스트 산출물로 판단된다. CSV 자체에는 알고리즘 ID/버전이나 생성 당시 설정이 없어 파일만으로 생성 경로를 완전히 증명할 수는 없다.
- 코드 변경 취소는 저장소 밖의 기존 CSV를 자동 삭제하지 않는다. 현재 코드에는 DevelopmentAttach 출력 폴더를 지정하는 실행 경로가 없다.
- 검증된 실제 held Ball pose를 사용한 Proposed 연구 결과, Algorithm C 결과, Baseline 또는 Reference로 취급하지 않는다. 이번 작업에서 이 파일을 이동·삭제하거나 덮어쓰지 않았다.

### 15.3 저장 동작 및 다른 branch와의 구분

- Capture: `<trial_id>_controller.csv`와 `<trial_id>_ball.csv`. Trial별 날짜·시각·번호로 보통 새 파일을 만든다. 현재 Recorder는 File.WriteAllText를 사용하므로 완전히 같은 이름이면 덮어쓴다.
- Evaluation: 기본 출력은 같은 persistentDataPath/ThrowTelemetry의 `<trial_id>_proposed_ball.csv`. Manager가 기존 파일 존재를 검사해 실행을 거부한다.
- 로컬 Git에 보이는 별도 `origin/feature/Experiment-Sequence`에는 `ThrowCsvStorage`로 `Trials/<trial_id>`와 `Reference/<reference_id>`를 나누는 코드가 있다. 이번에 병합한 origin/main에는 해당 변경이 포함되지 않았다. 다른 branch의 저장 정책이 현재 작업 공간에 이미 반영됐다고 가정하지 않는다.

## 16. 이번 병합의 검증 범위

- Git 가상 병합과 실제 병합 모두 충돌이 없었다. 실제 병합 tree는 사전 검사 tree와 동일하다.
- 새 파일 5개를 포함한 병합 결과의 Runtime / Editor C# 컴파일이 사전 검사에서 통과했고, 이번 실제 작업 공간에서도 다시 컴파일하여 둘 다 exit 0으로 통과했다.
- TestMode·ThrowEvaluation Scene의 파일 해시가 병합 전후 동일하다. 신규 알고리즘의 Scene 참조가 없고 기존 참조가 유지됨을 확인했다.
- 실제 Unity import·Play Mode·VR 기기·APK 빌드·Algorithm C end-to-end replay는 이번 병합에서 검증한 항목이 아니다. 파일/설정 검사와 컴파일 통과만으로 이를 완료했다고 주장하지 않는다.
