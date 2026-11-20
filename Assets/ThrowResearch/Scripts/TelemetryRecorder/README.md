# TestMode 피험자 반복 실험

`TestMode.unity`의 `ThrowTrialManager`가 Reference 표시, 피험자 안내, 녹화 활성화,
착지 종료, 대기, 공·받침대 복원과 반복 횟수를 관리합니다.
씬을 다시 로드하지 않으며 XR Origin과 HMD/컨트롤러 추적 객체를 유지합니다.

## 기본 흐름

```text
Reference 선택 및 표시
  → 공을 오른손으로 잡기 (기본 Grip + Trigger)
  → 안내: A 버튼으로 녹화 활성화 / 공: 노랑
  → A 버튼: Controller + Ball 기록 시작 / 공: 빨강
  → 안내된 궤적을 따라 투척 / 공: 파랑
  → Floor 충돌: CSV 저장 / 공: 초록
  → 3초 대기
  → 같은 공과 받침대를 초기 상태로 복원
  → 다음 시행
  → 정상 착지 시행 10회 완료: 종료 안내
```

반복 횟수와 대기 시간은 Manager의 `Repetition Count`, `Next Trial Delay`에서 설정합니다.
녹화 시작 전 A 버튼은 공을 잡은 경우에만 처리합니다. 녹화 중 A를 다시 눌러도 녹화가 종료되지 않습니다.
Floor 충돌 판정은 기존 Ball Recorder의 `Valid Impact Layers`를 사용합니다.

TestMode 공은 `Continuous Dynamic` 충돌 검사를 사용합니다. 작은 공이 한 물리 프레임 사이에
얇은 Floor를 통과하는 Discrete 관통 현상을 방지하기 위한 설정입니다.
XRI의 플레이어 CharacterController 충돌 무시는 유지하며 Floor 충돌에는 적용하지 않습니다.
Ball Recorder는 `OnCollisionEnter`와 `OnCollisionStay`를 모두 확인하되, 실제 Release 이후의
유효한 Floor 접촉을 한 번만 기록합니다. 놓기 전에 시작된 접촉도 놓은 뒤 정상 처리됩니다.

녹화 전에 공을 놓으면 CSV 없이 같은 시행을 다시 준비합니다.
`Max Flight Seconds` 내 착지하지 못하면 부분 CSV를 저장하고 같은 시행을 다시 진행합니다.
`Max Recording Held Seconds` 동안 녹화만 켜고 공을 놓지 않아도 부분 기록을 저장하고 재시도합니다.
정상 착지만 반복 완료 횟수에 포함합니다. 시행 중간 종료는 `interrupted`로 저장합니다.
비행·대기·세션 완료 상태에서는 재잡기를 막고, 이 실험 공은 지정된 오른손 Interactor로만 선택할 수 있습니다.

## Reference 선택

세션 시작 시 다음 우선순위로 하나를 선택하고, 같은 세션의 모든 반복에서 고정합니다.

1. `Reference Csv`: Inspector에 지정한 CSV TextAsset.
2. `Reference Csv Path`: 절대 경로 또는 `persistentDataPath/ThrowTelemetry` 기준 상대 경로.
3. 기기의 `persistentDataPath/ThrowTelemetry/Reference` 하위에서 수정 시각이 가장 최신인 `*_ball.csv`.
4. 기기에 저장된 Reference가 없으면 `Bundled Reference Fallback`.

최신 파일을 기본값으로 사용하려면 `Reference Csv`는 None, `Reference Csv Path`는 빈 값으로 둡니다.
기본 fallback은 기존 Generator에서 실제 저장한 Reference CSV를 프로젝트에 함께 넣은 것입니다.
새 Quest 설치에도 기준 궤적을 표시할 수 있으며, 기기의 Reference 파일이 있으면 해당 파일이 우선합니다.
이미 선택한 Reference는 중간에 파일이 추가되어도 바뀌지 않습니다.

