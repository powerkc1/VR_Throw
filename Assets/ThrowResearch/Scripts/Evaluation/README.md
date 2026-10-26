## 최신: 전체 보기 평균 오차

전체 보기에서 Attempt별 기존 RMSE와 실제 XZ 착지 오차를 각각 동일 가중치로 산술평균한다. 전체 표본을 합친 RMSE가 아니다. N/A·해시 불일치는 제외하고 상세에 유효 개수·제외·각 비교 구간을 표시한다. 양 조건의 유효 Attempt 집합이 다르면 우열 강조를 하지 않는다. 개별 평가는 유지하고 Precision은 기존 묶음 RMS 반경을 사용한다. 현재 B 10개/P 8개이며 아래 전체 보기 N/A 안내는 과거 상태다. 정의·수치·검증·한계는 `Group_Error_Mean_Report.md`를 우선한다.

## 최신: 선 스타일 원복·Hover 애니메이션

선 굵기 축소/테두리/가장자리 전용 셰이더/거리 보정/끝·코너 변경을 취소하고 기존 LineRenderer 굵기·재질·점선을 복원했다. 전체 보기 Hover는 약 0.3초 SmoothStep으로 다른 종류를 불투명도 10%까지 낮추며, 범례의 점·선·글자도 같은 전환을 사용한다. 벗어나면 서서히 복원하고 빠른 Hover 변경은 현재 알파부터 전환한다. 단일 보기/새 입력은 즉시 초기화한다. Precision과 CSV/물리는 유지한다. 아래 가는 선/30% 안내는 과거 상태이며 최신 정의는 `Precision_Visual_Update_Report.md`를 따른다.

## 최신: 선 가시성·범례 Hover·묶음 Precision

가는 색상 중심선/미세한 어두운 테두리/가장자리 보정 URP 재질과 거리별 최소 화면 두께를 연결했다. 전체 보기에서 범례 각 행 Hover는 다른 종류를 불투명도 30%로 낮추며, 벗어나거나 단일 보기로 복귀하면 원복한다. Precision은 각 조건의 실제 Impact 평균점 기준 XZ RMS 반경(m), 분모 N, 최소 유효 2개다. 각 Attempt의 Reference 해시 대응을 검사하며 미완료를 제외한다. 실제 검증값은 B=1.224900771m (10/10), P=0.821297662m (8/10, 004·008 제외)다. 유효 집합이 달라 우열 강조하지 않는다. 단일 선택에서도 Precision은 현재 묶음 통계이며, 통제된 반복 실험으로 입증한 결과가 아니다. 기존 Precision 미구현 안내보다 이 내용이 우선한다. 자세한 정의·파일·검증은 `Precision_Visual_Update_Report.md` 참고.

## 묶음 입력 최신 갱신

CSV Load는 ThrowTelemetry 같은 상위 묶음 폴더와 단일 Attempt 폴더를 모두 지원한다. Reference → CSV Load → Show All Trajectories → Replay 순서이며 새 버튼 옆 드롭다운에서 개별 Attempt를 선택한다. 묶음은 기존 알고리즘/물리를 순차 실행하고 결과를 `<묶음명>_Proposed CSV`에 준비한다. 기존 ProposedTelemetry 결과는 검증 후 복사 재사용하며 덮어쓰지 않는다. 단일 입력은 기존 저장 경로를 유지한다. 전체 보기는 명시적 버튼으로만 켜지고, 전체 Replay는 Release 기준 표시용 Ball CSV 재생이며 Reference는 정적이다. 기본은 단일 보기다. 전체 보기의 단일 Attempt 점수는 N/A이며 Precision은 미구현이다. metadata 없는 항목은 기존 검증대로 오류 보고 후 건너뛴다. 상세/테스트/제약은 `Group_Evaluation_Report.md` 참고.

## 평가 UI A시안 적용

평가 영역을 화면 오른쪽 기존 범례 아래의 반투명 패널로 이동했다. 기본 표는 `궤적 오차 (RMSE)`, `착지 오차 (Impact Error)`, `반복 일관성 (Precision)` 세 행이며 Precision은 현재 양쪽 N/A다. 헤더 Baseline/Proposed와 궤적 식별 색은 유지한다. 양쪽 모두 유효한 오차가 있고 표시값이 다르면 작은 값만 청록색·굵게·↓로 강조한다. 표시 소수 3자리 동률 및 N/A에는 강조하지 않는다. 이는 현재 단일 Attempt 오차 비교이며 통계적 우수성 판정이 아니다.

`▸ 평가 상세`는 기본 접힘이다. 클릭하면 평가 상태·공통 구간/표본 수·시간 간격·비행 시간·좌표계 제한·Precision N/A 이유를 펼치고, 짧은 창에서는 상세 영역을 스크롤한다. 상세 접기/펼치기는 계산이나 Replay를 다시 실행하지 않는다. 평가 패널 위에서는 자유 카메라의 우클릭 조작 시작을 차단한다. 기존 왼쪽 입력/Reference/CSV Load/Replay 및 알림은 유지한다.

구현 변경은 EvaluationGameView.cs와 기존 ReferenceCsvChecks.cs뿐이며 Scene·알고리즘·평가 계산·CSV는 바꾸지 않았다. 기존 미커밋 작업은 보존했다.

# 작업 3-B 최신 갱신

