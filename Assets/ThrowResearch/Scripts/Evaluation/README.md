# Throw Evaluation 사용 안내

개발 변경 이력과 방법·제한 사항은 [통합 개발 문서](../../../../DEVELOPMENT_HISTORY.md)를 참고한다. 아키텍처 기준은 [Handoff](../../../../VR_Throw_Architecture_Handoff.md)다.

## 실행

1. `Assets/Scenes/ThrowEvaluation.unity`를 열고 Play Mode에 진입한다.
2. Reference 입력란에 목표 Ball CSV 파일 경로를 넣고 Enter 또는 잠시 대기해 로드한다. 스위치는 목표 궤적 표시만 제어한다.
3. CSV Load 입력란에 상위 묶음 폴더 또는 단일 Attempt 폴더 경로를 넣는다. 각 Attempt에는 Controller CSV와 `trial_metadata.json`이 필요하다. 같은 ID의 Ball CSV는 Baseline 표시·비교용 선택 입력이다.
4. CSV Load는 초기 B의 State 생성이 비어 있으므로 Controller와 Baseline 분석 자료를 준비한다.
5. 드롭다운은 개별 Attempt, Show All Trajectories는 묶음 전체를 표시한다. Replay는 현재 표시 대상의 기록을 재생하며 Reference는 정적이다.

## 알고리즘 B / State 분석

- 기본 Proposed는 `ProposedBThrowAlgorithm`이다. PoR은 연결된 `XriBaselineThrowAlgorithm`에 위임한다. Live의 Baseline/B는 같은 정책 인스턴스를 사용한다.
- `State Generator`는 비어 있다. `ThrowStateGenerator`는 교체 가능한 추상 연결 지점이며 계산식·가중치·보정·window는 구현하지 않았다. 미연결 Live B는 `XriNative` 결정을 반환한다.
- 두 Scene은 Grip 단독 해제(0.2)를 사용한다. TestMode의 기존 Grab Policy 설정은 Trigger Grab=0, Trigger Reset=1이다. 팀원 A 원격 브랜치에서는 아직 이전 두 버튼 설정을 확인했으므로, 이번 사용자 지시에 따라 기존 설정 항목만 맞췄다. TestMode 기본 실행 모드는 Baseline이다.
- State 생성이 비어 있는 Evaluation은 CSV Load로 Baseline 분석만 준비한다. Proposed를 계산·저장하거나 기존 C/C′ 결과를 B로 재사용하지 않는다. 이후 B 결과 저장 위치는 기존 Proposed 디렉토리 아래 `AlgorithmB`로 분리한다.
- `State Analysis`를 누르면 분석 화면을 열고 닫는다. Attempt/비행 구간별 착지 거리·좌우·앞뒤 오차 정렬, Release 기록 행의 위치·속력·발사각·수평 방향, Controller 속력/방향 그래프, 축을 선택할 수 있는 State 산점도를 제공한다. 목록·산점도 선택은 기존 3D Attempt 선택에 연결한다.
- 분석 v2는 `시점 분석 / 구간 분석 / State 분포` 세 탭과 오른쪽 3D 미리보기를 사용한다. History는 마지막 잡기 시작부터 Baseline Release 기록 시각까지 전체로 고정한다. 흰 Release 선은 고정이며 하늘색 시점/구간만 조절한다. 시간 눈금은 ms다.
- 착지 오차는 대응이 확인된 Reference의 착지점을 사용한다. 좌우/앞뒤는 Reference 발사→착지의 수평 방향을 기준으로 한다. Reference가 없거나 해시가 다르면 오차는 N/A이고, 수평 방향은 월드 +Z 기준으로 표시한다. 미완료/재잡기 구간도 목록에 남기며 착지 오차는 N/A다.
- 기존 C′ 전용 클래스·모델·검사 코드는 제거했다. `AlgorithmBAnalysisChecks.Run`으로 빈 State, Grip 단독 Baseline 위임, 분석 수치, 실제 묶음 로딩·재생과 기존 CSV 보존을 검사한다.

## 조작과 평가

