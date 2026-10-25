# 작업 3-A — Reference CSV 로딩 및 세 궤적 표시

2026-10-25. 정량 평가·알고리즘/물리 변경 없이 Reference 로딩과 시각화만 연결했다.

## 사용 방법

1. ThrowEvaluation Play Mode의 Reference 행에 **단일 CSV 파일 경로**를 입력한다. 큰따옴표로 둘러싼 절대 경로와 프로젝트 기준 상대 경로를 지원한다. Enter를 누르거나 입력을 멈춘 뒤 약 0.5초 기다리면 로딩한다. 새 버튼이나 파일 선택창은 추가하지 않았다.
2. 성공하면 기본 OFF 상태로 Reference 스위치가 준비된다. ON은 보라색 궤적/마커를 표시하고 OFF는 Reference만 숨긴다. 실제 파일과 선택된 Attempt의 referenceSha256이 다르면 경고와 함께 OFF·비활성 상태로 두어 정상 대응으로 취급하지 않는다.
3. Reference를 먼저 로드하거나 Attempt를 먼저 로드해도 된다. Attempt를 변경하면 기존 Reference의 해시를 새 metadata와 다시 대조한다. 같은 파일이면 재입력할 필요가 없고, 불일치이면 즉시 숨긴다. metadata가 없거나 해시를 확인할 수 없으면 대응 미확인 상태이며 Reference 단독 관찰은 허용하되 대응이 검증됐다고 표시하지 않는다.
4. Reference 경로를 수정하는 순간 이전 Reference를 지운다. X도 입력 문자열/기존 Reference/표시/해시 상태를 지우고 입력 포커스를 돌린다. 잘못된 Reference 파일은 Baseline/Proposed를 지우거나 실행 중인 알고리즘을 취소하지 않는다.
5. Reference는 Replay와 무관한 **정적 목표 궤적**이다. ON이면 전체 궤적·Release/Impact 마커를 즉시 표시하고, OFF이면 Reference만 숨긴다. Reference 공은 움직이지 않는다.
6. Replay는 기존 Baseline/Proposed 시간 흐름을 유지한다. Reference ON/OFF는 재생 시작 위치·진행 위치·종료 시점을 바꾸거나 재시작하지 않는다. 재생이 끝나도 Reference 표시 상태를 유지한다. Reference를 위해 Algorithm C나 Physics를 다시 실행하지 않는다.

원본 `time`, `fixed_time`, `frame`, 위치, 속도와 파일은 변경하지 않는다. 아래 최초 검증 기록의 Release 정렬/Reference 점진 재생 항목은 위 후속 변경으로 대체됐다.

## 실제 Reference와 metadata

파일: `20261009_210618_398_a50dec75e14540ed936c470992686a2c_reference_ball.csv`

- 기존 Ball CSV 23열, 55개 데이터 행.
- 첫 행 release 1회, 마지막 행 impact 1회, Held 행 0개.
- Release→Impact 시간: 1.0424344000002748초.
- SHA-256: `76608fbc2958e70deff9366470d65db5b54d4f591c5123724d243206b8edb9c7`.
- **Attempt 001~010의 실제 metadata를 각각 읽었으며 모두 위 해시와 일치했다.** `referenceSource`의 다른 PC 경로는 열거나 의존하지 않았다.
- Reference는 팀원이 가능한 overhand throw 초기 State로 생성한 목표 궤적이며 참가자의 실제 투척 기록으로 간주하지 않는다.

로더는 기존 BallCsvLoader의 숫자/쿼터니언/시간 순서/이벤트 binary 검증을 재사용하며, Reference의 23열·Held 없음·단일 release→impact 구조를 추가로 검사한다. 파싱과 SHA 계산 동안 파일을 읽기 공유로 잠가 같은 바이트에서 데이터와 해시를 얻는다. 임의 변환·누락 행 보정·가짜 이벤트 생성은 없다.

## 변경 파일

| 파일 | 내용 |
|---|---|
| Assets/ThrowResearch/Scripts/Evaluation/BallCsvLoader.cs | 기존 파서 재사용, Reference 이벤트/구조 검증 및 동일 파일 SHA 계산 |
| Assets/ThrowResearch/Scripts/Evaluation/ThrowEvaluationManager.cs | Reference 독립 상태, 로드/해시 검증, Attempt 변경 재확인, OFF/ON, 기존 Baseline/Proposed Replay 시계 유지 |
| Assets/ThrowResearch/Scripts/Evaluation/EvaluationGameView.cs | 기존 경로·Enter/입력 대기·X·스위치 연결, 보라색 범례/알림 |
| Assets/ThrowResearch/Scripts/Evaluation/BallTrajectoryVisualizer.cs | 기존 Reference 슬롯 재사용, Replay와 독립된 Reference 전체 표시 및 보라색 기본값 |
| Assets/Scenes/ThrowEvaluation.unity | referenceColor 한 항목만 보라색으로 변경. Scene 참조·물리는 그대로 |
| Assets/ThrowResearch/Scripts/Evaluation/Editor/ReferenceCsvChecks.cs 및 .meta | 실제 파일/10개 Attempt와 독립된 검증 fixture를 사용하는 Play Mode 검사 |
| README, Evaluation_UI_Notifications.md, GPT_Project_Sync_Latest.md | 최신 사용법·구현 범위 반영 |

TestMode, Algorithm C, ControllerReplayAdapter, Held pose 정책, ThrowBall, BallTelemetryRecorder, Proposed 저장 방식과 물리/프로젝트 설정은 변경하지 않았다. Reference·Controller·Baseline·기존 Proposed 원본은 읽기만 했다. 기존 GUID는 유지하고 새 검사 파일에만 meta를 추가했다.

