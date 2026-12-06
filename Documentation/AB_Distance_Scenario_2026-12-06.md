# AB 2×2 거리별 Scenario 통합

- 기준: 사용자가 머지한 `VR_Throw.zip` (2026-12-06)
- 상태: 소스/씬 통합 및 정적 검증 완료. Unity 컴파일, 실제 참조 궤적 생성, Quest 실행은 미검증.

## 씬

- `Assets/Scenes/TestMode_AB_2x2_Scenario.unity`: 새 자동 거리별 실험 씬. Build Settings에서 이 씬만 활성화.
- `Assets/Scenes/TestMode_AB_2x2.unity`: 기존 B 버튼 수동 전환 씬. 내용 변경 없음. 기존 방식 사용 시 Build Settings에서 이 씬만 활성화.
- `Assets/Scenes/TestMode.unity`: 기존 거리별 Scenario 씬. 내용 변경 없음.

새 씬은 기존 AB 씬을 복제한 뒤 TestMode의 Scenario 오브젝트 및 연결을 재사용한다. AB의 Grab/Release, Rigidbody, 손 표시, 부착 위치, 로코모션 제한, A/B 파라미터를 보존한다. TestMode의 다른 알고리즘 및 그립 설정을 통째로 복사하지 않는다.

## 기본 구성 (Wall only, 10회)

`Assets/ThrowResearch/Scripts/Scenario/Defaults/scenario_ab_2x2.json`은 원래 `scenario.json`의 5m, 10m, 15m Wall 과제를 각각 A0B0, A1B0, A0B1, A1B1로 확장한다. Floor 과제는 기본 AB 자동 실험에서만 제외한다. 타겟 및 참조 생성 설정은 유지하며 반복을 10회로 변경한다.

| 거리 | 과제 | 조건별 반복 | 합계 |
|---|---|---:|---:|
| 5m | Wall | 10 | 40 |
| 10m | Wall | 10 | 40 |
| 15m | Wall | 10 | 40 |
| 전체 | 3 과제 × 4 조건 | | 120 |

기본 순서는 위 과제 순서, 과제 내부 A0B0→A1B0→A0B1→A1B1이다. 기존 Floor 기능 및 원본 TestMode 설정은 보존한다. 명중 여부가 아닌 정상 충돌과 실험 구역 유효성을 완료 기준으로 사용하는 기존 TrialManager 정책을 유지한다. 실패/부분 시행 및 Calibration은 120회에 포함되지 않는다. 순서 균형화·무작위화는 적용하지 않았으므로 정식 참가자 연구에서는 별도 순서 설계가 필요하다.

## 실행

1. 별도 폴더에 ZIP 압축 해제. Unity 6000.3.24f1에서 열고 Console 컴파일 오류 확인.
2. `Throw Research > Validate AB Prototype` 및 `Throw Research > Validate AB Distance Scenario` 실행. 두 번째 검사는 임시 설정 디렉터리를 사용해 원본 과제와 12개 블록의 대응을 확인한다.
3. `TestMode_AB_2x2_Scenario` 열기. Build And Run 후 Baseline 사전 Calibration 투척: Grip으로 공을 잡고 오른손 A 버튼을 누른 뒤 오버핸드 투척.
4. Calibration 이후 각 블록의 조건·거리·과제가 상단에 표시된다. 기존과 같이 공 잡기, A 버튼 녹화, 투척, 충돌 후 자동 저장 및 3초 리셋. 지정 횟수 완료 후 다음 블록으로 자동 이동. B 버튼/키보드 1~4 수동 전환은 자동 씬에서 비활성화한다.
5. 초기 검증에서는 새 설정 JSON의 각 repetitions를 1로 조정하면 12회로 전체 블록을 확인할 수 있다. 새 세션에서 변경된 설정을 읽는다.

## 설정 파일과 기준 궤적

기존 TestMode의 `ThrowTelemetry/Config/scenario.json`을 읽거나 덮어쓰지 않는다. 새 씬은 `Application.persistentDataPath/ThrowTelemetry/Config/AB_2x2_Wall10/scenario.json`과 같은 폴더의 `gt_references.json`을 사용한다. 최초 실행에만 번들 파일을 설치한다. 기존 AB_2x2 폴더는 변경하지 않는다. 새 AB_2x2_Wall10 폴더를 사용하므로 이전 100회 설정이 재사용되지 않는다. 새 폴더에 이미 설정이 존재하면 그 파일을 우선한다. 수정은 앱 종료 후 백업하고 실시한다.

Floor 합성 최소 속력, Wall 원본 GT 전진/상향 속도 벡터 선택, calibration 시작점 및 충돌 판정 등은 기존 Scenario 프레임워크를 그대로 사용한다. 같은 과제 설정의 첫 참조 CSV/metadata를 해당 세션 내에서 재사용하며 각 블록 폴더에 CSV를 복사한다. SHA-256 일치 확인을 포함한다. 시작점, 기준 궤적 및 타겟 설정을 네 조건 사이에서 바꾸지 않도록 의도했다. 런타임에 공 물리 파라미터나 rig를 변경하지 않는다.

## 기록

- `Trials/<session>/Calibration/attempt_###/` 사전 투척 기록.
- `Trials/<session>/scenario_config.json`, `scenario.json`, `gt_catalog.json`, `algorithm_ids.txt`: 실제 실행 설정 스냅샷.
- `Trials/<session>/Reference/block_###/`: 해당 블록 참조 CSV/메타데이터.
- `Trials/<session>/block_###/attempt_###/`: 기존 controller/ball CSV와 `trial_metadata.json`, `task_metadata.json`, `ab_metadata.json`, `ab_push.csv`.

분석에서는 `conditionName` 및 `algorithmId`로 A/B 조건을 식별하고 `taskType`, `distanceM`을 함께 사용한다. A0B0도 공통 AB 컴포넌트이므로 레거시 `throwMode`는 Proposed로 나타날 수 있다. 같은 과제의 네 조건에서 `referenceSha256`이 동일한지 확인한다. `scenario.json`의 AB 블록 `algorithmSettings`는 실제 시행 로그가 아니라 파라미터/조건 계획 스냅샷이며, 실제 적용값은 `ab_metadata.json`을 사용한다.

## 변경 코드

- `ExperimentScenarioLoader.cs`: AB 전용 Config 하위 디렉터리, 정확한 조건 ID 파싱 및 단일 컴포넌트 검사.
- `ScenarioExperiment.cs`: 블록 조건 설정 및 같은 과제의 참조 재사용.
- `ThrowTrialManager.Scenario.cs`: 자동 AB 조건/거리/과제 HUD.
- `ThrowTrialManager.cs`: 리셋 후·잡기 전 조건 설정, 스냅샷, 자동/수동 충돌 방지.
- `VelocitySupportPushAlgorithm.cs`: 기존 파라미터 스냅샷 공통화. 릴리즈 수식, A/B 보정 및 종료 로직 변경 없음.
- `SupportPushScenarioEditorChecks.cs`: 새 Unity Editor 검증 메뉴.

정적 검사: `python Documentation/validate_ab_distance_static.py [original.zip]`. 결과는 `AB_distance_static_validation.txt` 참고. Unity 및 Quest가 없는 환경에서 작업했으므로 실제 컴파일·빌드·물리 실행은 수행하지 못했다. 특히 첫 Calibration 이후 5m/10m/15m Wall의 GT 후보 도달 여부, 같은 과제 SHA 일치, A/B 네 조건별 적용값, 명중 판정/저장/리셋, UI 가독성을 검증해야 한다.
