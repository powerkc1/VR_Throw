## 최신: 전체 보기 평균 오차

전체 보기에서 Attempt별 기존 RMSE와 실제 XZ 착지 오차를 각각 동일 가중치로 산술평균한다. 전체 표본을 합친 RMSE가 아니다. N/A·해시 불일치는 제외하고 상세에 유효 개수·제외·각 비교 구간을 표시한다. 양 조건의 유효 Attempt 집합이 다르면 우열 강조를 하지 않는다. 개별 평가는 유지하고 Precision은 기존 묶음 RMS 반경을 사용한다. 현재 B 10개/P 8개이며 아래 전체 보기 N/A 안내는 과거 상태다. 정의·수치·검증·한계는 `Group_Error_Mean_Report.md`를 우선한다.

## 최신: 선 스타일 원복·Hover 애니메이션

선 굵기 축소/테두리/가장자리 전용 셰이더/거리 보정/끝·코너 변경을 취소하고 기존 LineRenderer 굵기·재질·점선을 복원했다. 전체 보기 Hover는 약 0.3초 SmoothStep으로 다른 종류를 불투명도 10%까지 낮추며, 범례의 점·선·글자도 같은 전환을 사용한다. 벗어나면 서서히 복원하고 빠른 Hover 변경은 현재 알파부터 전환한다. 단일 보기/새 입력은 즉시 초기화한다. Precision과 CSV/물리는 유지한다. 아래 가는 선/30% 안내는 과거 상태이며 최신 정의는 `Precision_Visual_Update_Report.md`를 따른다.

## 최신: 선 가시성·범례 Hover·묶음 Precision

가는 색상 중심선/미세한 어두운 테두리/가장자리 보정 URP 재질과 거리별 최소 화면 두께를 연결했다. 전체 보기에서 범례 각 행 Hover는 다른 종류를 불투명도 30%로 낮추며, 벗어나거나 단일 보기로 복귀하면 원복한다. Precision은 각 조건의 실제 Impact 평균점 기준 XZ RMS 반경(m), 분모 N, 최소 유효 2개다. 각 Attempt의 Reference 해시 대응을 검사하며 미완료를 제외한다. 실제 검증값은 B=1.224900771m (10/10), P=0.821297662m (8/10, 004·008 제외)다. 유효 집합이 달라 우열 강조하지 않는다. 단일 선택에서도 Precision은 현재 묶음 통계이며, 통제된 반복 실험으로 입증한 결과가 아니다. 기존 Precision 미구현 안내보다 이 내용이 우선한다. 자세한 정의·파일·검증은 `Precision_Visual_Update_Report.md` 참고.

# 묶음 입력·Attempt 선택·전체 궤적 Replay

## 사용 방법

Game View의 CSV Load에는 다음 두 종류를 모두 입력할 수 있다.

- 묶음: `C:\Users\mompu\AppData\LocalLow\DefaultCompany\VR_Throw\ThrowTelemetry`
- 단일 Attempt: 위 폴더 안의 Controller CSV, Baseline Ball CSV, trial_metadata.json이 들어 있는 Attempt 폴더

묶음은 바로 아래의 Attempt 후보 폴더를 이름순으로 탐색한다. ZIP이나 새 컨테이너 파일은 사용하지 않는다. 하위 폴더 내부에 다시 중첩된 묶음을 재귀적으로 찾지는 않는다. 큰따옴표를 두른 절대 경로와 기존 ThrowTelemetry 기준 상대 경로를 지원한다.

UI 순서는 Reference → CSV Load → **Show All Trajectories** → **Replay**다. Show All Trajectories 옆에 Attempt 드롭다운이 있으며, 긴 목록은 스크롤하고 바깥 클릭/Esc로 닫는다. 처리 중에는 입력·선택을 잠그고 진행 개수를 표시한다. 기본은 처리 후 첫 표시 가능한 Attempt의 단일 보기다. 실제 마우스 조작/화면 가독성은 별도 수동 확인이 필요하다.

## 데이터 준비와 저장

- 여러 Attempt를 동시에 물리 시뮬레이션하지 않는다. 기존 ThrowEvaluationManager의 LoadAttemptAndPrepare를 순차 호출한다. Algorithm C·History·Held pose·release·동일 Ball Rigidbody·Recorder 흐름은 유지한다.
- 묶음 결과는 `Application.persistentDataPath/<묶음 폴더명>_Proposed CSV/<trial_id>_proposed_ball.csv`에 저장한다. 현재 실제 묶음 이름은 `ThrowTelemetry`이므로 결과 폴더는 `ThrowTelemetry_Proposed CSV`다.
- 묶음 결과 폴더에 파일이 이미 있으면 기존 로더로 읽어 재사용한다. 손상된 기존 파일을 자동으로 덮어쓰거나 재생성하지 않는다.
- 새 묶음 결과가 없고 기존 ProposedTelemetry에 같은 ID 파일이 있으면 먼저 검증한 뒤 별도 임시 파일에서 이동해 복사한다. 원본은 수정하지 않는다. 둘 다 없을 때만 기존 Algorithm C/Physics/Recorder로 새 결과를 만든다.
- 단일 Attempt 입력은 호환성을 위해 기존 `ProposedTelemetry` 저장 위치를 유지한다.
- 한 Attempt의 오류는 해당 항목 상태와 알림/Console에 보고하며 다음 항목 처리를 계속한다. 정상 Controller/Ball 두 CSV와 metadata의 기존 검증 계약을 완화하지 않았다. metadata가 빠지면 그 항목은 실행 불가다. 팀원 A의 새 형식은 별도 검토가 필요하다.
- 유효한 Baseline이 있고 Proposed가 없는 항목은 Baseline을 관찰할 수 있다. 오류 항목을 선택하면 이전 Attempt의 데이터/점수를 남기지 않는다.

