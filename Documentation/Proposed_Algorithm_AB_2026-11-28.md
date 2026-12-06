# Proposed Algorithm — A(Support) · B(Push)

> 작성일: 2026-11-28  
> 상태: 개념 설계 합의 / A-1·B-1 초기 소스 구현 / Unity 컴파일 및 Quest 3 실기기 미검증  
> 환경: Unity 6000.3.24f1 · XR Interaction Toolkit 3.3.2 · OpenXR 1.18.0 · Meta Quest 3 · Touch Plus · VR 오버핸드 투척  
> 기준: 원본 `VR_Throw.zip`, 기존 `Proposed_Algorithm_R1_V1_설계_방향_2026-11-16.md`, 이번 설계 논의

## 1. 설계 목적 및 범위

XRI Baseline을 그대로 출발점으로 삼고 실제 공을 던질 때 손가락이 수행하는 두 역할에서 착안한 작은 보정을 추가한다. A는 공을 지탱하는 효과를 발사 각도에, B는 공을 밀어내는 효과를 릴리즈 직후 추가 운동량에 반영한다. A와 B는 독립적으로 켜고 끌 수 있다. 두 효과가 자연스러움을 개선하는지는 검증할 가설이지 이미 입증된 사실이 아니다.

- 기존 가상 중지 접촉 시뮬레이션 및 R1 릴리즈 추정은 이번 실험에서 제외하되 원본 씬과 코드는 보존한다.
- 공의 릴리즈 시점, 위치, XRI 자체의 속도 추정 설정, 질량, 중력, 스핀 및 수평 발사 방위각(Yaw)을 유지한다. A의 각도 보정은 선속도에만 적용한다. B는 `AddForce`로 선운동에만 개입한다.
- 전진 방향은 사용자/HMD 정면이 아니라 **보정 전 Baseline 초기 속도의 수평 투영 방향**이다. 좌우 보정 성분을 추가하지 않는다. 충돌 등 외부 물리는 별개다.
- 기존 가상 손은 화면 표시용으로만 유지한다. 손 메시·관절·접촉 경로는 A/B의 계산에 입력하지 않는다.
- 실제 공에 대한 손가락의 힘은 최종 분리 이전에 작용한다. B는 최종 분리 후 가상 공에 힘을 가하는 VR 근사이며 접촉력의 물리적 복원은 아니다. Grip 값과 컨트롤러 각속도 역시 손가락 압력이나 순수한 손목 운동의 직접 계측이 아니다.

## 2. 기존 Unity 프로젝트 검토

원본의 활성 Build Scene은 `Assets/Scenes/TestMode_2x2.unity`이다. 기본값과 실제 씬 설정을 구분했다.

| 구성 | 확인된 내용 |
|---|---|
| XriBaselineThrowAlgorithm | 코드 기본 릴리즈 규칙은 BothReleased이나 해당 씬의 `releaseRule: 0`은 GripReleased. Grip ≤ 0.2에서 native release. Trigger는 이 조건에 관여하지 않음. |
| GripTriggerGrabPolicy | Grab Grip 0.6, Trigger 0; reset Grip 0.2, Trigger 0 |
| XRGrabInteractable | throwOnDetach 활성, Throw Smoothing Duration 0.25 s, Throw Velocity Scale 2, Angular Velocity Scale 1 |
| Rigidbody | 질량 0.145 kg, linear damping 0, angular damping 0.05, gravity ON |
| ThrowController | XRI manual select 관리, 잡은 동안 history 수집, 알고리즘의 ThrowDecision 실행 |
| ThrowBall | Native / NativeAtPose / Override / Cancel 처리. 기존 R1V0·V1에서는 WaitForEndOfFrame으로 deferred detach 이후 처리 |
| ThrowMotionHistory | 컨트롤러 자세·속도 및 Grip/Trigger, 공 자세, 시간 기록. 기본 이력 0.35 s |
| FourWayThrowAlgorithm / ModeSelector | 기존 R0V0·R1V0·R0V1·R1V1와 별도 V1 후속 보정 설정 |
| ThrowTrialManager / Telemetry | 수동 모드·녹화·조건 저장·충돌/리셋 처리. Controller/Ball CSV 및 JSON |
| HeldBallHandPoseVisual | palmNormalLocal=(-1,0,0), fingersForwardLocal=(0,0,1). Local Y가 손바닥 굽힘 축 후보인 근거. -Y 부호는 실기기 확인 전 가설. |
| Physics fixed timestep | 0.02 s (50 Hz) |