- 우클릭 드래그: 회전. 우클릭+WASD: 이동. Q/E: 하강·상승. Shift: 빠르게. Esc: 조작 해제.
- 오른쪽 평가의 앞 두 행은 개별 오차 또는 전체 보기의 Attempt별 평균이다. Precision은 개별 선택에서도 현재 묶음의 통계다.
- 평가 상세에서 유효 개수·비교 구간·좌표계 제한과 추정 Impact 내역을 확인한다. 추정 Impact는 별도 색상·토글·분리 점수 없이 일반 표시·평가에 포함된다.
- 전체 보기의 범례 Hover는 다른 종류를 서서히 투명하게 하며 계산·물리에 영향을 주지 않는다.

## 경로와 보존

- 기본 루트: `Application.persistentDataPath`.
- Capture 입력: `ThrowTelemetry/<Attempt 폴더>/`.
- 묶음 결과: `<묶음 폴더명>_Proposed CSV/<trial_id>_proposed_ball.csv`.
- 단일 결과: `ProposedTelemetry/<trial_id>_proposed_ball.csv`.
- 같은 PC의 기본 루트 예: `C:/Users/mompu/AppData/LocalLow/DefaultCompany/VR_Throw`.
- Reference는 접근 가능한 임의 위치의 단일 CSV다. metadata의 다른 PC 경로 대신 실제 파일 해시로 대응을 확인한다.

## 주의

현재 Capture의 확인된 부착 관계(상대 위치 0, 상대 회전 identity)를 재현해 Controller world 위치·회전을 Held Ball Pose로 공급한다. 최초 `xri_select=1`에서 알고리즘 입력을 시작하고, 이후 `xri_select=0`인 행도 알고리즘이 결정할 때까지 순차 공급한다. Baseline의 Held·release·flight·impact 기록은 알고리즘 입력이나 실행 조건으로 사용하지 않는다. attach 관계가 바뀌면 이 재현 방식도 갱신해야 한다. Controller의 시간 순서·유효 값 검사와 알고리즘 실패 처리는 유지한다.

실제 Impact가 없는 Proposed의 바닥 통과는 기존 조건을 만족할 때 평가용 메모리 결과에서 접촉점을 추정한다. 원본 CSV·실제 Recorder 충돌 여부·물리는 바꾸지 않는다. 실제 Impact가 있는 결과는 우선 사용한다.

TestMode 환경은 생성 시 복사한 별도 Scene이다. TestMode의 오브젝트 변경은 자동 반영되지 않는다. `Throw Research/Create Evaluation Scene From Capture`는 Evaluation Scene 전체 재생성이므로 기존 설정을 보존하는 환경 전용 갱신 명령으로 사용하지 않는다.

검사는 복제 프로젝트에서 실행한다. 실제 XR 장치의 입력·분리 타이밍·화면 조작과 Player 빌드는 자동 검사와 구분한다.

## 동적 Reference / layoutVersion 2

`attempt_000`부터 시작하는 새 폴더와 `<session>_attempt_NNN_controller.csv`, 같은 ID의 Ball CSV, `trial_metadata.json`을 지원한다. 기존 `<session>_trial_NNN_attempt_NNN` 형식도 계속 검증한다. V2에서는 metadata의 layoutVersion/trialId/sessionId/attempt를 실제 폴더·파일과 대조하며 iteration을 Attempt 번호로 간주하지 않는다.

CSV Load에 `C:/Users/mompu/AppData/LocalLow/DefaultCompany/VR_Throw/memberA_throw_sixty2`를 입력하면 60개를 읽는다. 동적 Reference는 metadata의 파일명으로 Attempt·묶음·세션의 `Reference` 폴더 및 persistentDataPath에서 찾고 SHA-256이 일치할 때 자동 연결한다. Android의 referenceSource 경로가 PC에 존재할 필요는 없다. 자동 탐색에서 찾지 못하면 기존 Reference 입력란으로 실제 파일을 연결한다. 자동 연결은 표시 스위치를 켜지 않는다.

동적 생성된 Reference의 월드 위치·속도와 실제 Impact를 그대로 사용하며 Evaluation에서 새 Reference를 생성하거나 키·팔 길이를 재추정하지 않는다. 서로 다른 동적 Reference의 결과는 기존 해시 대응 기준에 따라 구분한다.