Reference·Attempt의 해시 대응이 확인되면 Baseline/Algorithm C의 Trajectory RMSE, 실제 XZ Impact Error, 비행 시간 및 비교 구간/표본 수를 Game View에 표시한다. Release 기준 0.020초 균일 격자와 선형 보간으로 완료된 세 궤적의 공통 구간을 비교한다. 최소 3표본, 외삽 없음. 004·008은 C가 미완료 N/A이며 Baseline은 별도 개별 평가다. 원본 world 좌표 직접 비교이며 실행 간 원점 동일성은 확정하지 못했다. Reference 표시 OFF/ON 및 Replay는 평가와 독립이다. 경로/Attempt/Reference 변경은 결과를 무효화·갱신한다. 알고리즘·Held pose·물리·Scene·CSV는 변경하지 않았다. 정량 평가 미구현이라는 아래 역사 설명은 이제 적용하지 않는다. Precision은 여전히 미구현이다. 실제 수치·정의·테스트/제약은 루트 `Reference_3B_Report.md` 참고.

# Throw Evaluation

Architecture authority: `VR_Throw_Architecture_Handoff.md`. Existing algorithm contracts and Capture CSV schemas are unchanged.

## 작업 3-A 최신 상태

Reference CSV 로딩/검증·SHA 대응 확인·보라색 세 번째 궤적을 연결했습니다. Reference 행에 단일 CSV 경로를 입력하고 Enter 또는 약 0.5초 대기 후 OFF/ON으로 표시합니다. 경로 변경/X는 이전 Reference를 즉시 제거하고, Attempt 변경 시 metadata 해시를 다시 확인합니다. 불일치이면 OFF·비활성입니다. metadata 원본의 다른 PC referenceSource에는 의존하지 않습니다. 실제 10개 Attempt 모두 제공된 Reference SHA와 일치했습니다.

Reference는 Replay와 무관하게 ON에서 전체 궤적과 마커를 정적으로 표시하고 OFF에서 숨깁니다. 움직이는 Reference 공은 표시하지 않습니다. ON/OFF는 Baseline/Proposed 재생 시작·진행·종료에 영향을 주지 않습니다. 원본 시간·좌표는 유지합니다. 로딩 오류는 Baseline/Proposed나 알고리즘을 중단시키지 않습니다. 정량 평가·보정·물리 변경은 추가하지 않았습니다. `Reference_3A_Report.md`가 아래 과거 Reference 미구현 안내보다 우선합니다.

최종 UI: Reference / CSV Load / Replay의 같은 크기 3행으로 정렬했습니다. Show All 버튼은 제거하고 CSV Load 후 및 Replay 완료 후 전체 궤적을 정적으로 표시합니다. Impact는 반 구 대신 **평면 원형 테두리+X(A시안)**이며, 원과 X 모두 궤적의 원래 초록색/주황색입니다. Release 구만 어두운 색을 유지합니다. 표시 전용 Mesh에 Collider/Rigidbody는 없고 공 지름·실제 충돌 데이터·물리는 유지합니다. 상세 최신 규칙은 `Evaluation_UI_Notifications.md`의 최종 3행 절을 우선합니다.

최신 UI 보완: Reference는 일반 버튼 대신 OFF/ON 스위치이고, Attempt/Reference 각각의 경로 입력란과 X 지우기·입력 포커스를 지원합니다. Reference 파일 로딩은 작업 3에서 연결합니다. 알림은 번호 없이 기본 5초 후 사라지고 최근 3개만 표시합니다. 라벨 hover/tooltip과 미완료 범례 문구를 제거했습니다. 실제 점선/마커·물리·CSV는 유지합니다. 전체 알림 목록과 TestMode 환경 복사/갱신의 한계는 루트 `Evaluation_UI_Notifications.md`를 참고하세요. 아래 초기 UI 설명보다 이 문서가 우선합니다.

## Game View 통합 조작 (2026-10-25, 최신)

기본 실행은 경로 입력을 기다립니다. Game View 좌측 위에 Attempt **폴더** 경로를 입력하고 **Load**를 누릅니다. 절대 경로와 ThrowTelemetry 기준 상대 경로를 지원하고, 복사한 경로 양끝의 큰따옴표를 허용합니다. 폴더 안의 Controller/Ball CSV 및 trial_metadata.json 검증은 유지합니다. 신규 결과는 Controller 순차 Replay → 기존 Algorithm C → 기존 Rigidbody 물리 계산 → ProposedTelemetry 저장으로 준비합니다. 처리 중에는 Load/Playback/Show All을 비활성화합니다. 기존 Proposed CSV가 있으면 새 계산 없이 로드하며, 손상된 기존 파일을 자동 덮어쓰거나 재생성하지 않습니다. Replay History, 40ms 과거 Held pose 제한, Algorithm C 계산과 물리 설정은 바꾸지 않았습니다.

**Playback Results**는 Baseline/Proposed의 기록된 공과 궤적을 재생합니다. **Show All**은 움직이는 공을 숨기고 전체 궤적을 표시합니다. 초록색은 Baseline, 주황색은 Proposed입니다. 미완료 Proposed 점선, 실제 release 구 및 실제 impact 반 구 규칙을 유지합니다. Reference 버튼은 기본 OFF이며 데이터가 없으면 비활성 상태입니다. Reference CSV 로더/평가 구현은 작업 3으로 남겨 두었습니다. SetReference/SetReferenceVisible는 향후 표시 연결부일 뿐 평가를 계산하지 않습니다.

