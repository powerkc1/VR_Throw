# GPT 동기화 — 현재 구현 요약

기준일: 2026-10-25. 현재 로컬 작업공간 기준이며, 아래 변경이 모두 커밋·원격 반영됐다는 의미는 아니다. 기존 동기화 문서는 역사 기록으로 보존한다. 최신 UI/표시 동작은 이 문서를 우선한다.

## 프로젝트와 완료 범위

- Unity VR overhand throwing 연구 프로젝트. 아키텍처 기준은 `VR_Throw_Architecture_Handoff.md`다.
- 팀원 A는 `Assets/Scenes/TestMode.unity`의 Live 실험 환경을 담당하고, 현재 작업은 `Assets/Scenes/ThrowEvaluation.unity`의 Offline Evaluation이다.
- 작업 2는 Algorithm C 실행, Proposed CSV 생성, Baseline/Proposed 시각화까지 완료했다. 이후 Game View UI와 자유 카메라, impact 표시를 보완했다.
- 작업 3인 실제 Reference CSV 로딩 및 비교·정량 평가(RMSE, Impact Error, 반복 precision)는 아직 구현하지 않았다. Reference는 팀원이 가능한 overhand throw state로 물리 발사하여 만든 궤적 CSV가 제공될 예정이며, 임의의 사용자 투척 데이터로 단정하지 않는다.

## 실제 데이터 흐름

1. Game View의 CSV Load에 Attempt **폴더** 경로를 입력한다. 해당 Controller CSV, Baseline Ball CSV, `trial_metadata.json`을 검증한다.
2. 같은 ID의 Proposed CSV가 이미 있으면 재계산·덮어쓰기 없이 불러온다. 없으면 Controller를 timestamp 순서대로 한 행씩 공급한다.
3. `ControllerReplayAdapter → ThrowMotionHistory → IThrowAlgorithm(ProposedCThrowAlgorithm) → ThrowDecision/ThrowState → ThrowBall → 기존 Rigidbody`로 실행한다.
4. `BallTelemetryRecorder`의 기존 Ball CSV 계약과 호환되는 `<trial_attempt_id>_proposed_ball.csv`를 저장하고 전체 궤적을 표시한다.

Baseline은 Capture에서 기록한 Ball CSV를 그대로 사용한다. XRI Native Throw를 재구현하거나 Controller로 Baseline을 다시 계산하지 않는다. ThrowState의 position/rotation/velocity/angularVelocity 및 기존 알고리즘 계약은 유지한다.

중요한 입력 제한:

- Controller와 Ball은 같은 time 축을 기준으로 대응한다. frame 번호가 일치한다고 가정하거나 행 번호로 짝짓지 않는다.
- 현재 Proposed는 **Controller CSV만으로 실행하는 구조가 아니다.** Ball CSV의 유효한 과거 Held pose를 발사 pose/history 공급에 사용한다. Controller 위치를 Ball 위치로 대체하지 않는다.
- Held pose는 현재 Controller 시각 이하의 과거 데이터이며 최대 지연 40ms다. 미래 pose와 기본 투척 release 이후의 비행 pose/속도를 알고리즘에 사용하지 않는다. 이 Held pose의 근사 오차는 현 단계에서 감수하기로 합의했다.
- Release 경계 Controller 행의 `xri_select=0`도 Algorithm C에 전달한다. 기록된 기본 투척 상태와 Proposed의 독립적인 Release 판단을 구분한다. 경계 행 전달 전에 History를 지우지 않는다.
- Evaluation의 Algorithm C는 **Post Release Frames=0**이다. Live 기본 설정이나 알고리즘 계산·가중치·threshold를 이번 UI 작업에서 변경하지 않았다.

## 최신 Game View

