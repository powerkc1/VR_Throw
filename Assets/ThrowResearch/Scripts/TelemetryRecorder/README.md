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

## 저장

```text
ThrowTelemetry/Trials/<session_id>_trial_NNN_attempt_NNN/
  <trial_id>_controller.csv
  <trial_id>_ball.csv
  trial_metadata.json
```

CSV의 기존 42개 Controller 컬럼과 23개 Ball 컬럼은 유지합니다.
메타데이터는 세션 ID, 시행/시도 번호, Reference 출처·SHA256, Throw Mode, 종료 사유와 저장 시각을 기록합니다.
실험마다 어떤 Reference를 보여 주었는지 CSV 스키마 변경 없이 확인할 수 있습니다.
기록은 메모리에 모은 뒤 종료 시 저장하므로 강제 프로세스 종료까지 복구하는 방식은 아닙니다.
저장 오류가 발생하면 자동 반복을 멈추고 담당자 확인 안내를 표시합니다.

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

`Throw Research > Configure Participant TestMode`는 TestMode 연결과 표시 오브젝트·안내를 구성하고 씬을 저장합니다.
기존 안내 위치/폰트/표시를 커스터마이징한 뒤 재실행하면 설정이 갱신될 수 있습니다.

`Throw Research > Validate Participant Trial Flow` 또는 배치 진입점 `ThrowTrialChecks.Run`은
실제 XRI 선택/해제 이벤트, 녹화 게이트, 미녹화 재시도, 실제 바닥 충돌, 시간 제한 재시도,
반복 횟수 종료, 동일 공 복원, CSV 짝과 Reference 메타데이터를 검사합니다.
하드웨어 입력을 대신하는 합성 잡기·낙하 검증이며 결과는 `Temp/ParticipantChecks`에만 저장합니다.
실제 Quest 조작, 안내 가독성·배치, Native Throw 품질은 실기기에서 확인해야 합니다.

`Throw Research > Validate Ball Floor Impact` / `ThrowImpactChecks.Run`은 현재 TestMode 공과 Floor를
복사한 합성 환경에서 Discrete 관통을 재현하고, Continuous Dynamic의 가까운/먼/반복 XRI 해제,
CharacterController 충돌 무시 중 Floor 충돌, Release 전부터 이어진 접촉의 임팩트 기록을 검사합니다.
TestMode를 다시 구성하거나 저장하지 않으며 검사 전후 씬 파일 해시가 같은지도 확인합니다.
합성 출력은 `Temp/ImpactChecks`에만 저장합니다. 기존 기록과 비교할 때 충돌 검출 모드의 변경을 고려하세요.

Evaluation 폴더와 관련 씬은 본 기능의 작업 범위에 포함하지 않습니다.
