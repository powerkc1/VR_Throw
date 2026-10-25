# Evaluation UI 수정 및 알림 목록

작업 3-A 갱신: 이제 Reference 경로 입력 후 Enter/0.5초 대기로 실제 CSV를 로딩하고 OFF/ON으로 보라색 궤적을 표시한다. 경로 수정/X는 이전 데이터를 제거한다. 새 알림은 Reference CSV 불러오기 완료(초록), 해시 일치(초록), 해시 불일치/대응 미확인(노랑), Reference CSV 경로·형식·읽기 오류(빨강)다. 해시 불일치이면 ON을 막는다. Reference ON 재생은 각 궤적 Release=0 표시 시계다. 아래 Reference 로딩 미구현 설명은 과거 기록이며 최신 상세는 `Reference_3A_Report.md`를 우선한다. 정량 평가는 여전히 미구현이다.

2026-10-25. 이 문서가 이전 Game View 보고서의 Reference 버튼·번호 알림·상시 알림 설명보다 우선한다.

## 최종 3행 UI / A시안 Impact 반영

색상 후속 수정: **원형 테두리와 X 모두 해당 궤적의 원래 초록색/주황색**으로 표시한다. Release 구는 기존 어두운 색을 유지한다. 아래 Impact가 어둡다는 이전 설명보다 이 규칙을 우선한다. 최종 색상까지 Runtime/Editor 컴파일 및 복제 프로젝트 Play Mode 검사를 통과했다. 실제 픽셀 검사는 별도로 수행하지 않았다.

상단은 **Reference → CSV Load → Replay** 세 행으로 정렬한다. 조작부 폭/높이/간격을 통일하고 Reference/Attempt 경로와 X의 열도 일치시킨다. Reference는 기존 스위치와 OFF/ON 상태를 유지한다. **Show All 버튼을 제거**하고, CSV Load 완료 후 전체 궤적을 표시한다. Replay가 끝나면 정적으로 전체 궤적을 남기고 흰색 `재생 완료.` 알림을 표시한다. 내부 ShowAll API는 진단용으로 유지하지만 Game 뷰에는 버튼이나 별도 알림을 두지 않는다. 아래 초기 버튼 이름 Load/Playback Results는 각각 CSV Load/Replay로 읽는다.

실제 impact가 있는 경우 A시안의 **평면 원형 테두리 + X**를 사용한다. 원과 X는 해당 release 구와 동일한 어두운 색이며, 외경은 기존 공 지름 약 0.15 world unit을 유지한다. 반 구는 제거한다. 시각화용 삼각형 Mesh만 생성하며 Collider/Rigidbody는 없다. 표시 anchor는 기존과 같이 실제 contact 좌표를 Floor 평면에 투영한 위치이고, mesh만 1mm 띄워 z-fighting을 방지한다. 실제 CSV의 impact 위치나 공의 물리 크기·환경은 변경하지 않는다. 004·008 등 실제 impact 없는 결과에는 표시를 만들지 않는다.

이 절이 아래 Show All 버튼 및 자동 재생 완료 미구현에 관한 과거 설명보다 우선한다.

검증 완료: Runtime/Editor 컴파일, 복제 프로젝트 Play Mode의 실제 10개 CSV 재사용·재생, Replay 자동 종료 후 전체 표시, 3행/입력란 정렬(480/640/1280/1920 폭), 평면 Ring/X mesh 형상·위쪽 normal·공 지름·release와 같은 색 및 Floor anchor 검사를 통과했다. 기존 작업 1/Algorithm C 회귀 검사도 통과했으며 보호 대상 46개 파일의 해시는 동일하다. 실제 Game 뷰에서의 색·두께·가독성, 마우스 조작감 및 Player 빌드는 미검증이다. 변경한 실행 코드는 EvaluationGameView, BallTrajectoryVisualizer, ThrowEvaluationManager이며 관련 Editor 검사와 README/이 문서를 갱신했다. 이번 3행/마커 작업에서 Scene·Capture·물리·알고리즘 소스·원본 CSV는 수정하지 않았다.

## UI 변경