3D 카메라는 Game View 전체를 사용하고 UI만 겹쳐 표시합니다. 기존 하단 시점 버튼은 제거했습니다. 우클릭 드래그로 회전하고, 우클릭을 누른 동안 WASD로 이동, Q/E로 world 수직 하강/상승, Shift로 빠르게 이동합니다. 우클릭 해제·Esc·포커스 상실 시 커서를 복구합니다. 경로 입력과 UI 위에서는 카메라 조작을 차단합니다. 자유 이동을 시작한 뒤 데이터 로드나 화면 비율 갱신이 카메라를 되돌리지 않습니다. Frame Incomplete Trajectory 변경과 진단용 SetViewMode API는 명시적으로 다시 구도를 맞춥니다. 사용자 관찰 카메라는 알고리즘/물리 좌표에 입력되지 않습니다.

하단에는 최근 3개의 Evaluation 메시지를 박스 없이 표시합니다. 정보는 밝은 중립색, 성공은 민트, 경고는 노랑, 오류는 빨강이며 문구로도 구분합니다. CSV 로딩/입력 대응 제한/계산 단계/저장/미완료 충돌/실패/재생을 연결했습니다. Unity Console은 유지하며 OpenXR·Editor 내부 로그 전체를 화면에 복사하지 않습니다. 내부 최근 메시지는 최대 32개로 제한합니다.

EvaluationGameView와 EvaluationFreeCamera는 Manager가 Play Mode에서 자동 연결하므로 기존 Scene에 수동으로 컴포넌트를 추가할 필요가 없습니다. Scene에는 Baseline 색상·Reference 예약 색상 및 시작 시 자동 로딩 해제만 반영했습니다. Cube/Plane/Ball 물리와 TestMode는 그대로입니다. 아래 과거 UI 배치·시점 버튼·기본 자동 로딩 설명보다 이 절을 우선합니다. 상세 변경·검증은 루트 Evaluation_GameView_Update_Report.md를 참고하세요.

`EvaluationGameViewChecks.Run`은 복제 프로젝트에서 실제 10개 기존 결과 재사용, 별도 출력의 신규 생성, 덮어쓰기 방지, 오류 알림, Reference 표시 연결부, 카메라 이동/입력 차단 및 UI 크기를 검사합니다. 기존 연구 결과는 변경하지 않습니다. 테스트가 만든 synthetic Reference는 표시 전용 fixture이며 실제 연구 Reference로 사용하지 않습니다.

## Algorithm C / 작업 2 (2026-10-24)

현재 Evaluation Scene의 Proposed Algorithm은 `ProposedCThrowAlgorithm`입니다. Grip/Trigger threshold는 각각 0.2, **Post Release Frames는 0**이며, 그 외 kernel·검출·추정 설정은 소스 기본값입니다. Live TestMode의 mode/알고리즘 슬롯과 C의 Live 기본 3프레임 설정은 변경하지 않았습니다. Replay에서 0 이외의 frame 설정은 명시적으로 거부합니다. C의 계산 코드와 IThrowAlgorithm/ThrowState 계약은 유지하며, 진단용 threshold getter만 추가했습니다.

Attempt Folder Path를 입력하고 **Load Baseline → Run Proposed**를 누릅니다. Playback Results를 먼저 누를 필요는 없습니다. Run Proposed는 선택 데이터를 다시 로드하고 처음부터 독립 실행합니다. Attempt 모드에서는 Held Start Time=-1이어도 첫 Controller sample부터 처리하며, 아직 과거 pose가 없는 초기 row는 건너뛰고 제한으로 기록합니다. 작업 1의 상태 불일치 검증은 별도로 그대로 실행됩니다.

실행용 `ControllerReplayAdapter.BeginAlgorithmReplay/FeedAlgorithmReplay`는 두 기록이 Held로 일치하는 구간에서 시작한 뒤, 기록된 xri_select가 0이 되더라도 Controller release 입력을 History에 전달합니다. 그 행을 넣기 전에 History를 초기화하지 않습니다. 현재 시각 이하인 가장 최근 **is_held=1 Ball row**의 pose만 사용하며 최대 지연 0.04초를 적용합니다. 이 경계 처리로 recorded XRI 상태가 알고리즘의 release 결정이 되지는 않습니다. 미래 pose, 비행 pose/속도, 보간·외삽 또는 입력값 보정은 하지 않습니다. C가 요청한 약 0.45초 History를 BeginReplay 이후 확보하고 기존 pin 동작을 유지합니다.

Cancel은 발사하지 않고 Recorder를 취소하며, Held pose 부족은 InputUnavailable로 구분합니다. 실제 Override 결정일 때만 기존 ThrowBall/Rigidbody를 발사하고 적용 직후 release row를 기록합니다. 기존 local Physics Scene, Capture에서 복사한 Ball·Cube·Plane·timestep·gravity는 유지합니다.

출력은 **`Application.persistentDataPath/ProposedTelemetry/<trial_attempt_id>_proposed_ball.csv`**입니다. 기존 23열 schema는 그대로입니다. Manager의 사전 검사와 Recorder의 replay 전용 atomic staging/File.Move로 기존 파일을 덮어쓰지 않습니다. Capture의 저장 동작은 변경하지 않았습니다. Cancel·입력 실패는 CSV를 생성하지 않습니다. 시간 제한까지 유효한 Floor impact가 없으면 impact 없이 미완료 CSV를 저장하며, 완료 궤적/마커로 표시하지 않습니다.