Reference는 실제 릴리스와 충돌이 포함된 **한 번의 완전한 비행**이어야 합니다.
충돌 없는 시간 제한 CSV, 여러 비행이 섞인 파일, 역순 시간이나 잘못된 좌표는 거부합니다.
명시적으로 지정한 파일이 잘못되면 다른 파일로 자동 대체하지 않고 오류 안내를 표시합니다.
플레이 중 Manager의 `Restart Experiment Session` 컨텍스트 메뉴로 Reference를 다시 선택하고 새 세션을 시작할 수 있습니다.
공을 잡고 있거나 녹화 중일 때는 이 메뉴가 새 세션을 시작하지 않습니다.

## 표시 및 좌표

CSV 위치를 기존 씬의 world 좌표 그대로 표시합니다. Reference를 사용자가 서 있는 위치에 자동 정합하거나
궤적을 회전·이동하지 않으므로, Reference를 만든 환경과 TestMode의 환경 좌표를 맞춰야 합니다.

착탄 표시는 CSV의 마지막 공 중심 위치가 아닌 `impact_x/y/z` 접촉점을 사용합니다.
표시용 원기둥과 바닥 영역은 해당 X/Z 위치의 실제 Floor 표면으로 내려 배치합니다.
CSV 궤적이나 측정된 착탄 데이터는 수정하지 않습니다. 다른 바닥 Layer를 쓰면 표시 컴포넌트의 `Ground Layers`를 맞춰야 합니다.
`Trial Reference`에는 궤적 선, 반투명 원기둥, 중심에서 가장자리로 흐려지는 원형 바닥 영역이 있습니다.
이 표시는 Collider/Rigidbody가 없고 실험 공의 물리에 영향을 주지 않습니다.
`TrialReferenceDisplay`에서 원기둥 높이·반지름, 바닥 영역 반지름을 설정합니다.
바닥 영역은 안내용이며 명중 판정이나 점수 계산에 사용하지 않습니다. 기본 바닥은 수평 Floor입니다.

`Participant Guidance`는 공 근처의 고정 위치에 있는 World Space Canvas입니다.
HMD 위치를 향하도록 수평 회전하며, 안내 위치는 해당 오브젝트 Transform에서 조정합니다.
나눔고딕의 실제 안내 글자를 정적 TMP atlas로 묶어 Quest에서 OS 폰트에 의존하지 않고 표시합니다.
폰트 원본과 OFL 라이선스는 `Assets/ThrowResearch/Fonts`에 있습니다.
안내 문구를 바꾸면 추가 글자가 폰트 atlas에 포함되어 있는지도 확인해야 합니다.

## 세션 시작 테스트 투척과 Reference 생성

`ThrowTrialManager > Session calibration and reference launch`의 `Calibrate Before Scenario`가 기본으로 켜져 있습니다.
기존 Reference CSV 설정은 이 모드에서 읽지 않습니다. 매 세션은 다음 순서로 시작합니다.

1. `Calibration Target`의 원기둥·바닥 영역만 표시합니다. Reference 궤적 선은 비웁니다.
2. 피험자가 공을 잡고 A로 녹화를 활성화한 뒤 타겟을 향해 테스트 투척을 합니다. 테스트에는 기존 Baseline을 사용합니다.
3. 공을 잡은 순간부터 Release까지 Controller CSV와 동일한 컨트롤러 Transform을 관측합니다. 최고 높이의 **3차원 위치**와 Release 순간의 **3차원 위치**를 저장합니다. 짧은 motion-history 창으로 Peak를 제한하지 않습니다.
4. 정상 착탄과 저장이 끝나면 같은 공을 두 위치의 3차원 산술 중간점으로 옮깁니다. 이 위치에서 `Reference Launch Velocity` / `Reference Launch Angular Velocity`를 적용하고 실제 물리 비행을 기록합니다.
5. 실제 Floor impact로 CSV가 완성되어 파싱된 경우에만 궤적 선을 표시하고 시나리오 첫 구간을 시작합니다. 테스트 투척과 Reference 생성은 본 실험 횟수에 포함하지 않습니다.