- 일반 실행 버튼은 Load / Playback Results / Show All 세 개다. Reference는 Reference 글자 + 둥근 스위치 + ON/OFF 글자로 표시한다. 실제 Reference 데이터가 없으면 OFF·비활성이다.
- Attempt 폴더 경로와 Reference CSV 경로 각각 옆에 X를 둔다. X는 해당 입력 문자열만 지우고 같은 입력란에 포커스를 돌린다. 파일 삭제·기존 결과 삭제·로딩 실행은 하지 않는다.
- Reference 경로는 **CSV 파일 경로**를 받을 준비만 했다. 현재 텍스트 입력/지우기는 가능하지만 파일 로딩·검증·평가는 작업 3에서 연결한다. Reference On/Off는 향후 로드된 데이터의 표시만 제어한다.
- 알림 번호·접두어를 제거하고 짧은 문장만 표시한다. 기본 5초 뒤 사라지고 최신 3개만 화면에 나온다. 재생 배속과 독립인 unscaled time을 사용한다. 시작 시 안내 알림은 생성하지 않는다.
- 알림과 Baseline/Proposed 라벨은 모든 GUI 상태의 색/배경을 동일하게 처리한다. 툴팁을 제거하고, 범례는 카메라 클릭을 막지 않는 수동적인 표시로 둔다. `점선: 미완료 Proposed` 문구도 제거했다. 미완료 점선 자체와 실제 impact 마커 규칙은 그대로다.

## 버튼별 전체 알림

각 항목은 해당 조건이 발생한 경우에만 표시한다. 메시지가 한 번에 모두 나타나는 것은 아니다. 세부 예외·경로·입력 대응 수치는 기존 Console/Status/보고서에 유지한다.

### Load

| 색 | 실제 알림 문구 | 조건 |
|---|---|---|
| 빨강 | Attempt 폴더 경로를 입력해 주세요. | 경로 입력 없음 |
| 빨강 | CSV 경로 또는 파일 오류. | 폴더/파일 없음 |
| 빨강 | CSV 접근 권한 오류. | UnauthorizedAccessException |
| 빨강 | CSV 또는 metadata 형식 오류. | CSV header/수치/순서/파일 대응/metadata 검증 실패 |
| 빨강 | CSV 읽기·저장 실패. | 기타 IOException: 잠금·IO·저장·보호 검사 등 |
| 빨강 | Replay 실행 조건 오류. | 알고리즘 연결/설정·물리 실행 조건 등 InvalidOperationException |
| 빨강 | 처리 중 오류 발생. | 위 분류 외 예외 |
| 빨강 | Replay 입력 부족 · CSV 미생성. | 실행 도중 Held pose/History 등 입력이 유효하지 않음 |
| 빨강 | Replay 실행 실패 · CSV 미생성. | 실행 도중 그 밖의 실패 |
| 흰색 | Replay 계산 중. | Controller 순차 Replay 시작 |
| 흰색 | 비행 계산 중. | 실제 Release 결정 후 Rigidbody 비행 시작 |
| 흰색 | Release 판단 0개. | Controller 기록이 끝날 때까지 알고리즘이 Release를 결정하지 않음. 이 경우 CSV는 생성하지 않으며 기존 InputUnavailable 분류를 유지 |
| 초록 | CSV 불러오기 완료. | Baseline/입력 읽기 완료 |
| 초록 | Replay 완료 · Proposed Ball CSV 생성. | 새 Proposed CSV 저장 완료. Floor impact 완료와 동일한 의미는 아님 |
| 초록 | 기존 Proposed Ball CSV 불러오기 완료. | 기존 결과를 보존하고 재사용 |
| 노랑 | 일부 입력 대응 불가. | 기존 검증에서 과거 pose 없음/상태 불일치 등 대응 제한 발견 |
| 노랑 | Floor impact 미검출. | 결과에 실제 Floor impact 없음. 미완료 점선 유지 |
| 노랑 | 알고리즘 투척 취소 · CSV 미생성. | Algorithm C Cancel |

기존 결과를 Load 내부에서 정적으로 표시하는 과정에는 별도의 Show All 알림을 만들지 않는다. 이렇게 해서 한 번 누른 버튼과 관계없는 메시지를 줄였다.

### Playback Results

- 흰색: `재생 시작.`
- 재생 설정/CSV 재로딩 등이 실패하면 Load 표의 공통 오류 분류를 사용한다. 예: 잘못된 재생 속도는 `Replay 실행 조건 오류.`. 내부 예외의 실제 원인은 Console에 남는다.
- 필요한 데이터가 없거나 계산 중이면 버튼을 비활성화한다. 이 경우 클릭이 실행되지 않아 별도 알림은 없다.
- 자동 `재생 완료` 알림은 이번에 추가하지 않았다. 기존 Playback 실행 동작을 유지한다.

### Show All

- 흰색: `전체 궤적 표시.`
- 데이터 없음/계산 중에는 비활성화하며 별도 알림을 만들지 않는다.