새 씬 `TestMode_AB_2x2.unity`는 원본 2×2 씬의 복사본으로 만들었다. 기존 조건 관리와 baseline은 유지하되 R1/V1 컴포넌트를 새 씬에서 제거하고 새로운 A/B 알고리즘과 셀렉터를 연결했다. 원본 씬·기존 알고리즘 소스는 보존한다. Build Settings의 활성 씬만 새 씬으로 전환했다. 기존 3초 리셋 및 reference/recording 설정은 유지한다. 원본 씬의 calibration은 꺼져 있으므로 새 씬에서도 꺼져 있다.

## 3. Module A — Support (발사 각도 상향 보정)

### A-1: 고정 각도 (이번 구현)

XRI가 릴리즈 시 계산한 월드 초기 선속도 `v0`를 읽는다. `u=(0,1,0)`, `h=v0-(v0·u)u`, `f=h/|h|`, `s=|v0|`, `theta=atan2(v0.y, |h|)`라 두면:

```
thetaA = theta + min(deltaTheta, max(0, 89.9° - theta))
vA = s * (cos(thetaA) * f + sin(thetaA) * u)
```

속력과 수평 방위각은 유지한다. 상향 회전은 수직 속도 증가 및 전진 성분 변화(기존 각도에 따라 증가하거나 감소)를 일으킬 수 있다. 에너지를 추가하지 않는 방향 보정이다. `deltaTheta=10°`는 구현을 위한 초기값이며 확정값이 아니다. 0°면 변화 없음. 속력 0.05 m/s 미만 또는 수평 방향이 사실상 정의되지 않는 경우 원래 속도를 유지한다. 89.9° 상한으로 수평 방향 역전을 방지한다. 공의 위치·회전·각속도에는 쓰지 않는다.

### 개발 후보 (미구현)

| 후보 | 보정량을 결정하는 정보 | 비고 |
|---|---|---|
| A-1 | 고정 각도 | 초기 구현, Inspector 설정 |
| A-2 | 컨트롤러 자세 | 자세에 따라 가변 각도. 자세/각도 함수 미정 |
| A-3 | Grip 감소 속도 | 해제 속도에 따라 가변 각도. 관계의 방향 및 함수 미정 |
| A-4 (선택) | A-2 + A-3 | 각각의 효과 확인 후 필요할 때만 |

## 4. Module B — Push (릴리즈 이후 추가 힘)

### B-1: Local Y축 각속도 · 방향 고정 (이번 구현)

컨트롤러의 연속 자세 `Q_prev`, `Q_now`로 `Q_delta=Inverse(Q_prev)*Q_now`를 구하고 최단 축-각 표현을 각속도로 변환한다. Local Y 성분을 rad/s로 추출한다. `negativeYIsPush=true`일 때 `w=-omegaY`. 방향 반대이면 음수. 실제 부호가 다르면 Inspector에서 `negativeYIsPush`만 반전한다. 자세 차분을 사용하여 XR Runtime 각속도의 좌표계 해석 문제를 피한다. 단, 현재 Transform 자체가 순수 손목 관절 자세를 의미하는 것은 아니다.

힘 방향 `d=normalize(v0)`은 **A 보정 이전**의 Baseline 초기 발사 방향으로 고정한다. A의 ON/OFF로 바뀌지 않는다. v0가 하향이면 힘에 하향 성분, 상향이면 상향 성분, 수평이면 수평 성분이 있다. B는 항상 전진·수직 평면 내에서만 작동한다(순수 수직이면 해당 수직 방향). `|v0|<0.05 m/s`는 보정하지 않는다.