- 상단 순서: **Reference → CSV Load → Replay**, 같은 크기의 3행. Reference는 일반 버튼이 아닌 OFF/ON 스위치다.
- Reference와 CSV Load 옆에 정렬된 경로 입력란과 X가 있다. X는 해당 문자열만 지우고 입력 포커스를 돌린다.
- Reference 경로는 입력 준비만 됐다. 실제 CSV 로더가 연결되지 않아 현재 스위치는 OFF·비활성이다. 표시 On/Off 연결 API만 준비했다.
- Show All 버튼은 제거했다. CSV Load 완료 후 전체 궤적을 정적으로 표시한다. Replay는 **기록된 Ball CSV를 동적으로 표시하는 기능**이며 알고리즘/물리를 다시 실행하지 않는다. 재생 완료 후 전체 궤적을 정적으로 남긴다.
- Baseline 초록 / Proposed 주황. Release는 어두운 구, Impact는 **바닥에 붙은 평면 원형 테두리 + X**다. **원과 X 모두 원래의 선명한 궤적 색**을 쓴다. Impact를 어두운 반 구로 설명하면 과거 상태다.
- Impact 표시 외경은 기존 Ball 지름 약 0.15 world unit을 유지한다. 표시만 Floor에 투영하고 1mm 띄워 겹침을 피하며 원본 충돌 좌표/CSV는 바꾸지 않는다. 표시 객체에는 물리 Collider/Rigidbody가 없다.
- 움직이는 공은 Replay에서만 표시한다. 미완료 Proposed는 점선이며 실제 impact가 없으면 impact 표시도 없다. release→regrab을 완료 비행으로 합치지 않는 기존 구분을 유지한다.
- 알림은 짧은 문장, 번호/상자 없이 최근 3개를 표시하고 기본 5초 뒤 사라진다. 흰색 정보 / 초록 성공 / 노랑 경고 / 빨강 오류. 범례·알림 hover/tooltip과 미완료 범례 문구는 제거했다.
- 기존 시점 버튼 대신 우클릭 드래그 회전, 우클릭+WASD 이동, Q/E 수직 이동, Shift 가속, Esc 해제의 자유 카메라다. 경로 입력 중 조작을 막으며 수동 이동 뒤 자동으로 카메라를 되돌리지 않는다. 카메라는 알고리즘 입력이 아니다.

## 환경과 물리 문제

- Evaluation은 생성 당시 TestMode의 Ball/Plane/Cube/Directional Light를 복사해 저장한 별도 Scene이다. TestMode 변경이 자동 반영되는 구조가 아니다.
- Scene 생성 메뉴는 Evaluation 전체를 다시 저장한다. 기존 설정을 보존하는 환경 전용 동기화 도구로 취급하면 안 된다. 공유 에셋/프로젝트 설정과 개별 Scene 오브젝트 변경을 구분한다.
- 실제 10개 Attempt 모두 Algorithm C 실행·CSV 생성 성공. 8개는 Floor impact 완료, 004·008은 impact 미검출이다.
- 004·008은 동일 조건 재실행에서 Floor 범위 안의 두께 없는 Plane을 통과했고 충돌 반응/콜백이 없었다. 현재 Discrete 충돌 검출 및 약 0.02초 물리 갱신 조건의 문제로 확인했다. Recorder의 기록 누락으로 보지 않는다. Algorithm C 계산 오류라는 근거는 없지만, 알고리즘의 발사 state가 충돌 시점·속도에 영향을 주므로 ‘어떤 의미에서도 완전히 무관’하다고 단정하지 않는다.
- 향후 **두께 있는 바닥 Collider를 우선 검토**하며 팀원 A와 협의해 TestMode/Evaluation에 동일하게 반영할 별도 후속 작업이다. 현재 물리·기존 CSV는 유지하고 가짜 impact를 만들지 않는다.
- 작업 3에서 004·008을 정상 impact 결과로 평가하지 않는다. impact가 필요한 지표는 미완료임을 구분해야 한다.

## 주요 파일·저장 위치·검증

- 실행/입력: ThrowEvaluationManager, ControllerReplayAdapter.
- 결과: BallCsvLoader, BallTrajectoryData, BallTrajectoryVisualizer, BallTelemetryRecorder.
- UI/카메라: EvaluationGameView, EvaluationFreeCamera. Manager가 실행 시 자동 연결한다.
- 실제 입력: `Application.persistentDataPath/ThrowTelemetry/<trial_attempt_id>/`.
- Proposed: `Application.persistentDataPath/ProposedTelemetry/<trial_attempt_id>_proposed_ball.csv`.
- 현재 PC의 persistentDataPath는 `C:/Users/mompu/AppData/LocalLow/DefaultCompany/VR_Throw`다. Assets의 과거 Test CSV는 레거시 샘플이며 새 Live 저장 위치가 아니다.
- Runtime/Editor 컴파일, 복제 프로젝트의 Play Mode, 실제 10개 Attempt와 기존 입력/Algorithm C 회귀 검사를 수행했다. 3행 정렬, Replay 종료, 평면 마커 형상/크기/방향을 검증했다.
- 마지막 Impact 원/X 색상 수정까지 포함해 컴파일과 복제 프로젝트 Play Mode 검사를 통과했다. 실제 Game 뷰 픽셀·hover·OS 입력 조작감, XR 기기 및 Player 빌드는 확인했다고 가정하지 않는다.

상세 근거: `AlgorithmC_Replay_Report.md`, `Floor_Impact_Audit_Report.md`, `Evaluation_UI_Notifications.md`. 과거 문서의 4버튼/카메라 프리셋/반 구/어두운 impact 설명보다 이 요약의 최신 상태를 우선한다.