**Playback Results**는 현재 Attempt에 이미 저장된 Proposed CSV가 있고 메모리 결과가 없으면 자동으로 읽어 Baseline과 함께 재생합니다. 알고리즘을 다시 실행하지 않습니다. Manager의 Context Menu **Load Existing Proposed Result**로도 불러올 수 있습니다. 같은 Attempt를 다시 Run Proposed하면 기존 파일 보호로 차단됩니다.

`AlgorithmCReplayChecks.Run`은 작업 1 회귀 검사 후 실제 10개 Attempt를 실행하고 프로젝트 루트의 `AlgorithmC_Replay_Report.md`에 시각·pose 지연·ThrowState·충돌/CSV 결과를 기록합니다. 최초 결과는 정상 ProposedTelemetry에 저장하며, 재검사 시 기존 결과를 보존하고 임시 디렉터리에서 재계산해 확인합니다. bulk 처리와 여러 Unity frame/2.3배 scheduling 비교, Cancel, pose 부족, 3프레임 거부, 기존 파일 보호, CSV 재로딩·Playback을 검사합니다. `.frame` 열은 Evaluation 실행 frame이므로 반복 실행에서 같다고 요구하지 않습니다. 시간·초기 상태 및 물리 궤적을 비교합니다. 실제 XR·화면 렌더링 검증을 대신하지 않습니다.

아래 작업 1 및 초기 구현 설명 중 ‘Attempt에서 Run Proposed 비활성화’, ‘TestBacktrack 기본 연결’, ‘ThrowTelemetry에 Proposed 저장’은 당시 상태의 기록입니다. 최신 실행·저장 동작은 이 절이 우선합니다. Reference 로딩·정량 평가는 추가하지 않았습니다.

작업 2 실데이터 검증 결과: 10개 모두 Algorithm C 계산·발사·CSV 생성 성공, 8개 Floor impact 완료, 004·008은 10초 timeout 미완료였습니다. 발사 시각과 Controller threshold 시각 차이는 모두 0ms, 최종 pose 지연은 0.993~13.001ms입니다. 두 미완료 기록에서 공이 Plane 아래로 진행한 것이 관찰됐으나 원인을 확정하지는 않았으며, 동일 물리 조건을 유지하기 위해 Discrete/Collider/timestep을 바꾸지 않았습니다. 상세 수치·초기 상태·검증 범위는 루트 `AlgorithmC_Replay_Report.md`를 참고하세요.

## Attempt folder input / 작업 1 (2026-10-24)

`ThrowEvaluation.unity`의 **Throw Evaluation > Attempt Folder Path**를 설정한 뒤 기존 **Load Baseline**을 누릅니다. 절대 경로 또는 `Application.persistentDataPath/ThrowTelemetry` 아래의 상대 폴더 이름을 입력합니다. 사용자 이름이나 PC 경로를 코드에 넣지 않습니다. 비워 두면 기존 Controller Csv Path / Baseline Csv Path를 사용하므로 프로젝트 내부 샘플도 계속 사용할 수 있습니다. 기본 Scene과 알고리즘 참조는 변경하지 않았습니다.

예시 상대 폴더 이름:

```text
20261022_221650_415_f1ef7569641049fcb7b0e6e82323514f_trial_001_attempt_001
```

폴더에는 `<동일 ID>_controller.csv`, `<동일 ID>_ball.csv`, `trial_metadata.json`이 각각 하나 있어야 합니다. 폴더/파일의 ID와 metadata의 sessionId, iteration, attempt 및 Baseline mode를 확인합니다. metadata의 원문 JSON(미지의 필드 포함)과 Reference 관련 provenance를 보관하지만 Reference 파일은 열지 않습니다. outcome/impact 일치 여부도 검사합니다. 원본 파일을 변경·이동·삭제하지 않습니다.

Load Baseline은 Controller를 한 행씩 처리하는 입력 검증을 수행하고, 기존 Baseline을 시각화합니다. Console에는 Held 공급 수, 과거 pose 없음, 상태 충돌, 오래된 pose 수와 첫 제한 시각을 표시합니다. **Playback Results**는 기존 공/궤적을 재생하면서 같은 입력을 시간 순서대로 Motion History에 다시 공급합니다. 알고리즘 호출·Ball simulation·Recorder 시작은 하지 않습니다. Attempt 모드의 **Run Proposed**는 작업 2 전까지 비활성화하며 직접 메서드를 호출해도 결과를 생성하지 않습니다. 기존 개별 CSV 모드의 이전 Proposed 실행 API는 유지합니다.

Recorded Held replay는 Controller 시각 이하인 가장 최근 Ball row만 사용합니다. 두 기록의 held 상태가 모두 true인 경우 그 Ball pose와 현재 Controller motion/input을 기존 History에 추가합니다. Ball row의 release_event·비행 pose·속도는 입력 생성에 사용하지 않습니다. 보간·외삽·Controller 위치 대체도 하지 않습니다. Ball pose는 원래 row의 값이며, Controller 시각의 정확한 동기화 pose라고 주장하지 않습니다.