```
wp = clamp(w, 0, maxAngularSpeed)
a = min(maxAcceleration, gain * wp)
F = mass * a * d
```

Unity에서는 `ForceMode.Acceleration`으로 같은 가속도를 적용한다. 매 `FixedUpdate`에서 시간 및 남은 누적 속도 한도를 반영해 `dv`를 제한한다. 이 값은 공의 실제 측정 속도 차이가 아니라 **명령된 추가 속도량**이다. 물리엔진 적분, 중력, 충돌 등은 그대로 유지한다. 추가 속도량은 대략 유효한 회전의 시간 적분에 비례한다.

### 상태 및 종료

```
릴리즈 → Waiting (짧은 시작 감지 구간)
  ├─ 유효한 밀어내는 회전 감지 → Pushing
  │    └─ 정지/반대 회전/안전 조건 → Finished (재시작 불가)
  └─ 시작 구간 만료 → Finished
```

- 릴리즈 시점 또는 릴리즈 직후 시작 구간 내에서 `w >= startThreshold`이면 시작한다. 릴리즈 시의 각속도는 직전 history 샘플과 릴리즈 샘플로 추정한다.
- 릴리즈 전 힘을 적용하지 않는다. XRI가 native 속도를 적용한 뒤에만 B의 물리적 힘을 가한다.
- Pushing 중 `w <= stopThreshold`가 최초 관찰되면 종료한다. 반대 방향 회전은 절대 힘으로 환산하지 않는다. Waiting에서 반대 회전이 관찰되어도 짧은 시작 구간 내 최초 유효 회전은 허용한다.
- 한 번 Finished가 되면 해당 투척에서는 재시작하지 않는다.
- 정확한 0 대신 작은 정지 임계값과 시작/종료 히스테리시스를 사용한다. 별도의 저역통과 필터는 이번 버전에 도입하지 않았다. 실제 노이즈에 따라 추후 검토한다.
- 최대 시간 및 누적 속도 상한은 안전장치로만 둔다. 충돌, 추적 손실/지연, 비정상 Rigidbody, 리셋, 재잡기, 비활성화, 포커스 손실 시 중단한다. 포즈 샘플은 Update, 힘은 FixedUpdate에서 적용하므로 회전 종료 검출은 프레임 해상도 내에서 이루어진다.

### 개발 후보 (미구현)

| 후보 | 크기 | 방향 |
|---|---|---|
| B-1 | Local Y축의 유효 각속도 | 원래 Baseline 초기 발사 방향 고정 |
| B-2 | Local Y축의 유효 각속도 | 컨트롤러 자세에 따라 가변, 좌우 성분 제거 |
| B-3 | 각속도 및 추가 운동 변수(예: 이동속도·가속도) | 자세에 따라 가변, 좌우 성분 제거 |

## 5. 2×2 실험 및 후보 선정

| 조건 | A | B |
|---|---|---|
| A0B0 | OFF | OFF |
| A1B0 | ON | OFF |
| A0B1 | OFF | ON |
| A1B1 | ON | ON |

A-1과 A1은 다르다. A-1은 개발 후보 번호이고, A1은 최종 선택한 A 후보의 활성화 여부이다. B도 동일하다. 이번 파일은 A-1/B-1만 구현했으며 A2/B2 이상의 알고리즘이 런타임에서 선택된다는 뜻이 아니다. 먼저 각 후보를 개발·실기기 검증하고 효과가 충분한 가장 단순한 후보를 선택한 뒤, 2×2 실험을 진행한다. 최종 실험 시에는 같은 A/B 설정을 모든 조건에 적용하고, 순서를 균형화하며, 가능하면 개발/튜닝 데이터와 평가 데이터는 분리한다. 현재는 수동 개발 테스트 씬이며 정식 참가자 무작위 배정은 구현 범위 밖이다.

## 6. 구현 파라미터 (강도 상향 테스트, 미확정)