## 시각화와 좌표계

Baseline 초록 / Proposed 주황 / Reference 보라색. Reference도 기존 어두운 Release 구와 원래 궤적 색의 평면 원형 테두리+X Impact 표시를 재사용한다. 마커는 표시용이고 Collider/Rigidbody가 없다. 기존의 접촉점 Floor 투영/1mm 표시 offset만 유지하며 궤적 위치는 보정하지 않는다. 004·008 Proposed는 미완료 점선 및 Impact 표시 없음 상태를 유지한다.

실제 Reference Release는 (-1.359, 1.8, -0.377), impact contact는 약 (-1.359, 0, -8.39984)다. 현재 복사된 Floor의 y=0 및 X/Z -25~25m 범위에 들어간다. 명백한 바닥 위치 충돌은 발견하지 않았으나, **서로 다른 실행의 world 원점/환경 보정이 동일했다는 사실까지 이 CSV와 해시만으로 입증되지는 않는다.** 임의로 위치를 맞추지 않았다.

## 검증과 작업 3-B 전 확인 사항

실제 CSV 및 10개 Attempt를 이용한 복제 Unity Play Mode 검사에서 55행/이벤트/해시, 세 경로·마커, OFF/ON, Release=0 시계, 점진적 재생/정적 종료, 경로 변경/X/잘못된 파일/잘못된 이벤트·숫자·시간·해시, 새 Attempt에서의 대응 확인을 통과했다. Reference 로딩/표시 중 알고리즘·기록기가 실행되지 않고 물리 Ball 위치가 유지되는 것도 확인했다. 자유 카메라를 수동으로 움직인 뒤 Reference를 켜도 시점이 되돌아가지 않았다.

최종 Runtime/Editor 컴파일 및 기존 회귀 검증 결과는 아래 완료 기록에 덧붙인다. 실제 Game 뷰 픽셀·OS 입력·XR·Player 빌드는 미검증이며, 기존 SearchDatabase 시작 오류와 부정 테스트의 의도된 오류 로그를 전체 무오류로 표현하지 않는다.

작업 3-B에서 정해야 할 것은 평가용 시간 대응/대상 flight·평가 구간·좌표계 근거 및 004·008의 미완료 처리다. Reference 정적 표시는 평가용 시간 대응이나 RMSE 정의를 대신하지 않는다. `ReferenceMatchesAttempt == true`가 검증된 대응이며 null은 미확인, false는 불일치다. RMSE/Impact Error/Precision·초기 ThrowState 비교는 구현하지 않았다. 10개 Attempt를 Precision용 반복 실험 데이터로 간주하지 않는다. 바닥 Collider 통일은 팀원 A와의 별도 후속 작업이다.

## 자동 검사 완료 기록

Runtime/Editor 컴파일 및 기존 작업 1/Algorithm C 회귀 검사 PASS. 보호 대상 48개 SHA-256 변경 없음.

# Reference 3-A native verification

Actual Reference: C:\Users\mompu\Desktop\20261009_210618_398_a50dec75e14540ed936c470992686a2c_reference_ball.csv

SHA-256: 76608fbc2958e70deff9366470d65db5b54d4f591c5123724d243206b8edb9c7

Samples: 55; release=1; impact=1; held=0; duration=1.0424344000002748s.

|Attempt|metadata SHA-256 match|Active lines|Proposed impact|Release-aligned replay|
|---|---|---:|---|---|
|001|true|3|True|true|
|002|true|3|True|true|
|003|true|3|True|true|
|004|true|3|False|true|
|005|true|3|True|true|
|006|true|3|True|true|
|007|true|3|True|true|
|008|true|3|False|true|
|009|true|3|True|true|
|010|true|3|True|true|

World-coordinate evidence: release=(-1.359000, 1.800000, -0.377000), impact=(-1.359000, 0.000000, -8.399840), Floor bounds=Center: (0.00, 0.00, 0.00), Extents: (25.00, 0.00, 25.00). Contact is on the copied floor, within X/Z range. No transform correction applied; identical session origin is not proven by these CSVs alone.

PASS: real data schema/events/hash; all 10 metadata checked; Reference-first and Attempt switching; matching/mismatching association; three paths/markers; ON/OFF; release-zero independent clocks; progressive playback/static completion; path edit/X/debounce; bad format, flags, NaN, order and hash; no algorithm/physics run; manual camera; original file hashes. Headless Game pixels, OS input, XR and Player build are unverified.

## 후속 검증 — Reference 정적 표시

Reference를 Replay에서 분리한 뒤 실제 10개 Attempt로 Unity headless Play Mode 검사를 다시 통과했다. Replay 시작/중간/종료에 Reference 55개 점과 Release/Impact 마커가 유지되고 움직이는 Reference Ball은 숨겨진다. ON/OFF 전환은 Baseline 재생 시각과 궤적 진행량을 유지하고, Reference 표시 여부와 무관하게 기존 재생 시작/종료 시점을 사용한다. 정상 8개 및 미완료 004·008 표시, 원본 CSV 해시 보존 검사도 통과했다. Runtime/Editor C# 컴파일 통과. 실제 Game View 픽셀/마우스 입력은 미검증이며 기존 Unity SearchDatabase 환경 예외는 별개로 남아 있다. 로그: `Temp/ReferenceWork3A/Static-Reference.log`, 보고: `Temp/ReferenceWork3A/Static-Reference-Report.md`.