Adapter의 **Max Held Pose Age Seconds** 기본값은 0.04초입니다. 과거 row가 오래되었는지 거르는 기술적 한계이며 검증된 연구 정확도 기준이 아닙니다. 미래 row가 없더라도 이 기준을 초과하면 공급하지 않습니다. 과거 row 없음, xri_select/is_held 불일치, 허용 지연 초과, 양쪽 unheld이면 History를 초기화하여 release/regrab 또는 불명 구간을 연결하지 않습니다. 초기 Controller row부터 Held인 경우도 상태 전이를 새로 요구하지 않지만, 과거 Ball row가 아직 없으면 그 row는 대응 불가로 보고합니다. 이후 두 기록이 일치하는 첫 Held row부터 새로운 구간을 구성합니다. 누락을 숨기거나 첫 Ball pose를 과거로 복사하지 않습니다.

한 Attempt의 대응 불가 row는 전체 파일 로딩 실패와 구분합니다. CSV/metadata 자체 오류는 로딩을 중단하고 기존 결과를 비웁니다. 유효한 파일의 부분적 대응 제한은 Baseline 표시를 허용하되 경고·개수로 보고하고, 해당 row를 알고리즘 입력에 사용할 수 있다고 취급하지 않습니다. 새 로딩/실패/재생 재시작 시 이전 Attempt와 Proposed/Reference 표시 및 History 상태가 남지 않게 초기화합니다.

**테스트**: `EvaluationReplayInputChecks.Run`은 합성 오류/시간 경계와 접근 가능한 실제 Attempt를 검사하고 실행 프로젝트 루트의 `Evaluation_Replay_Input_Report.md`를 작성합니다. `RunPlayMode`는 `-batchmode -nographics -executeMethod EvaluationReplayInputChecks.RunPlayMode`로 실행하며 자체 종료하므로 `-quit`을 붙이지 않습니다. 기존 프로젝트가 Unity에서 열려 있으면 별도의 복제 프로젝트를 사용합니다. 테스트는 Algorithm C, 기존 Proposed 실행, Recorder를 호출하지 않습니다. 실제 Game 화면의 보이는 렌더링은 headless 검사만으로 확인하지 않습니다.

2026-10-24 검증: Runtime/Editor C# 컴파일 통과. 복제 Unity 프로젝트에서 합성 검사와 실제 Attempt 10개 및 Play Mode의 반복 로딩·기존 Baseline/마커/playback/카메라 설정 검사를 통과했습니다. Controller 총 1,940행 중 Held 1,049행 공급, 과거 pose 없음 14행, 상태 불일치 15행, 허용 지연 초과 0행입니다. 공급한 pose의 최대 지연은 약 14.671ms였습니다. 원본 30개 파일은 검사 전후 SHA-256이 일치했습니다. 별도로 복제 프로젝트의 UnityEditor.Search 초기 index 생성에서 ArgumentOutOfRangeException이 발생했습니다. 호출 스택은 Unity Editor 내부이며 검사 assertion은 통과했지만, 환경 로그가 완전히 오류 없는 실행이라고 보고하지 않습니다. 직접 Game 렌더링·XR 동작은 미검증입니다.

기존 아래의 ‘Baseline pose 미사용 / 정확한 별도 pose CSV 필요’ 설명은 **기존 개별 CSV Proposed 실행 모드**에 해당합니다. 이번 Attempt 모드는 사용자가 허용한 Baseline의 Held row만 사용하는 입력 검증 경로이며 아직 Proposed 실행 경로와 연결하지 않았습니다. Algorithm C의 post-release frame, Cancel, 최소 History 요구 시간과 Baseline release 뒤의 held pose 부족은 작업 2에 남아 있습니다. `ProposedTelemetry` 출력 폴더도 이번 작업에서 생성하지 않습니다.

## Open the scene

Open `Assets/Scenes/ThrowEvaluation.unity` and enter Play Mode. Baseline loads automatically from the supplied sample. Cyan is Baseline, orange is Proposed. Only recorded release→impact segments are drawn; regrab/unfinished segments remain in the data but are hidden. Darker spheres mark release; ball-sized spheres centered on the floor contact show an above-ground hemisphere in the original trajectory color. Playback Results reveals these paths progressively using absolute CSV time; Show All restores complete paths and hides moving balls.

### 카메라 시점 전환과 한글 UI

Evaluation Camera는 하단 버튼으로 측면·대각선 위·사용자 시점(임시)을 전환합니다. 측면은 직교 투영이며 궤적과 받침대가 화면에 들어오도록 Orthographic Size를 자동으로 맞춥니다. 대각선은 이전 Evaluation Camera의 관찰 방향을 유지하는 원근 투영(FOV 60도)이며, 잡힌 동안의 공 위치와 비행 경로가 들어오도록 거리를 맞춥니다. 화면 비율이 바뀌면 다시 맞추고, Proposed/Reference 결과가 추가되면 그 범위도 포함합니다. Plane 전체 크기를 기준으로 확대 범위를 정하지는 않습니다. Camera Transform Scale은 `(1,1,1)`입니다. Game 탭의 Scale은 Editor 미리보기 확대율이므로 이 카메라의 물리·시각 좌표와 별개입니다.

사용자 시점은 더 넓은 원근 투영(기본 FOV 90도, Inspector의 User View Field Of View에서 조정)입니다. Controller CSV 시작 sample의 HMD 위치·회전 한 개를 참고한 고정 화면이며, Controller/HMD 동작을 따라 재생하지 않습니다. 유효한 HMD 기록이 없으면 Scene 시작 시 공이 놓인 Cube 영역 뒤쪽에 대략적인 관찰 위치를 정합니다. HMD 기록 또는 임시 방향에 기본 12도의 아래보기 각도를 추가합니다(Inspector: User View Look Down Degrees). 따라서 화면은 관찰용으로 조정된 시점이며 실제 HMD 방향을 그대로 재현한 결과가 아닙니다. 이는 카메라 표현만을 위한 값이며 Proposed 알고리즘의 history나 held Ball pose로 전달하지 않습니다.