실기기에서 B-1이 약하게 느껴졌다는 피드백을 반영하여 세 강도 파라미터만 상향한다: 0.6→3.0, 12→40 m/s², 1.2→4.0 m/s. A와 B의 방향, 회전축, 부호, 시작·종료 조건은 그대로 유지한다. 실측 로그는 아직 제공되지 않았으며, 효과 및 원인은 추가 실기기 테스트로 확인한다.

`ThrowLogic > Support Push Throw Algorithm` Inspector에서 조정한다. 구현에 필요한 초기 수치는 이번 작업에서 제안한 것으로, 사용자와 합의한 최종값이 아니다.

| 필드 | 초기값 | 설명 |
|---|---:|---|
| condition | A0B0 | 기본 시작 모드 |
| liftDegrees | 10° | A-1 상향 각도 (0~45°) |
| negativeYIsPush | true | -Local Y가 밀어주는 방향이라는 가정 |
| accelerationPerRadPerSecond | 3.0 | 유효 각속도당 가속도 (m/s²)/(rad/s) |
| startThreshold | 0.8 rad/s | 시작 임계값 |
| stopThreshold | 0.3 rad/s | 종료 임계값 |
| startWindowSeconds | 0.06 s | 릴리즈 직후 시작 허용 구간 |
| maximumDurationSeconds | 0.20 s | 릴리즈부터 총 최대 보정 구간 |
| maximumSampleGapSeconds | 0.05 s | 측정 지연 허용 상한 |
| maximumAngularSpeed | 35 rad/s | 계산용 각속도 상한 |
| maximumAcceleration | 40 m/s² | 가속도 상한 |
| maximumAddedSpeed | 4.0 m/s | 투척당 B 명령 속도 변화 상한 |

## 7. 구현 구조와 변경 범위

| 파일 | 역할 |
|---|---|
| `SupportPushThrowAlgorithm.cs` | Baseline 위임, A 각도 계산, B 상태/각속도/힘 계산, 진단 정보 |
| `SupportPushModeSelector.cs` | B 버튼 짧게 A 토글·길게 B 토글, 키보드 1~4, HUD |
| `ThrowDecision.cs` | 기존 enum 번호를 그대로 두고 NativeSupportPush 실행 타입 추가 |
| `ThrowBall.cs` | XRI native detach 실행 후 WaitForEndOfFrame에서 읽기 및 A 보정, reset/collision 처리 |
| `ThrowTrialManager.cs` | 기존 수동 모드와 분리된 AB 수동 조건 선택 및 trial_metadata 기록 |
| `SupportPushEditorChecks.cs` | Unity Editor에서 실행할 수학/상태/씬 참조 체크 메뉴 |
| `TestMode_AB_2x2.unity` + meta | 독립적인 새 씬 |
| `EditorBuildSettings.asset` | 새 씬 활성화, 기존 씬 비활성화(파일 보존) |

실제 속도 추정 로직을 복제하거나 다른 버전으로 바꾸지 않았다. A0B0도 동일한 Native release를 실행하고 읽기 전용 진단을 남긴다. A0B1은 초기 속도를 그대로 유지하고 FixedUpdate에서만 추가 힘을 가한다. A1은 native velocity가 적용된 프레임의 끝에서 초기 선속도를 한 번 수정한다. 이는 기존 프로젝트의 deferred detach 처리 패턴을 재사용한 것이며 실제 XRI 3.3.2의 타이밍은 Play Mode와 기기에서 반드시 확인해야 한다.

## 8. 실행 방법