초기 속도는 Generator와 같은 선속도(m/s)·각속도(rad/s) 설정입니다. **여기서는 두 벡터 모두 world 좌표**입니다.
질량을 곱한 운동량/Impulse 입력이 아니며, 타겟 적중을 위해 자동으로 벡터를 수정하지 않습니다.
기본값 `(0, 3, -8)`은 현재 TestMode의 -Z 방향 발사입니다. 타겟과 궤적을 맞추려면 실험자가 벡터를 설정해야 합니다.
타겟 마커는 테스트 투척 전에는 설정한 위치를 사용하고, Reference 생성 후에는 새 CSV의 실제 탄착 지점으로 이동합니다.
원기둥과 바닥 영역 모두 생성 CSV의 impact_x/y/z를 기준으로 표시하며 궤적 선도 실제 기록을 사용합니다.
벡터와 타겟은 세션 시작 시 확정합니다. `Reference Flight Timeout` 내 실제 충돌이 없으면 부분 CSV를 보존하고 Error로 중단합니다.
완성되지 않은 Reference로 본 실험을 시작하지 않습니다.

테스트 투척에서 시간 초과·범위 이탈이 발생하면 데이터를 보관하고 다시 테스트합니다.
보정 중에도 근거리 잡기·범위 제한·녹화 활성화 규칙은 동일합니다. 생성 공은 잡을 수 없습니다.
`Calibrate Before Scenario`를 끄면 이전의 지정/최신 Reference CSV 방식으로 실행할 수 있습니다.

```text
세션시간/
  session.json
  scenario.json
  Calibration/
    attempt_000/
      ..._controller.csv
      ..._ball.csv
      calibration_metadata.json
  Reference/
    ..._generated_reference_ball.csv
    reference_metadata.json
  attempt_000/
    ..._controller.csv
    ..._ball.csv
    trial_metadata.json
```

Calibration/Reference 메타데이터에는 Peak·Release 위치/시각, 중간점, 타겟, 초기 속도 벡터를 기록합니다.
본 시행은 생성된 Reference의 경로와 SHA256을 기존 Trial 메타데이터에 기록합니다.

## 공간 통제 설정

TestMode의 Cube는 Kinematic + Freeze All + Gravity Off로 고정합니다. Unity의 Static 플래그는 물리 고정 기능이 아니므로 사용하지 않습니다.
공은 초기화 직후 위치·회전을 잠그고 중력을 끕니다. `ThrowBall.PrepareManagedGrab`이 실제 수동 선택 전에 원래 Constraints/Gravity를 복원하여
XRI가 동적 상태를 기억하도록 합니다. 선택 실패 시 다시 잠급니다. 공 자체를 Static 또는 영구 Kinematic으로 만들지 않습니다.

Manager의 `Experiment area and interaction`에서 다음을 조절합니다.

- `Participant Head`: HMD Transform. TestMode Main Camera가 지정되어 있습니다.
- `Participant Area Center`: 범위 중심. 시작 시 월드 위치를 고정해 사용합니다. TestMode는 XR Origin 기준입니다.
- `Participant Area Radius`: 수평 허용 반경(m), 기본 1.25. 바닥에 Collider 없는 원형 선으로 표시합니다.
- `Max Grab Distance`: 컨트롤러에서 공 Collider 표면까지 잡기 시작을 허용하는 최대 거리(m), 기본 0.2.

실제 HMD 위치를 강제로 이동·고정하지 않습니다. 범위 밖에서는 잡기/녹화 시작을 막고 복귀 안내를 표시합니다.
잡은 상태로 녹화 중 이탈하면 현재 기록을 `out_of_bounds`로 저장하고 횟수를 늘리지 않은 채 재시도합니다.
비행 중 이탈한 경우 비행은 계속되지만 정상 착탄도 해당 시도 완료 횟수에서 제외합니다.
머리의 수평 위치를 기준으로 하므로 팔 뻗기와 투척 중 손의 이동은 제한하지 않습니다.