Playback Results에서만 Ball CSV의 world 위치·회전으로 색상별 공 표시 모델을 움직입니다. 잡기 전 unheld 구간에서는 공을 숨기며, held 구간에서도 기록된 공 좌표를 그대로 사용합니다. Controller 위치를 공 위치로 대체하지 않습니다. 화면 표시만을 위해 같은 상태의 인접 sample 사이를 보간하며 release/regrab/impact 경계는 보간하지 않습니다. 보간 값은 알고리즘·Motion History·Rigidbody·CSV 저장에 전달되지 않습니다. impact 시점에는 움직이는 공을 숨기고 접촉점의 반 구만 남깁니다. 실제 물리 Ball의 Renderer는 Proposed 실행 중에도 숨깁니다. Rigidbody 및 collider 동작은 유지합니다.

표시 모델에는 Rigidbody가 없고 Collider를 즉시 비활성화해 물리에 영향을 주지 않습니다. Proposed 계산 중에는 기존 실제 Ball의 Renderer를 표시하고 Proposed 재생 모델은 숨겨 중복 표시하지 않습니다. 저장된 결과 재생 중에는 실제 물리 Ball의 Renderer를 숨기며 물리 계산을 다시 실행하지 않습니다. Capture 좌표를 바꾸지 않은 현재 Evaluation Scene에서만 같은 world 좌표로 환경에 맞습니다. 환경을 옮기거나 회전·스케일을 변경하면 별도의 정합이 필요합니다. Baseline 시각화가 가능하다는 사실은 Proposed의 held pose 재현 조건을 해결하지는 않습니다.

기존 안내와 실행 버튼 네 개는 상단 위치를 유지합니다. 시점 버튼 세 개만 화면 맨 아래의 얇은 바에 배치하고, 카메라는 두 UI 영역 사이에 표시합니다. UI 글자와 버튼 크기는 Game 화면 크기에 대응하고, 폭이 640px보다 좁으면 실행 버튼 네 개를 두 줄로 배치합니다. 실행 버튼 이름은 유지했고, 제목·범례·상태·입력 오류·Reference 안내는 한글입니다. 선택한 시점 버튼은 강조됩니다. 버튼에 마우스를 올리면 상단 안내 영역에 한글 기능 설명을 표시합니다. 재생 중에는 녹화 시작 기준 경과 시간도 표시합니다. 시점은 Proposed 실행 중에도 바꿀 수 있습니다.

Scene의 Throw Evaluation 컴포넌트에서 Evaluation Camera를 연결합니다. 이전에 저장한 Scene처럼 연결이 비어 있어도 실행 시 같은 Scene의 이름이 `Evaluation Camera`인 Camera를 자동으로 찾아 적용합니다. 시점 버튼은 클릭 즉시 카메라 위치·방향·투영을 적용하며 기본 시점은 측면입니다. 카메라가 없으면 Console에 연결 오류를 표시합니다.

이미 Scene을 열어 둔 상태라면 Play Mode를 종료하고 저장된 `ThrowEvaluation.unity`를 다시 열어 새 카메라 연결을 적용하세요. 이 변경은 Cube/Plane의 위치·크기·Rigidbody·Collider를 수정하지 않습니다.

The scene is created by **Throw Research > Create Evaluation Scene From Capture**. This copies the complete Ball (including child Sphere collider), Plane, Cube, and light from `TestMode.unity`; the Capture scene is not saved or modified. The Evaluation copy removes only the console logger, clears the recorder's Trial Manager reference, and disables its XRGrabInteractable. Regenerating overwrites Evaluation scene customization, so preserve any changes first.

## Inspector

On **Throw Evaluation**, the manager references Controller Loader, Ball Loader, Replay Adapter, Motion History, Proposed Algorithm, Ball, Ball Recorder, Visualizer, and copied collision environment. The generated scene wires all of these. The default algorithm is `TestBacktrackThrowAlgorithm`, a pipeline test algorithm, not a research algorithm. Replace the assigned component with an existing `IThrowAlgorithm` implementation when available.

Set `controllerCsvPath` and `baselineCsvPath` to the same trial's files. `heldStartTime` must exactly equal a Controller CSV timestamp at which the replay is explicitly declared held. It defaults to -1 and blocks execution until selected. Nothing repairs `xri_select`; the supplied sample has 672 zero values. A run evaluates one explicitly selected held episode through its algorithm release and impact/timeout; it does not infer subsequent Proposed regrabs from Baseline outcomes. The outcome model/visualizer supports multiple segments in any loaded Ball CSV.

On **Controller Replay Adapter**, choose velocity source explicitly:

- `CalculatedWorld`: recorded world pose-difference velocity, default.
- `RuntimeAsRecorded`: recorded XR feature values without automatic zero fallback or coordinate conversion. Establish their coordinate convention before using them for research. CSV does not record whether the XR velocity query succeeded.

### Required held-pose evidence

The supplied Controller CSV does not contain actual XR interactor attach pose, grab initialization, or held Ball pose. Capture uses Near/Far interaction, Ball dynamic attach disabled, and attach ease-in 0.15 seconds. A controller transform is not sufficient to establish its actual attach/held relation. Ball samples are recorded on a different clock cadence (FixedUpdate); their timestamps do not supply exact Ball pose at each Controller sample.