1. ZIP을 새 폴더에 푼다. Unity Hub에 `Assets`, `Packages`, `ProjectSettings`가 들어있는 폴더를 추가하고 Unity 6000.3.24f1로 연다. 기존 프로젝트 위에 덮어쓰지 않는 것을 권장한다.
2. `Assets/Scenes/TestMode_AB_2x2.unity`를 연다. `File > Build Profiles`에서 새 씬이 활성인지 확인한다. Android/Quest 기존 설정을 사용한다.
3. Console에서 컴파일 오류가 없는지 확인한다. `Throw Research > A-B > Validate Scene and Synthetic A-1 B-1` 메뉴를 실행한다. PASS 메시지는 Unity 안에서 실행한 뒤에만 실제 확인된 것이다.
4. `ThrowLogic > Support Push Throw Algorithm`에서 초기 설정 확인 후 기기로 Build And Run. APK는 이번 제공물에 포함되어 있지 않다.
5. 공을 잡기 전 오른쪽 컨트롤러 B 버튼 짧게(0.5초 미만): A만 토글. 길게(0.5초 이상): B만 토글. 키보드 1=A0B0, 2=A1B0, 3=A0B1, 4=A1B1. 공을 잡고 오른쪽 A 버튼을 눌러 녹화를 시작한 뒤 투척한다. 기존 모드의 thumbstick correction 토글은 새 씬에 없다.
6. 기존 Controller/Ball CSV 및 `trial_metadata.json` 확인. `conditionName`과 `postCorrectionConfiguredForCondition`, 새 `supportPush` 객체가 기록된다. `baselineVelocity`, `initialVelocity`, `fixedPushDirection`, `appliedLiftDegrees`, `signedYAtRelease`, `releaseAngularSampleValid`, `peakPushAngularSpeed`, `commandedAddedSpeed`, `pushStartTime`, `pushStopTime`, `stopReason`, 사용 파라미터를 확인한다. 시간 값은 Unity 게임 시간 기준, -1은 미발생이다. B OFF이면 시작/종료 시간은 미발생. B ON이 곧 실제 힘 적용을 의미하지 않으므로 `bStarted` 및 `commandedAddedSpeed`를 확인한다. 앱 로그는 보조 수단이다.

## 9. 검증 계획 및 한계

- A0B0의 native release 포즈·선속도·스핀을 기존 R0V0와 동일한 입력/조건에서 검증한다. A0B0의 `nativeCaptured`는 true, `baselineVelocity=initialVelocity`, `commandedAddedSpeed=0`이어야 한다. 물리 설정은 그대로지만 새 씬의 실제 실행 동등성은 아직 입증되지 않았다.
- A1B0: `|initialVelocity|=|baselineVelocity|`, 수평 방위각 동일, pitch만 +10°(상한/예외 제외), B 속도 추가량 0.
- B 부호 검증: 자연스러운 오버핸드 손바닥 굽힘에서 `signedYAtRelease` 및 시작 여부를 확인. 반대 부호라면 negativeYIsPush를 바꾸고 재검증. 자세 차분 및 회전 방향을 직접 로그/기기 동작과 대조한다.
- A0B1: 초기 벡터 동일, 밀어내는 회전 때만 힘 적용. 정지/반대 회전/종료 이후 회전에서 추가 힘 없음. 60ms 늦은 시작 허용 및 최대 시간/누적 상한 확인.
- A1B1: A 초기 속력 유지 및 B 방향의 A 독립성 검증. 두 효과가 상쇄·상승하는지 테스트.
- 기기에서 추적 손실·공 충돌·리셋·비정상 속도·수직 투척·손목만 비틀기 등 예외 확인. A의 0.05 m/s 이상 느린 놓기에도 보정이 적용될 수 있으므로 필요시 투척 판정 조건을 이후 검토한다.
- 오프라인 `ThrowEvaluation`의 기존 C/Proposed 재생 알고리즘은 수정하지 않았다. AB의 native XRI detach 및 B 후속 힘을 오프라인 재현하거나 정식 분석을 자동 수행하는 기능은 이번 범위 밖이다.
- 현재 환경에는 Unity Editor 및 Quest가 없다. 실제 C# 컴파일, XRI 패키지 실행, Play Mode, Android 빌드, 버튼/HUD/CSV 실측, 실기기 타이밍 및 부호 검증은 수행하지 못했다. 동봉된 정적 검증 기록은 이 제한을 대체하지 않는다.