### Reference 스위치

- 실제 데이터가 연결된 이후 흰색: `Reference 표시.` / `Reference 숨김.`
- 현재는 미연결 상태이므로 스위치는 OFF·비활성이고, 클릭 알림도 발생하지 않는다. 미연결 표시 요청 API가 별도로 호출되면 흰색 `Reference는 아직 연결되지 않았습니다.`를 반환한다.
- Reference 경로 오류/로딩 완료/평가 완료 메시지는 **아직 구현하지 않았다**. 작업 3의 실제 로더에 맞춰 연결해야 한다.

경로 입력과 X는 알림을 만들지 않는다. Reference 입력 중에도 기존 카메라 입력 차단을 유지한다.

## TestMode 환경과의 관계

현재 Scene Builder의 `Copy`는 TestMode의 최상위 `Ball`, `Plane`, `Cube`, `Directional Light`를 Instantiate하여 별도 ThrowEvaluation Scene에 저장한다. 생성 시점의 물리 환경을 복사한 것으로 **TestMode Scene을 실행 시 불러오거나 자동으로 동기화하는 구조는 아니다**. XR Rig/입력/Trial 관리 등 Live Scene 전체를 가져오지 않는다. Ball의 물리 조건은 유지하면서 Evaluation에 불필요한 Live 연결 일부를 제거한다.

팀원 A가 TestMode에서 Transform/Collider/Rigidbody/배치·오브젝트를 바꾸면 기존 ThrowEvaluation에는 자동 반영되지 않는다. 공유 Material/Mesh 에셋 변경은 참조를 공유하므로 양쪽에 영향을 줄 수 있고, ProjectSettings의 중력/timestep은 같은 프로젝트 공통 설정이라 양쪽에 적용된다. Scene 오브젝트 변경과는 구분해야 한다.

현재 메뉴 `Throw Research/Create Evaluation Scene From Capture`는 일부 환경만 갱신하는 기능이 아니라 **ThrowEvaluation.unity 전체를 다시 생성·저장**한다. 기존 Evaluation의 사용자별 설정·연결·추가 오브젝트를 보존하는 안전한 환경 업데이트 명령으로 간주하면 안 된다. 생성 도구가 이름으로 찾는 네 오브젝트 이외의 새 환경 요소는 자동 수집하지 않는다.

따라서 현재는 팀원 A와 환경 변경 내용을 합의한 뒤 변경된 환경을 선별 반영하고 물리 설정을 대조해야 한다. 자동 동기화/환경 전용 갱신 도구는 이번에 추가하지 않았다. 두께 있는 바닥 적용도 양쪽 Scene에 동일하게 반영할 별도 후속 작업이다.

## 검증 범위

커밋 전 최종 점검(2026-10-25): 원격 참조를 fetch한 시점에 origin/main과 현재 추적 브랜치에서 미반영 커밋이 없었다. 미해결 index 충돌·충돌 마커·중복 Assets GUID·신규 C#의 누락 meta를 발견하지 않았다. 최종 원/X 색상 포함 Game View 검사와 실제 10개 Attempt의 작업 1/Algorithm C 회귀 검사가 통과했다. 보호 대상 46개 파일의 해시는 유지됐다. 기존 004·008 물리 통과와 Reference 평가 미구현은 이번 커밋의 새로운 회귀 오류로 취급하지 않는다. 환경 갱신 시에는 Scene 동기화뿐 아니라 새 Floor 표면에 대한 표시 평면 설정도 함께 검토해야 한다. 수동 Game 뷰·XR·Player 빌드 검증은 별도다. Unity SearchDatabase 시작 오류도 기존 환경 제한으로 남아 있다.

Runtime/Editor C# 컴파일 및 복제 프로젝트의 Game View Play Mode 검사를 통과했다. 경로별 독립 지우기/입력 포커스 상태, 알림 만료 경계, Release 0개 중립색 분류, 입력란/X 배치, 기존 10개 결과 재사용·신규 테스트 CSV 생성·파일 보존을 확인했다. 보호 대상 46개 파일의 SHA-256 변경은 0개다. 실제 OS 입력 포커스/클립보드·hover·스위치 모양은 headless 검사로 픽셀 검증하지 못하므로 수동 Game 뷰 확인이 필요하다. 물리·CSV 계약·알고리즘 계산은 수정하지 않았다. 기존 Editor SearchDatabase 시작 오류는 테스트 결과와 별개로 남아 있다.