Manager는 자기 XR rig의 NearFarInteractor Far Casting과 조이스틱 Attach 조작을 끄며, LocomotionProvider를 비활성화해
스틱 이동/회전/텔레포트/점프 등을 차단합니다. 근거리 잡기와 실제 신체 이동·HMD 추적은 유지합니다.
공은 기존 오른손 선택 필터와 거리 검사로 추가 제한합니다. 공유 XRI 샘플 prefab은 변경하지 않습니다.

## 시나리오 편집

`TestMode`의 `ThrowTrialManager` 오브젝트에서 `Scenario` 리스트를 편집합니다.
`+`로 항목을 추가하고 드래그로 순서를 바꾸며, 각 항목의 `Algorithm`과 `Repetitions`를 지정합니다.
`Select`는 같은 씬의 `IThrowAlgorithm` 구현 컴포넌트를 선택하는 메뉴입니다. 컴포넌트를 직접 드래그해도 됩니다.
예: `XriBaselineThrowAlgorithm / 5`, `TestBacktrackThrowAlgorithm / 10`, `XriBaselineThrowAlgorithm / 3`은
기본 5회 → Backtrack 10회 → 기본 3회를 한 세션에서 자동 진행합니다.
항목 수와 알고리즘 종류에 고정 슬롯 제한은 없으며 같은 알고리즘을 여러 번 배치할 수 있습니다.
새 알고리즘은 `IThrowAlgorithm`을 구현한 컴포넌트를 활성 씬 오브젝트에 추가하면 선택할 수 있습니다.
`TestBacktrackThrowAlgorithm`은 파이프라인 확인용 구현이며 연구용 최종 알고리즘이 아닙니다.

설정은 Play 전에 편집하며, 실행 시 순서·횟수를 복사하여 확정합니다. Play 중 Scenario 편집은 잠깁니다.
빌드에서도 같은 시나리오가 실행되지만 빌드된 앱에 PC Inspector 편집이 전달되는 것은 아닙니다.
PC에서 실험마다 바로 바꾸려면 Editor + Link/Air Link로 실행해야 합니다.
리스트가 비어 있으면 이전 씬 호환을 위해 기존 Mode와 숨겨진 repetitionCount로 단일 구간을 실행합니다.
알고리즘 누락·잘못된 타입·비활성 오브젝트·1 미만의 횟수는 실험 시작 전에 오류로 중단합니다.

각 구간은 정상 착탄·저장이 완료된 투척을 지정 횟수만큼 진행합니다. 목표 영역 적중은 필요하지 않습니다.
시간 초과는 CSV를 보관하되 완료 횟수를 늘리지 않고 같은 구간/시행을 재시도합니다.
구간 전환에도 `Next Trial Delay`를 사용하며, 씬 로드 없이 동일한 공을 초기화한 뒤 다음 알고리즘을 적용합니다.
참가자 안내의 `(2 / 3) 시행 4 / 10`은 3개 구간 중 2번째, 해당 구간의 4번째 투척을 뜻합니다.
Reference는 전체 세션에서 동일하게 유지합니다.

### 시나리오 기록

세션의 `scenario.json`에는 구간 순번, 알고리즘 타입·오브젝트 이름·시작 시 설정, 반복 횟수, 총 횟수를 기록합니다.
각 `trial_metadata.json`에는 `scenarioBlock`(1부터), `blockIteration`(1부터), `blockRepetitions`,
`algorithmType`, `algorithmObject`를 추가합니다. `iteration`은 전체 세션의 정상 시행 순번을 유지합니다.
`throwMode`는 기존 호환용 Baseline/Proposed 구분이므로 실제 알고리즘 구별에는 `algorithmType`을 사용합니다.
같은 타입을 다른 설정으로 사용하려면 별도의 컴포넌트로 구성하고 실행 중 알고리즘의 매개변수를 바꾸지 마세요.