Consequently the supplied sample supports Baseline playback, **but Proposed simulation is deliberately blocked until held-pose evidence is supplied**. No Proposed research CSV is manufactured from an assumed `ballPosition = handPosition`.

Two explicit input options are supported:

1. `SynchronizedPoseCsv`: a separate auxiliary held-pose log with `time,px,py,pz,rx,ry,rz,rw` at the exact Controller timestamps needed until the Proposed algorithm decides. Missing timestamps stop the run without export. No interpolation, nearest future pose, or Baseline flight data is used. This auxiliary input does not change either existing Capture schema; recording it is outside this change.
2. `VerifiedRigidAttach`: independently establish a constant controller-to-ball position/rotation over the selected interval, enter that relation, and enable `rigidAttachVerified`. This is a declaration of verified input, not an automatic calibration. Do not enable it for the supplied sample without evidence, or during unverified ease-in/moving attach behavior.

No Baseline pose/velocity/release result is passed to the algorithm. Choosing a replay interval manually is explicit experiment configuration, not a Proposed release rule. The adapter feeds one row, then invokes the existing algorithm against the bounded history. `ThrowMotionHistory.BeginReplay` clears prior samples; reversed/equal controller timestamps are rejected.

## Physics and output

Evaluation moves the same copied Ball and collision environment to a local Unity Physics Scene before default physics advances them. It uses `PhysicsScene.Simulate(0.02)`; playback speed changes scheduling only, not integration step. Project gravity remains `(0,-9.81,0)` and time scale 1. Ball mass 0.2, linear damping 0, angular damping 0.05, scale 0.15, SphereCollider radius 0.5 (world radius 0.075), materials, layers, interpolation, constraints, collision mode, and Floor MeshCollider are copied. Initial dynamic environment poses are restored on each run. Flight stepping starts at the Proposed decision timestamp; this preserves the timestep but does not claim to reproduce Capture's original fixed-step phase or native smoothing.

ThrowBall applies the OverrideState on the same Rigidbody and synchronizes its Transform before telemetry transitions to released. First flight row contains that state. Subsequent rows come from Unity physics, ending on the first valid Floor collision or the configured timeout. A timeout has no fabricated impact. Replay `time` is source CSV time advanced by simulation time; `fixed_time` is elapsed replay time; `frame` is the Evaluation Unity frame, not a copied Capture frame. Multiple simulated steps in one frame can share `frame`.

Output is `Application.persistentDataPath/ThrowTelemetry/<trial_id>_proposed_ball.csv`. Existing files are protected: move/preserve an earlier result before rerunning the same trial. The 23-column Ball header remains exactly:

```csv
time,fixed_time,frame,sample_interval,px,py,pz,rx,ry,rz,rw,vx,vy,vz,avx,avy,avz,is_held,release_event,impact_event,impact_x,impact_y,impact_z
```

The held row and exact release row can share a timestamp; Ball loading permits nondecreasing time. Controller replay requires strictly increasing time. Baseline segments terminate on regrab or impact. Initial unheld rows before any release are excluded. A recorded release marker is the first observed flight row, not an inferred sub-frame release instant.

`BallTrajectoryData` is shared outcome data; `ThrowEvaluationManager.SetReference` accepts later Reference data. No RMSE, Impact Error, or Precision calculation is implemented or given a placeholder numeric value.

## Validation

Headless validation entry point: `ThrowEvaluationSceneBuilder.CreateAndValidate` in Unity 6000.3.24f1, batchmode. It builds the scene and checks copied Ball physics properties, supplied CSV schemas/counts, two flight segments, first segment regrab termination, second segment impact, causal bounded history, reverse-time rejection, reset, the existing backtrack algorithm, unknown-pose rejection, first flight state, Proposed naming, and CSV export/load round trip. Synthetic contract output lives only in `Temp/EvaluationContractChecks`, never under the research trial folder.

Headless Play Mode integration entry point: `ThrowEvaluationPlayModeChecks.Run` (batchmode without `-quit`; the checker exits Unity). It checks automatic Baseline initialization, segment line creation, no default Proposed result, frozen Ball before simulation, local physics scene isolation, one 0.02 gravity step, actual Floor collision callback/termination, atomic launch telemetry, export/load round trip, and Proposed line creation. This uses an explicitly synthetic Ball initial state and exports only to `Temp/EvaluationContractChecks`. Both checks passed in Unity 6000.3.24f1. Logs: `Temp/ThrowEvaluationValidation.log`, `Temp/ThrowEvaluationPlayMode.log`.

Manual checks:

1. Play the generated scene; verify one cyan release→impact path, one dark release sphere and one ball-sized impact hemisphere. The data still contains two segments; the release→regrab segment is not drawn.
2. Run Proposed with default missing pose/start configuration; verify it reports missing input and creates no research result.
3. Supply verified held input and select its exact Controller start time. Run Proposed; inspect orange trajectory and exported first `is_held=0` row against ThrowState.
4. Confirm Floor collision adds `impact_event=1` and ends recording. Confirm timeout produces a partial trajectory without impact.
5. Repeat at different playback speeds using preserved/removed previous output. Compare positions and velocities by simulation time, not Unity frame number.
6. Run the unchanged Capture Scene on Quest to check the original grab/native release/recording path. XR operation and held-pose equivalence need device validation.