## 표시와 Replay

- 드롭다운 선택: 선택한 Attempt만 표시하고 기존 개별 평가·개별 Replay를 사용한다.
- Show All Trajectories: 로딩된 모든 Baseline과 Proposed를 표시한다. Reference는 기존 ON/OFF 상태에 따라 한 번만 정적으로 표시한다. 초록/주황/보라 색과 기존 Release·Impact 마커를 재사용한다. 미완료 Proposed는 점선이고 가짜 Impact를 만들지 않는다.
- 전체 보기에서 Replay: 표시 대상 비행의 Release를 각각 경과시간 0초에 맞춰 저장된 Ball 위치를 점진적으로 표시한다. Reference는 항상 정적이다. 알고리즘·Controller Replay·Motion History·물리·Recorder를 실행하지 않는다. 원본 시간을 변경하지 않는다.
- 완료된 비행은 실제 Impact까지, 미완료 비행은 실제 기록 끝까지 표시한다. 전체 종료 시점은 가장 긴 기록에 따른다. 004·008의 기록이 길어 정상 비행이 끝나도 전체 재생은 더 진행할 수 있다. 재생 후 전체 정적 보기로 돌아온다.
- 전체 Replay 도중에도 개별 선택으로 전환하거나 다시 Load할 수 있다. 이전 전체 재생은 중단된다.
- 전체 보기의 평가 패널에는 단일 Attempt 점수를 유지하지 않고 N/A와 개별 선택 안내를 표시한다. Precision 계산은 아직 연결하지 않았다. 폴더를 묶는 것만으로 통제된 반복 실험이나 Precision 계산 자격이 검증되지는 않는다.
- 그룹용 표시 오브젝트는 개별 보기/새 묶음으로 전환할 때 정리한다. 렌더링용 공에는 유효한 물리 Collider/Rigidbody를 추가하지 않는다. 자유 카메라 수동 조작을 보존하며 드롭다운 위에서는 카메라 조작 시작을 막는다.
- 기존 좁은 평가 패널·투명도 조정은 보존했다. 넓은 화면에서는 오른쪽 범례 바로 아래에 배치해 왼쪽의 새 행 때문에 평가 패널까지 아래로 밀리지 않게 했다. 선 굵기/외곽선 등 앞서 추천했던 Line 스타일 추가 변경은 이번 묶음 작업에 포함하지 않았다.

## 변경 파일

- 신규 `EvaluationAttemptGroup.cs` 및 meta: 묶음 탐색·순차 준비·결과 재사용·선택·전체 표시/재생 조정
- 신규 `Editor/EvaluationAttemptGroupChecks.cs` 및 meta: 실제 10개와 별도 합성 폴더를 사용하는 Unity Play Mode 검사
- `ThrowEvaluationManager.cs`: 그룹 컴포넌트 자동 연결, 출력 폴더 연결, 전체 보기 평가 N/A와 관찰 범위 연결
- `BallTrajectoryVisualizer.cs`: 그룹별 표시 키·색·미완료 표시·표시용 Release 시계 재사용, 그룹 리소스 정리
- `EvaluationGameView.cs`: 4행 UI, 그룹/단일 입력 연결, 드롭다운·진행 상태·입력 차단
- 문서: 이 보고서, Evaluation README, GPT_Project_Sync_Latest.md

Scene/Prefab 수동 연결은 필요 없다. TestMode, Algorithm C 계산, ControllerReplayAdapter, BallTelemetryRecorder, CSV schema, Rigidbody/Collider/물리 설정은 수정하지 않았다. 자동 커밋·push도 수행하지 않는다.

## 검증과 제한

분리된 Unity 복제 프로젝트에서 실제 10개 Attempt를 읽었다. 그룹 결과/새 생성 테스트는 복제 프로젝트의 별도 출력 경로를 사용했고 실제 연구 CSV에 생성·수정·삭제·덮어쓰기를 하지 않았다. 실제 묶음 결과 폴더는 사용자가 Game View에서 CSV Load할 때 준비된다.

- Runtime/Editor C# 컴파일 통과
- 실제 10개 결과 재사용/그룹 복사·기본 단일 보기·004/008 미완료 상태 검사
- 전체 21개 Line(20 결과+1 Reference), 색상, 점선, Release 기준 전체 Replay 및 정적 Reference 검사
- 개별 선택 복귀·이전 데이터 제거·평가 N/A/개별 복구·수동 카메라 보존 검사
- 누락 metadata 항목 실패 후 정상 형제 항목의 실제 Algorithm C/Physics/Recorder 신규 CSV 생성 검사
- 재입력 시 기존 파일 해시 보존 및 재계산 없음 검사
- 반복 전체/개별 전환 후 불필요한 Line 표시 오브젝트 정리 검사
- 기존 ReferenceCsvChecks의 실제 10개 Reference·평가·단일 Replay 회귀 검사 통과
- 원본 Controller/Ball/metadata/Reference 및 기존 Proposed 파일 해시 보존 검사

로그는 `Temp/GroupEvaluationChecks/`에 있으며 Unity가 Temp를 정리하면 사라질 수 있다. 기존 SearchDatabase 환경 예외 및 의도된 잘못된 데이터 검사 예외와 테스트 성공 여부를 구분한다.

**미검증:** 실제 Game View 픽셀·팝업 클릭/스크롤·렌더링 프레임 속도/GPU 메모리·XR·Player 빌드. 현재 10개에서 기능 충돌이 없어 전체 Replay를 허용했다. 매우 큰 묶음에서의 성능을 보장하지 않는다. Precision과 반복 실험 조건 검증은 별도 작업이다.