## 저장 경로

```text
ThrowTelemetry/Trials/
  2026-10-31_19-23-45/
    session.json
    scenario.json
    attempt_000/
      2026-10-31_19-23-45_attempt_000_controller.csv
      2026-10-31_19-23-45_attempt_000_ball.csv
      trial_metadata.json
    attempt_001/
      ...
```

세션 폴더 이름은 세션 시작 시각의 기기 로컬 시간 `yyyy-MM-dd_HH-mm-ss`입니다.
같은 이름이 이미 존재하면 `_02`, `_03`을 붙여 새 세션을 구분합니다.
폴더와 `session.json`은 처음 녹화를 활성화할 때 생성합니다. 안내만 보고 종료한 경우에는 저장하지 않습니다.
GUID는 폴더 이름에서 제거하고 `session.json`과 Trial 메타데이터의 `sessionUid`에 보관합니다.
`session.json`에는 `layoutVersion=2`, 로컬 시작 시각, UTC 시작 시각과 UTC 오프셋도 기록합니다.

어템프는 **세션 안에서 000부터** 증가합니다. 시간 초과 후 재녹화도 다음 어템프 폴더에 저장합니다.
정상 착지 횟수인 `iteration`은 1부터 시작하며, 어템프 번호와 별개입니다.
Controller와 Ball Recorder에 같은 어템프 경로를 명시적으로 전달하므로 두 CSV와 JSON이 함께 저장됩니다.
CSV 파일명에는 세션/어템프를 남겨 파일만 복사해도 식별할 수 있고, 기존 `_controller.csv`/`_ball.csv` 접미사를 유지합니다.
이전 형식으로 수집한 폴더는 자동 이동·개명하지 않습니다. 최신 파일 검색은 이전 형식과 새 하위 폴더를 모두 검색합니다.

CSV의 기존 42개 Controller 컬럼과 23개 Ball 컬럼은 유지합니다.
메타데이터는 세션 ID, 시행/시도 번호, Reference 출처·SHA256, Throw Mode, 종료 사유와 저장 시각을 기록합니다.
실험마다 어떤 Reference를 보여 주었는지 CSV 스키마 변경 없이 확인할 수 있습니다.
기록은 메모리에 모은 뒤 종료 시 저장하므로 강제 프로세스 종료까지 복구하는 방식은 아닙니다.
저장 오류가 발생하면 자동 반복을 멈추고 담당자 확인 안내를 표시합니다.

### 명명 규칙 참고 자료