Headless checks establish the tested synthetic physics/collision path, but do not establish rendered appearance, Quest XR behavior, exact recorded held pose, complete controller-to-flight outcome fidelity, or identical Capture/Evaluation trajectories. The supplied trial cannot validate Proposed outcome fidelity until the missing pose evidence is provided.

카메라 조정: 측면은 이전의 반대쪽에서 관찰하며 거리를 10m에서 9m로 줄였습니다. 직교 투영에서는 이동만으로 확대되지 않으므로 Orthographic Size의 여백 계수도 1.18에서 1.12로 줄여 조금 확대합니다. 대각선은 회전·관찰 벡터를 유지하면서 거리 여백 계수를 1.18에서 1.02로 줄여 가까이 관찰합니다. Cube/Plane과 공의 좌표·물리 조건 및 기존 UI 위치는 변경하지 않습니다.

추가 시점 조정: 측면은 반대쪽 측면을 기준으로 수평 8도·높이 3도의 작은 사선 각도를 추가합니다. 대각선은 현재 카메라의 화면 오른쪽으로 0.20m, 전방으로 0.12m 이동합니다. 사용자 시점의 위치는 Controller CSV 첫 sample의 HMD 위치로 고정합니다. Cube·초기 공·Baseline release 위치의 범위는 로드 시 snapshot으로 보관하고, 아래보기 각도와 FOV(기본 90도, 최대 110도)를 화면 비율에 맞춰 보정합니다. Playback에 따라 시점을 이동시키지 않습니다. HMD 기록이 없으면 Cube 주변의 임시 고정 위치를 사용합니다. 이 화면은 실제 HMD 시야의 정확한 복원이 아닌 관찰용 화면입니다.

측면·대각선은 Game의 관찰 화면 위에서 마우스 휠을 올리면 확대, 내리면 축소합니다. 기준 대비 0.3~8배 범위의 줌을 시점별로 따로 유지합니다. 측면은 직교 화면 범위를, 대각선은 같은 관찰 벡터상의 거리를 변경합니다. 사용자 시점은 휠을 무시하며 첫 HMD 위치를 고정합니다. HMD의 roll(좌우 기울기)을 제거해 카메라 오른쪽 축이 바닥과 수평이 되게 합니다. 기록된 좌우 관찰 방향은 유지하고 기존 아래보기·수직 화면 맞춤은 적용합니다. 상단 기존 버튼과 하단 시점 버튼의 배치는 유지합니다.

이번 표시/줌 변경의 Runtime 및 Editor C# 컴파일을 확인했습니다. 기존 Play Mode 검사에 줌, 사용자 시점 줌 무시, 완료 구간 필터, 마커 크기·색, 재생 공 표시 상태 검사를 추가했습니다. 추가된 Play Mode 검사의 실행과 실제 Game 화면의 휠/렌더링 확인은 별도로 필요합니다. 위의 과거 PASS 로그는 이번 변경 전체를 검증한 기록이 아닙니다.

Impact 접촉 좌표는 collision contact offset으로 바닥보다 약간 높을 수 있습니다. 반 구 표시의 중심만 복사된 Floor Plane 표면에 투영합니다. 원래 impact 좌표와 CSV 및 물리 결과는 변경하지 않습니다.

휠 입력은 Input System의 기본 정규화 범위를 그대로 사용합니다. Windows 원시 입력 범위를 사용하는 설정에서만 120으로 나눕니다. 줌 감도는 휠 한 단계당 지수 계수 0.3으로 높였습니다.

### Impact 없는 Proposed 기록 관찰

Proposed가 release 후 impact 없이 끝나면 실제 기록 전체를 주황색 점선으로 표시합니다. Release 구는 표시하고 impact 마커는 생성하지 않습니다. 정상 완료 궤적의 실선·어두운 release 구·impact 반 구와, Baseline의 release→regrab 제외 규칙은 유지합니다. Playback Results에서는 기록 시간에 따라 점선이 늘어나며 공 표시 모델이 움직이고, Show All에서는 공을 숨기고 기록된 선을 전부 표시합니다. CSV에 끝점을 추가하거나 impact를 추정하지 않습니다.

기본 관찰 구도는 유지합니다. 바닥 아래로 계속 낙하한 기록까지 전체 화면에 넣으려면 Play Mode에서 Throw Evaluation Manager의 **Frame Incomplete Trajectory**를 켜고 측면 또는 대각선 시점을 사용합니다. 끄면 기존 관찰 범위로 돌아옵니다. 사용자 시점은 기존 고정 정책을 유지합니다. 이 옵션은 표시·카메라 범위만 바꾸며 물리와 CSV에는 영향을 주지 않습니다.

`FloorImpactAuditChecks.Run`은 복제 프로젝트에서 실제 10개 Attempt를 다시 실행하고 별도 `FA/<실행 ID>/` 아래 진단 CSV만 생성합니다. 기존 CSV의 SHA-256, 독립 Floor 충돌 콜백, 바닥 교차 sweep, 기록 위치 재현, 미완료/완료 표시, Playback/Show All 및 카메라를 검사합니다. `FloorImpactProbe`는 `UNITY_EDITOR`에서만 존재하고 검사 중에만 임시로 부착하며 Scene에 저장하지 않습니다. 연구 결과 폴더를 덮어쓰지 않습니다. 전체 충돌 근거와 미검증 사항은 저장소 루트 `Floor_Impact_Audit_Report.md`를 참고하세요.
