# Evaluation Game View 통합 UI 및 자유 카메라

2026-10-25. 사용자 스케치의 6개 작업 단위를 구현했다. Handoff의 알고리즘/데이터 책임과 기존 물리 환경은 유지한다. Reference CSV 로딩 및 정량 평가는 작업 3의 범위로 남겨 둔다.

## 실행 방법

1. `Assets/Scenes/ThrowEvaluation.unity`를 열고 Play Mode를 시작한다. **Game 뷰**를 클릭한다. 기본 상태는 CSV 경로 입력 대기다.
2. 좌측 위에 실제 Attempt **폴더** 경로를 붙여 넣는다. CSV 파일 하나의 경로가 아니다. 폴더에 기존 Controller/Ball CSV 두 개와 `trial_metadata.json`이 있어야 한다. 절대 경로 또는 `Application.persistentDataPath/ThrowTelemetry` 기준 상대 경로를 지원한다. 경로 양끝 큰따옴표도 허용한다.
3. **Load**는 검증 후 해당 Proposed 결과가 없으면 Controller 순차 Replay, Algorithm C, 기존 Rigidbody 물리 계산과 CSV 저장까지 실행한다. 처리 중 Load/Playback/Show All은 비활성화한다. 이미 결과가 있으면 **덮어쓰기나 재계산 없이 기존 Proposed CSV를 불러온다**. 파일이 손상됐으면 오류를 표시하고 해당 파일은 그대로 보존한다.
4. **Playback Results**는 Baseline과 Proposed의 기록된 공·궤적을 동적으로 재생한다. **Show All**은 움직이는 공을 숨기고 전체 기록 궤적을 표시한다. Load 자체는 동적 결과 재생을 자동 시작하지 않는다.
5. **Reference OFF**는 작업 3 연결을 위한 표시 버튼이다. 현재 실제 Reference 로더가 없으므로 비활성 상태다. 임의 Reference나 평가값은 생성하지 않는다.

기존 `Load Baseline`/`Run Proposed` Context Menu API는 진단/회귀 검사를 위해 남겨 두었다. Game 뷰 조작부는 새 Load/Playback/Show All/Reference 구성이다.

## 화면 및 카메라

- 좌측 상단: Load와 경로 입력란, Playback Results, Show All, Reference OFF.
- 우측 상단: 색상 구·짧은 선과 Baseline/Proposed 이름. **Baseline 초록, Proposed 주황**이다. 좁은 Game 뷰에서는 범례를 조작부 바로 아래로 내려 겹침을 피한다.
- 중앙 3D: Camera viewport는 전체 Game 뷰를 사용한다. 기존의 큰 상단/하단 UI 배경판과 하단 시점 버튼은 제거했다.
- 하단: 최근 3개의 메시지만 텍스트와 얇은 그림자로 표시한다. 정보=밝은 중립색, 성공=민트, 경고=노랑, 오류=빨강이며 알림/경고/오류 접두어와 번호도 붙인다. 배경 박스는 없다. 메시지 내부 보관은 32개로 제한한다. 기존 Unity Console은 계속 유지하며 Editor/OpenXR 내부 로그 전체를 복사하지 않는다.
- 우클릭 드래그: 회전. 우클릭을 누른 동안 WASD: 이동, Q/E: world 수직 하강/상승, Shift: 빠르게. 우클릭 해제/Esc/포커스 상실 시 커서를 복구한다. 경로 입력 중에는 이동하지 않고 UI 위에서 우클릭해도 카메라를 잡지 않는다. 입력란 밖을 우클릭하면 입력 포커스를 해제하고 카메라 조작으로 전환한다.
- 초기 관찰은 대각선 원근 구도다. 자유 조작 뒤에는 데이터 갱신이나 화면 비율 변경이 사용자의 카메라를 되돌리지 않는다. 기존 Inspector의 Frame Incomplete Trajectory 변경과 진단용 SetViewMode 호출은 명시적인 구도 재설정으로 취급한다. 카메라 동작은 알고리즘 입력이나 물리에 전달되지 않는다.

정상 완료 실선·어두운 release 구·impact 반 구, 미완료 Proposed 점선과 impact 마커 없음, Playback에서만 움직이는 공 표시 규칙을 유지한다. 004·008의 실제 Floor impact 미검출을 가짜 마커로 보정하지 않는다.

## 변경 파일

| 파일 | 변경 이유 |
|---|---|
| `Assets/ThrowResearch/Scripts/Evaluation/EvaluationGameView.cs` 및 `.meta` | 신규 Game 뷰 UI, 경로 입력, 색상 범례, 메시지 표시와 UI 입력 차단. 실행 로직은 Manager에 위임한다. |
| `Assets/ThrowResearch/Scripts/Evaluation/EvaluationFreeCamera.cs` 및 `.meta` | 신규 표시 전용 자유 카메라. 커서 복구, 입력 차단, pitch 제한과 수동 시점 유지. |
| `Assets/ThrowResearch/Scripts/Evaluation/ThrowEvaluationManager.cs` | 기존 OnGUI 제거, UI/카메라 자동 연결, Load 통합 흐름과 기존 결과 재사용, 단계별 알림, 향후 Reference 표시 On/Off. 기존 실행 경로와 실제 Throw 계약은 유지한다. |
| `Assets/ThrowResearch/Scripts/Evaluation/BallTrajectoryVisualizer.cs` | Baseline 기본색을 초록으로, Reference 예약 기본색을 구분되는 파랑으로 변경. 궤적/마커 동작은 변경하지 않는다. |
| `Assets/Scenes/ThrowEvaluation.unity` | Baseline/Reference 표시 색상 및 기본 자동 로딩 해제만 반영. 물리 오브젝트와 설정은 변경하지 않는다. |
| `Assets/ThrowResearch/Scripts/Evaluation/Editor/ThrowEvaluationSceneBuilder.cs` | 새로 Scene을 만들 때도 경로 입력 대기 상태로 시작. |
| `Assets/ThrowResearch/Scripts/Evaluation/Editor/ThrowEvaluationPlayModeChecks.cs` | 새 전체 viewport와 조작부/범례 배치를 검사. 수동 레거시 데이터 로드로 시작 상태 변경에 대응. |
| `Assets/ThrowResearch/Scripts/Evaluation/Editor/AlgorithmCReplayChecks.cs`, `EvaluationReplayInputChecks.cs`, `FloorImpactAuditChecks.cs` | 시작 시 자동 CSV 로딩을 해제한 새 Scene에서 기존 회귀 검사를 계속 수행하도록 초기 데이터 로드를 명시. |
| `Assets/ThrowResearch/Scripts/Evaluation/Editor/EvaluationGameViewChecks.cs` 및 `.meta` | 신규 Game View 통합 검증. 테스트 CSV는 복제 프로젝트의 UV/<실행 ID>에만 생성. |
| `Assets/ThrowResearch/Scripts/Evaluation/README.md` | 최신 실행·조작 방법을 앞에 추가. 과거 구현 기록은 보존. |