## History 선택 실험 (메모리 전용)

- `State Analysis`를 열면 실제 Release 기준 0ms의 시점 후보를 전체 Attempt/비행 구간에 계산한다. ↑/↓ 또는 왼쪽 이름으로 선택한다. 오른쪽 `선택 / 전체`는 미리보기 범위만 바꾸며 동일한 후보 설정을 공유한다. 오른쪽 3D 미리보기 안에서 우클릭 드래그로 회전하고 우클릭+WASD로 이동한다. Q/E는 하강/상승, Shift는 빠르게, Esc는 조작 해제다. 기존 Game View의 카메라 이동 코드를 재사용한다. X로 닫으면 기존 보기로 돌아간다.
- 0ms는 실제 Ball Release 기록 시각이다. 기본 화면은 해당 Baseline 비행 기록과 State를 그대로 사용한다. 음수 시점에서만 선택 성분을 해당 시각 이하의 마지막 Controller 샘플 `calc_v*`로 교체한다. 기본 발사 위치·회전·각속도는 기록된 Release 값을 유지한다. 시간 입력란에 ms를 입력하고 적용하면 같은 설정을 재현할 수 있다.
- 구간 분석은 양끝을 드래그하고 4개 노드 사이를 선형 연결한 사용자 가중치를 조절한다. 속도는 구간 내 위치 차분 벡터의 Σ(w·Δt·v)/Σ(w·Δt)다. 기본 가중치는 모두 1이며 균등 평균에 해당한다. 각도를 직접 평균하지 않는다. 가중치 그래프 X축 양끝에 선택한 시작/끝 ms를 표시한다.
- 선택을 바꾸면 기존 후보를 폐기하고 같은 상대 시간/구간을 전체에 순차 적용한다. 클릭/드래그 중에는 계산을 지연해 입력을 유지한다. History 부족·0 가중치·Impact 없음은 이유와 N/A로 남긴다.
- 고정 시간 후보를 나열하던 묶음 비교 탭은 제거했다. 구간 분석 오른쪽의 한 열에 현재 설정의 `후보 착지 오차 − 해당 Baseline 착지 오차`를 표시한다. 음수는 개선, 양수는 악화다. 이 열의 행·스크롤은 왼쪽 Attempt 목록과 대응한다.
- 두 실험 탭에서 발사 위치를 과거 선택 시점(구간은 끝 샘플) / 기록된 실제 Release 위치로 바꿀 수 있다. 실제 Release 위치를 쓰면 기록된 Release 회전, 과거 위치를 쓰면 선택 샘플 회전을 사용한다. 각속도는 기록된 Release 값을 유지한다. 속력·상하각·수평 방향은 각각 해당 Attempt의 기록된 Baseline 발사 값으로 고정할 수 있다. 고정을 해제한 성분은 선택 시점/구간의 후보 값을 쓴다. 원래 Controller 그래프는 고정 여부와 무관하게 기록 그대로 표시한다. 이 선택은 오프라인 변수 통제용이며 Live B 알고리즘의 입력 계약을 바꾸지 않는다.
- State 분포에서는 History 그래프를 제거했다. 점과 Baseline 평가표는 계속 기록된 Baseline 자료만 사용한다. 임시 후보를 추가/합산하지 않는다. Target은 착지 오차 계산에만 쓰고 후보 State 생성에는 사용하지 않는다.
- `HistoryCandidateSimulation`은 Ball과 환경의 물리 설정을 복제한 별도 PhysicsScene을 사용한다. 기존 ThrowBall의 Override 실행을 재사용하며 모든 Recorder는 비활성화한다. 궤적·착지는 메모리에만 존재하고 CSV를 생성하지 않는다. 기존 평가용 바닥 접촉 추정 처리는 동일하게 사용한다.
- `ProposedBThrowAlgorithm`의 State Generator 슬롯은 여전히 비어 있다. 이 실험 설정을 Live B에 자동 설치하거나 보정 규칙으로 확정하지 않는다.