- [BIDS Common principles](https://bids-specification.readthedocs.io/en/stable/common-principles.html): 연구 데이터를 subject/session 단위로 구분하고, 이름에 데이터 식별 정보를 명시하는 방식을 참고했습니다. 본 프로젝트의 폴더 구조는 BIDS 준수를 표방하지 않습니다.
- [Cambridge Research Data Management](https://www.data.cam.ac.uk/organising-storing/file-organisation-naming-version-control): 관련 파일의 계층적 분류, 날짜순 정렬을 위한 일관된 날짜 형식, 앞자리를 0으로 채운 번호 사용을 참고했습니다.

위 원칙을 VR 수집 환경에 맞춰 날짜·시간 세션 폴더와 어템프 하위 폴더로 적용했습니다.

## 코드 책임과 복원

- `ThrowTrialManager`: 피험자 상태·입력 활성화·반복·저장 종료 관리 및 선택 필터.
- `CaptureReferenceTrajectory`: 수집 영역 전용 Reference CSV 검증·로드. 다른 씬의 Loader/Model에 의존하지 않습니다.
- `TrialReferenceDisplay`: Reference 선과 착탄 표시.
- `TrialParticipantGuidance`: World Space 안내 문구와 HMD를 향하는 회전.
- `ThrowController`: 기존 잡기·알고리즘·투척 실행. Manager가 입력을 허용/차단하고 복원 시 동작 이력을 종료합니다.
- Controller/Ball Recorder: 기존 CSV 기록. Manager가 같은 Trial ID로 시작/종료합니다.

복원 시 XRI 수동 선택과 미완료 Proposed 보정 코루틴을 정리하고, XRI의 프레임 후반 Detach 처리가
끝난 다음 공·지정된 Rigidbody 환경의 자세와 속도를 복원합니다. 공의 원래 Dynamic 상태를 복원하므로
다음 잡기의 XRI Native Throw 동작을 유지합니다. Baseline 투척 속도·평활화 알고리즘은 수정하지 않았습니다.

## 검증 도구

`Throw Research > Validate Session Calibration Flow` / `ThrowCalibrationChecks.Run`은 원본 씬 저장 없이
기존 CSV를 읽지 않는 타겟 전용 시작, grab-to-release Peak, XYZ 중간점, 실제 물리 Reference 비행과 첫 행의
지정 속도, 세션 내 CSV·메타데이터, 경로 표시 및 본 시행 attempt_000 진입을 검사합니다.
출력은 `Temp/CalibrationChecks`에만 보관하며 피험자 입력은 합성 이벤트로 대체합니다.

`Throw Research > Validate Algorithm Scenario Flow` / `ThrowTrialChecks.RunScenario`는
원본 씬을 저장하지 않고 A 1회 → B 2회 → A 1회, 중간 시간 초과 재시도, 구간별 메타데이터,
전체 어템프 연속 번호, 실행 중 목록 변경에 대한 순서 보존 및 Native/Override 해제 흐름을 검사합니다.

`Throw Research > Configure Participant TestMode`는 TestMode 연결과 표시 오브젝트·안내를 구성하고 씬을 저장합니다.
기존 안내 위치/폰트/표시를 커스터마이징한 뒤 재실행하면 설정이 갱신될 수 있습니다.

`Throw Research > Validate Participant Trial Flow` 또는 배치 진입점 `ThrowTrialChecks.Run`은
실제 XRI 선택/해제 이벤트, 녹화 게이트, 미녹화 재시도, 실제 바닥 충돌, 시간 제한 재시도,
반복 횟수 종료, 동일 공 복원, CSV 짝과 Reference 메타데이터를 검사합니다.
하드웨어 입력을 대신하는 합성 잡기·낙하 검증이며 결과는 `Temp/ParticipantChecks`에만 저장합니다.
실제 Quest 조작, 안내 가독성·배치, Native Throw 품질은 실기기에서 확인해야 합니다.

`Throw Research > CSV > Validate Session Directory Layout` / `ThrowSessionStorageChecks.Run`은
사람이 읽는 세션 시각, 같은 초의 이름 충돌, 0부터 시작하는 어템프 계층, 시간대 기록,
새/이전 Controller 검색 및 덮어쓰기 방지를 검사합니다. 출력은 `Temp/SessionStorageChecks`에만 저장합니다.
`ThrowTrialChecks.RunExistingScene`은 TestMode를 재구성·저장하지 않고 실제 녹화 흐름에서
세션 하나 아래의 여러 어템프와 두 Recorder의 파일 경로를 확인하는 배치 진입점입니다.

`Throw Research > Validate Ball Floor Impact` / `ThrowImpactChecks.Run`은 현재 TestMode 공과 Floor를
복사한 합성 환경에서 Discrete 관통을 재현하고, Continuous Dynamic의 가까운/먼/반복 XRI 해제,
CharacterController 충돌 무시 중 Floor 충돌, Release 전부터 이어진 접촉의 임팩트 기록을 검사합니다.
TestMode를 다시 구성하거나 저장하지 않으며 검사 전후 씬 파일 해시가 같은지도 확인합니다.
합성 출력은 `Temp/ImpactChecks`에만 저장합니다. 기존 기록과 비교할 때 충돌 검출 모드의 변경을 고려하세요.

Evaluation 폴더와 관련 씬은 본 기능의 작업 범위에 포함하지 않습니다.
