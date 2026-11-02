# Trajectory Generator / CSV 저장

## 저장 구조

모든 수집·Reference 출력은 `Application.persistentDataPath` 아래에 저장합니다.
프로젝트의 `Assets`나 PC 절대 경로를 기기에 쓰지 않습니다.

```text
<persistentDataPath>/ThrowTelemetry/
  Trials/
    <yyyy-MM-dd_HH-mm-ss>/
      session.json
      attempt_000/
        <session_id>_attempt_000_controller.csv
        <session_id>_attempt_000_ball.csv
        trial_metadata.json
  Reference/
    <reference_id>/
      <reference_id>_ball.csv
```

TestMode의 Controller/Ball은 같은 세션/어템프에 보관하고 기존 CSV 컬럼을 유지합니다.
세션은 기기 로컬 시작 시각으로 이름을 짓고, 어템프는 000부터 증가합니다.
Reference ID는 충돌 방지용 UUID와
`_reference` 접미사를 포함합니다. 저장은 기존 파일을 덮어쓰지 않습니다.

`ThrowCsvStorage`가 경로 규칙과 기존 파일 정리를 담당합니다. Capture 녹화 시작 또는
Generator 발사 시 기존 `ThrowTelemetry` 바로 아래의 `*_controller.csv`, `*_ball.csv`를
같은 ID의 Trial 폴더로 이동합니다. `*_reference_ball.csv`는 Reference 폴더로 이동합니다.
이미 같은 이름의 목적 파일이 있으면 원본을 남기며, 알 수 없는 CSV 및 다른 작업 영역의
`*_proposed_ball.csv`는 이동하지 않습니다. 하위 폴더의 임의 파일을 재분류하지 않습니다.
기존 데이터 내용과 이름은 변경하지 않습니다. 부분적으로 이동된 Trial은 다음 정리 때 이어서 처리됩니다.

에디터에서는 **Throw Research > CSV > Open Storage Folder**로 실제 저장 위치를 확인하고,
**Organize Legacy Capture Files**로 기존 파일을 정리할 수 있습니다.
Generator의 **Organize legacy CSV files** 버튼도 같은 기능입니다.
Visualizer의 최신 Controller 검색은 `Trials` 하위 및 기존 루트 파일을 함께 검색합니다.

## Quest 단독 Capture

`TestMode`의 녹화 흐름은 그대로 사용합니다. A 버튼으로 Trial을 시작하면 Controller/Ball의
저장 위치가 같은 세션/어템프 폴더로 결정되고, 충돌 또는 시간 제한 시 저장됩니다.
폴더 생성과 기존 CSV 정리는 플레이어에서 실행되는 `System.IO` 코드이므로 UnityEditor가 필요하지 않습니다.
실제 경로는 기기의 `Application.persistentDataPath` 및 저장 완료 로그를 기준으로 확인합니다.

USB 디버깅 연결이 가능한 경우, 다음은 **기기에서 확인한 실제 경로**를 이용하는 회수 예시입니다.

```text
adb pull "<기기의 persistentDataPath>/ThrowTelemetry" "<PC의 보관 폴더>"
```

폴더 전체를 회수하면 Trial별 Controller/Ball 짝과 Reference 분리가 보존됩니다.
앱 삭제 전에 필요한 결과를 회수하세요. Android의 앱별 저장 공간은 앱 삭제 시 제거될 수 있습니다.

## Generator 사용

1. `Assets/Scenes/TrajectoryGenerator.unity`를 열고 Play Mode에 들어갑니다.
2. 왼쪽 패널에서 발사 위치(world m), 속도(LaunchPoint local m/s), 각속도(local rad/s)를 설정합니다.
3. **Launch** 또는 Space로 발사합니다. 텍스트 필드 편집 중에는 Space 단축키가 작동하지 않습니다.
4. 유효한 Floor 충돌 시 자동 저장하고, 화면에 저장 경로를 표시합니다.
5. **Stop and save partial flight** 또는 `Max Flight Seconds` 시간 제한은 충돌 이벤트를 만들지 않고 부분 궤적을 저장합니다.
6. **Reset ball / clear trail**로 초기 위치로 돌아가거나, 다시 Launch하여 새 파일을 만듭니다.

`Trajectory Generator` 오브젝트의 `BallLaunch` Inspector에서 발사 참조, 속도, 최대 시간을 설정할 수 있습니다.
발사 회전은 `LaunchPoint` Transform에서 설정합니다. Play Mode 패널 값은 실행 중 설정이며 저장된 씬 설정을 바꾸지 않습니다.
이 씬은 PC/Editor에서 기준 궤적을 생성하는 관찰 카메라와 화면 UI를 제공합니다.
Quest용 XR 리그/월드 UI는 이 씬에 추가하지 않았습니다. Quest 단독 저장 지원은 Capture 경로에 적용됩니다.

발사는 동일 Ball Rigidbody를 재사용하고 XRI Grab을 비활성화합니다. Rigidbody에 초기 상태를
설정한 직후 `BeginReferenceTrial`과 `RecordExternalRelease`를 호출하므로 첫 CSV 행은 정확한
발사 위치·회전·속도와 `is_held=0, release_event=1`을 포함합니다. 이후 기존 Ball Recorder의
FixedUpdate 및 실제 충돌 기록을 사용합니다. 표시용 선은 실제 공 위치를 이어 그리며 물리를 변경하지 않습니다.
Generator 공에는 `Continuous Dynamic` 충돌 검사를 적용합니다. 기존 Discrete 설정에서는
기본 발사 조건으로도 얇은 바닥을 통과하는 현상이 재현되어, 고속 비행의 바닥 접촉 검출을 보완했습니다.
Capture 씬의 공 충돌 설정은 변경하지 않았습니다.

기존 Ball CSV의 23개 컬럼을 그대로 사용합니다. Reference 생성 자체가 참가자의 의도 궤적이나
최적 궤적을 추정한다는 의미는 아니며, 연구자가 지정한 초기 조건의 물리 비행 결과입니다.

## 검증

**Throw Research > Validate Generator and CSV Storage**는 저장된 Generator 씬을 구성하고 Play Mode에서
첫 발사 상태, 실제 Floor 충돌, 시간 제한, 로컬 속도 회전, 동일 Rigidbody 반복 사용, 파일 중복 방지와
기존 파일 정리를 검사합니다. 열린 씬에 미저장 변경이 있거나 이미 Play 중이면 중단합니다.
검증은 Generator 구성/카메라 설정을 다시 저장하므로 커스텀 화면 설정이 있다면 보관 후 실행하세요.
합성 CSV는 `Temp/GeneratorChecks`에만 저장하며 실제 수집 데이터와 섞이지 않습니다.

배치 실행 진입점은 `TrajectoryGeneratorChecks.Run`입니다. `-batchmode -nographics`를 사용하고
`-quit`은 붙이지 않습니다. 검사 완료 후 종료합니다. Quest 장치의 실제 파일 저장·회수는 별도 기기 검증이 필요합니다.