GameView와 FreeCamera는 Manager가 Play Mode에서 자동으로 연결한다. 현재 Scene의 기존 Manager 참조가 유지돼 있으면 수동 Inspector 연결은 필요 없다. 새 컴포넌트는 실행 중에 생성되며 Scene에 별도 물리 오브젝트를 추가하지 않는다.

## 검증

- Runtime 및 Editor C# 컴파일 통과.
- Unity 6000.3.24f1 복제 프로젝트의 실제 ThrowEvaluation Scene Play Mode에서 `EvaluationGameViewChecks.Run` 통과.
- 실제 10개 Attempt의 통합 Load → 기존 결과 재사용, 계산/기록기를 실행하지 않는 재로딩, Playback/Show All, 004·008 미완료 경고 확인.
- 별도 출력 경로에서 Load → Algorithm C → 물리 → 신규 CSV 저장 완료, 연속 Load 차단, 같은 결과 재로딩 및 덮어쓰기 방지 확인.
- 빈 경로/없는 경로/손상된 기존 CSV의 오류 알림 확인. 손상 fixture도 덮어쓰지 않는다.
- 기본 Reference OFF, 데이터 없이 On 불가, 향후 표시 연결부의 On/Off 검사. 이 검사의 가상 Reference는 표시 전용 데이터이며 실제 연구 결과로 저장/평가하지 않는다.
- 카메라 회전/이동, pitch 제한, roll 제거, 입력란 포커스 중 조작 차단, 로드/갱신 후 수동 시점 유지 확인. 실제 장치 입력 대신 결정적 navigation 연결부로 검사한 범위다.
- UI 사각형 배치: 480×360 / 640×360 / 1280×720 / 1920×1080에서 범위와 겹침 검사.
- 보호 파일 46개: 기존 Controller/Baseline/metadata/Proposed 40개와 TestMode Scene, Dynamics/Time 설정, Algorithm C, ReplayAdapter, BallTelemetryRecorder의 SHA-256 변경 없음. 이번 작업에서 위 파일을 수정하지 않았다.

기존 작업 1/2 회귀 검사도 통과했다. 실제 10개 Attempt의 Release 경계 전달, xri_select와 독립 판단, 과거 Held pose/40ms 제한, 동일 발사 상태·물리 위치 재현, 프레임/배속 변경 재현성, Cancel/입력 실패, 기존 파일 보호와 CSV 재로딩을 확인했다. 8개 실제 Floor impact와 004·008의 미완료 상태도 유지했다.

## 미검증 및 범위 제한

자동 검사는 headless Play Mode로 수행했다. 실제 Game 뷰의 폰트·색상·점선 가독성, OS 클립보드 붙여넣기와 우클릭/WASD/커서 복구의 수동 조작감, XR 기기, Player 빌드는 아직 확인하지 않았다. 화면 시안은 실제 실행 캡처가 아니다.

시작 시 기존 Unity SearchDatabase 인덱싱의 ArgumentOutOfRangeException이 별도로 관찰됐다. 전체 Console 로그가 무오류라고 주장하지 않는다. 잘못된 경로와 손상 CSV를 넣은 부정 검사의 오류 로그는 의도된 결과다.

004·008의 두께 없는 Plane 통과는 해결하지 않았다. 두께 있는 바닥 Collider 적용은 팀원 A와 협의해 TestMode와 Evaluation에 동일하게 반영할 별도 후속 작업이다. 기존 CSV 및 물리조건은 그대로 유지했다. Reference CSV 로딩·RMSE·Impact Error·Precision은 이번 구현에 포함하지 않았다.

## 자동 검사 완료 기록

PASS: initial empty Game view; runtime wiring; 10 Attempt Load/reuse; no overwrite; new CSV generation in isolated output; invalid/empty path and corrupt-result reporting; severity notifications; Baseline/Proposed Playback and Show All; Reference OFF/visibility seam; camera movement, pitch/horizon and typed-input blocking; manual camera retained across loads; UI geometry at 480/640/1280/1920 widths; protected original hashes. Headless input seams checked; actual mouse/keyboard clicks and rendered appearance require separate verification.


PASS: task 1 regression; first threshold row delivery; zero-select boundary; causal past Held pose; 40ms guard; 0.45s History; atomic launch CSV; real Floor collision; CSV reload/playback; bulk versus multi-Unity-frame/2.3x scheduling; Cancel; input failure; unsupported 3-frame guard; existing output preservation; original-file hashes. Headless rendered appearance and XR hardware are not verified.
