# VR Throw Research – Architecture / Handoff Guide

> **목적**  
> 이 문서는 현재 VR 투척 연구 프로젝트의 **투척 아키텍처, 데이터 계약, 코드 책임, Scene 구성, 수정 시 주의점**을 한 번에 파악하기 위한 인수인계 문서다.  
> 다른 개발자나 AI가 이 문서를 읽었을 때, 기존 구조를 임의로 재설계하지 않고 바로 작업할 수 있어야 한다.

---

## 0. 가장 먼저 알아야 할 핵심

이 프로젝트는 단순히 “버튼을 놓으면 공이 날아간다”가 목적이 아니다.

연구 목적은 다음과 같다.

1. 사용자의 **실제 손/컨트롤러 motion history**
2. Grip / Trigger analog input
3. XRI baseline throw
4. 새 release-intent / throw-state 알고리즘

을 비교해서,

> **동일한 사용자 동작에 대해 어떤 투척 매핑이 더 Reference Trajectory에 가까운 결과를 만드는가**

를 평가한다.

### 절대 깨면 안 되는 원칙

- **Baseline은 XRI 기본 Throw를 그대로 사용한다.**
  - XRI의 velocity smoothing / throw logic을 재구현하거나 흉내 내지 않는다.
- **Proposed 알고리즘은 “언제 놓을지”까지 결정한다.**
  - release threshold를 공용 Policy나 Ball 코드에 하드코딩하지 않는다.
- **Proposed 알고리즘은 “어디서 / 어떤 속도로 / 어떤 각속도로 날릴지”도 결정할 수 있다.**
  - 즉 현재 손 위치가 아니라 과거 motion sample을 선택하는 backtracking이 가능해야 한다.
- **Baseline과 Proposed 모두 동일한 Ball GameObject / 동일 Rigidbody를 사용한다.**
  - 별도 Projectile GameObject를 spawn하지 않는다.
- **BallTelemetryRecorder는 동일 Ball의 Held → Flight → Impact를 계속 기록한다.**
- **Controller CSV와 Ball CSV는 평가용 데이터 계약이므로 임의로 필드를 추가/삭제하지 않는다.**
  - 스키마 변경 시 Loader / Data Model / Visualizer를 동시에 수정한다.

---

# 1. 전체 데이터 흐름

```text
Quest 3 Controller / HMD
        │
        ├──────────────────────────────┐
        │                              │
        ▼                              ▼
ThrowInputSource              ThrowTelemetryRecorder
Grip / Trigger raw            Controller CSV
        │
        │
        ├──────────────┐
        │              │
        ▼              ▼
Grab Policy     ThrowMotionHistory
(잡기만 담당)   최근 motion / input window
        │              │
        │              ▼
        │         IThrowAlgorithm
        │        언제 던질지 +
        │        어떤 ThrowState인지
        │              │
        └──────┬───────┘
               ▼
         ThrowController
               │
               ▼
          ThrowBall
        /               \
       /                 \
Baseline               Proposed
XRI Native Throw       Override ThrowState
       \                 /
        \               /
         SAME Rigidbody
               │
               ▼
      BallTelemetryRecorder
               │
               ▼
           Ball CSV
```

---

# 2. 개념 분리

## 2.1 Grab

Grab은 연구의 핵심 알고리즘이 아니다.

Grab 여부는 별도 **Grab Policy**가 판단한다.

예:

```text
Grip >= threshold
AND
Trigger >= threshold
→ Grab
```

Threshold는 Grab Policy 내부에 존재해도 된다.

### 중요한 점

Grab Policy는 **놓는 시점을 결정하면 안 된다.**

---

## 2.2 Throw / Release

Throw는 알고리즘 책임이다.

Proposed 알고리즘은 다음을 모두 결정할 수 있어야 한다.

```text
1. 지금 실제로 Ball을 손에서 분리할 것인가?
2. 어느 위치에서 날아간 것으로 볼 것인가?
3. 어느 회전 상태에서 날아갈 것인가?
4. 어느 velocity를 사용할 것인가?
5. 어느 angular velocity를 사용할 것인가?
```

따라서 release 판단을 별도 공용 threshold에 두지 않는다.

---

## 2.3 Backtracking

알고리즘이 다음처럼 판단할 수 있다.

```text
현재 손/공 위치 = B

최근 motion history 분석 결과:
"실제로는 50 ms 전 위치 A에서 놓였어야 함"

→ XRI Select 종료
→ 동일 Ball을 A로 이동
→ 추정 velocity / angular velocity 적용
→ Unity Physics 시작
```

즉 Proposed Throw는 개념적으로:

```text
Detach
→ Reposition same Ball
→ Apply initial state
→ Physics
```

이다.

---

# 3. Throw State 계약

알고리즘의 최종 출력은 다음 정보면 충분하다.

```csharp
public struct ThrowState
{
    public Vector3 position;
    public Quaternion rotation;

    public Vector3 velocity;
    public Vector3 angularVelocity;
}
```

Ball 쪽은 알고리즘이 왜 해당 값을 선택했는지 알 필요가 없다.

Estimator / Algorithm 내부에서 어떤 과거 sample을 골랐는지, 어떤 feature를 사용했는지는 알고리즘 책임이다.

---

# 4. Baseline vs Proposed

## 4.1 Baseline

Baseline은 반드시 **XRI Native Throw**다.

```text
Algorithm이 "지금 던진다" 판단
        ↓
XRGrabInteractable.throwOnDetach = true
        ↓
EndManualInteraction()
        ↓
XRI가 기존 방식으로 Rigidbody velocity 계산
        ↓
Ball 비행
```

### 금지

- Baseline velocity를 직접 계산하지 않는다.
- XRI throw smoothing을 별도 코드로 복제하지 않는다.
- Baseline용 ThrowStateEstimator를 만들지 않는다.

---

## 4.2 Proposed

```text
Algorithm이 "지금 던진다" 판단
        ↓
Motion History로 ThrowState 계산
        ↓
XRGrabInteractable.throwOnDetach = false
        ↓
EndManualInteraction()
        ↓
같은 Ball Rigidbody에
position / rotation / velocity / angularVelocity 적용
        ↓
Ball 비행
```

---

# 5. 현재 권장 코드 책임

> 실제 파일명이 다르면 역할을 기준으로 맞춘다.  
> `ThrowController.cs`는 현재 `Assets/ThrowResearch/Scripts/Throw/` 아래에서 작업 중인 것으로 확인됨.

권장 구조:

```text
Assets/
└─ ThrowResearch/
   └─ Scripts/
      ├─ Throw/
      │  ├─ ThrowController.cs
      │  ├─ ThrowBall.cs
      │  ├─ ThrowInputSource.cs
      │  ├─ ThrowMotionHistory.cs
      │  ├─ ThrowState.cs
      │  ├─ ThrowDecision.cs
      │  ├─ IThrowAlgorithm.cs
      │  ├─ IGrabPolicy.cs
      │  ├─ GripTriggerGrabPolicy.cs
      │  ├─ XriBaselineThrowAlgorithm.cs
      │  └─ TestBacktrackThrowAlgorithm.cs
      │
      ├─ Telemetry/
      │  ├─ ThrowTelemetryRecorder.cs
      │  ├─ BallTelemetryRecorder.cs
      │  └─ ThrowTrialManager.cs
      │
      └─ Visualization/
         ├─ CsvThrowLoader.cs
         ├─ ThrowData.cs
         └─ ThrowVisualizer.cs
```

---

# 6. 클래스별 책임

## `ThrowInputSource`

### 책임
- Grip raw analog
- Trigger raw analog

### 하지 말아야 할 것
- Threshold 판정
- Grab 판정
- Throw 판정

예:

```csharp
public float GripValue { get; private set; }
public float TriggerValue { get; private set; }
```

---

## `IGrabPolicy`

### 책임
- 현재 입력으로 Grab할지 결정
- Throw 후 즉시 재Grab되는 것을 방지하는 reset/re-arm 처리

### 하지 말아야 할 것
- Release 판단
- ThrowState 계산
- Rigidbody 조작

---

## `GripTriggerGrabPolicy`

현재 기본 구현용.

예:

```text
Grip 충분히 누름
+
Trigger 충분히 누름
→ Grab
```

Grab threshold는 이 클래스에 있어도 된다.

---

## `ThrowMotionHistory`

### 책임
잡혀 있는 동안 최근 motion을 시간 순서대로 유지한다.

저장 대상 예:

```text
time

hand position / rotation
hand velocity / angular velocity

ball position / rotation

head position / rotation

grip
trigger
```

### 중요한 점
- 최근 일정 시간만 유지
- 알고리즘이 future sample을 볼 수 없게 설계
- CSV replay에서도 동일한 시간순 처리 구조를 사용할 수 있어야 함

---

## `IThrowAlgorithm`

### 가장 중요한 인터페이스

알고리즘은 **release timing과 throw state를 같이 결정한다.**

개념:

```csharp
bool TryDecide(
    ThrowMotionHistory history,
    out ThrowDecision decision);
```

반환값:

```text
false
→ 아직 Ball을 놓지 않음

true
→ 지금 Throw 실행
```

---

## `ThrowDecision`

두 종류의 실행을 구분한다.

```text
XriNative
→ Baseline

OverrideState
→ Proposed
```

예:

```csharp
public enum ThrowExecutionType
{
    XriNative,
    OverrideState
}
```

---

## `XriBaselineThrowAlgorithm`

### 책임
- Baseline에서 “언제 놓을지” 판단
- 실제 투척 velocity 계산은 XRI에 맡김

Baseline release rule / threshold가 필요하면 **이 알고리즘 내부에 존재**한다.

공통 Grab Policy나 Ball 코드에 넣지 않는다.

---

## `TestBacktrackThrowAlgorithm`

### 목적
연구 알고리즘이 아니다.

전체 파이프라인 테스트용:

```text
release 조건 발생
→ N ms 전 sample 선택
→ 그 sample의 position / velocity 등을 ThrowState로 반환
```

A 조원이 실제 Proposed 알고리즘을 만들면 이 구현을 교체한다.

---

## `ThrowController`

### 책임
전체 orchestration.

```text
Not Holding
→ Grab Policy 확인
→ manual XRI Grab

Holding
→ MotionHistory Capture
→ Active IThrowAlgorithm.TryDecide()
→ decision 발생 시 ThrowBall.ExecuteThrow()
```

### 매우 중요

XRI Select Input은 자동 Grip Select를 사용하지 않고 **manual interaction으로 통제**한다.

XRI 3.x에서는:

```csharp
StartManualInteraction(IXRSelectInteractable)
```

오버로드를 사용한다.

구형:

```csharp
StartManualInteraction(XRBaseInteractable)
```

은 obsolete error가 발생한다.

---

## `ThrowBall`

Ball GameObject에 붙는다.

### 책임
- XRI baseline 실행
- Proposed override state 실행
- 동일 Rigidbody 사용

### Baseline

```text
throwOnDetach = true
EndManualInteraction()
```

### Proposed

```text
throwOnDetach = false
EndManualInteraction()
same Rigidbody에 ThrowState 적용
```

### 절대 금지
- 별도 projectile GameObject 생성
- Baseline XRI throw 재구현

---

# 7. Ball GameObject 구성

권장:

```text
Ball
├─ Mesh Renderer
├─ Collider
├─ Rigidbody
├─ XR Grab Interactable
├─ ThrowBall
└─ BallTelemetryRecorder
```

동일 Ball 하나가:

```text
Held
→ Throw
→ Flight
→ Impact
```

전체 lifecycle을 가진다.

---

# 8. Right Controller 구성

```text
Right Controller
├─ 기존 XRI Interactor
├─ ThrowInputSource
├─ ThrowMotionHistory
├─ ThrowController
└─ ThrowTelemetryRecorder
```

`ThrowController`와 `ThrowTelemetryRecorder`는 동일한 실제 controller motion을 사용한다.

---

# 9. Telemetry – Controller CSV

## 현재 핵심

기존 `ThrowTelemetryRecorder`는 이미 XR runtime에서:

```text
CommonUsages.grip
CommonUsages.trigger
```

를 raw analog로 읽고 있다.

따라서 Trigger를 새로 구현할 필요는 없다.

---

## Controller CSV V1 확정

```text
time
frame
sample_interval
sample_hz

world_px
world_py
world_pz

world_rx
world_ry
world_rz
world_rw

head_px
head_py
head_pz

head_rx
head_ry
head_rz
head_rw

local_px
local_py
local_pz

local_rx
local_ry
local_rz
local_rw

runtime_vx
runtime_vy
runtime_vz

runtime_avx
runtime_avy
runtime_avz

calc_vx
calc_vy
calc_vz

calc_avx
calc_avy
calc_avz

grip
trigger

xri_select

is_tracked
tracking_state
```

---

## 제거 대상

기존 Recorder의 아래 필드는 더 이상 데이터 계약에 쓰지 않는다.

```text
xri_grab
grab_pressed
grab_down_event
grab_up_event
```

이 값들은 기존 Select Input Action에 종속되어 있었고, manual XRI interaction 구조에서는 실제 Select 상태와 일치하지 않을 수 있다.

---

## `xri_select`

의미:

> Right-hand XRI Interactor가 실제로 현재 Object를 Select 중인가?

따라서 버튼 Action이 아니라 실제 Interactor 상태를 사용한다.

개념:

```csharp
bool xriSelect =
    interactor != null &&
    interactor.hasSelection;
```

---

# 10. Ball CSV

Ball CSV의 목적은 단순하다.

> 어떤 Mapping 결과로 Ball이 실제로 어떻게 날아갔는가?

## 권장 확정 스키마

```text
time
fixed_time
frame
sample_interval

px
py
pz

rx
ry
rz
rw

vx
vy
vz

avx
avy
avz

held

impact_event
impact_x
impact_y
impact_z
```

---

## `held`

가장 중요한 경계 값이다.

```text
held = 1
held = 1
held = 1
held = 0   ← 이 sample부터 flight trajectory
held = 0
held = 0
```

평가 코드에서는 첫 `held == 0` 이후를 투척 궤적으로 사용하면 된다.

---

## 굳이 넣지 않는 값

현재 연구 평가 목적에서는 아래 정보는 Ball CSV에 필수가 아니다.

```text
release_event
throw_commit_event
launch_event
estimated_release_time
estimated_source_time
```

알고리즘 내부에서 어느 과거 sample을 골랐는지는 Ball trajectory 평가에 직접 필요하지 않다.

---

# 11. Proposed Ball Telemetry에서 반드시 지켜야 할 것

잘못된 예:

```text
held=1, position=B

held=0, position=B   ← detach만 된 상태가 먼저 기록됨
held=0, position=A   ← 다음 sample에서 보정됨
```

원하는 결과:

```text
held=1, position=B

held=0, position=A, velocity=correctedV
held=0, ...
```

즉 **첫 flight sample부터 보정된 ThrowState**여야 한다.

BallTelemetryRecorder의 sampling timing과 ThrowBall의 override timing을 확인할 것.

---

# 12. Trial / 파일 관계

한 Trial은 최소:

```text
<TRIAL_ID>_controller.csv
<TRIAL_ID>_ball.csv
```

형태로 연결한다.

예:

```text
20261002_203100_123_trial_001_controller.csv
20261002_203100_123_trial_001_ball.csv
```

두 파일은 동일 Trial의:

```text
Controller CSV
→ 사용자가 어떻게 움직였는가

Ball CSV
→ 그 Mapping 결과 Ball이 어떻게 날아갔는가
```

를 표현한다.

---

# 13. Visualizer / CSV Loader

현재 `CsvThrowLoader`는 기존 schema에 종속된 부분이 있다.

## 반드시 수정할 부분

기존:

```text
xri_grab
grab_pressed
grab_down_event
grab_up_event
```

대신:

```text
xri_select
```

만 읽는다.

---

## Latest File 선택 버그

기존 Loader가:

```csharp
EnumerateFiles(folder, "*.csv")
```

로 최신 파일을 찾으면

```text
_controller.csv
_ball.csv
```

중 Ball CSV를 집어올 수 있다.

Controller motion visualizer에서는 반드시:

```csharp
EnumerateFiles(folder, "*_controller.csv")
```

로 제한한다.

---

# 14. ThrowData

Controller CSV와 동일한 모델로 맞춘다.

입력 관련 필드는:

```csharp
public float grip;
public float trigger;
public bool xriSelect;
```

기존:

```text
xriGrab
grabPressed
grabDownEvent
grabUpEvent
```

는 제거한다.

---

# 15. ThrowVisualizer

기존 Visualizer는 다음을 이미 수행한다.

- Hand trajectory
- HMD trajectory
- Grip 기반 sample point color
- Head points
- Head/Hand pair line
- HMD forward arrow
- 간이 Arm IK
- Pose scrubber
- Auto playback

이 Scene은 **디버그 / motion inspection 용도**다.

알고리즘 실행 Scene의 핵심 의존성으로 만들지 않는다.

---

## Grip + Trigger 시각화

Grip 하나만 binary/event처럼 보여주지 말고 두 analog 값을 하나의 2D color map으로 표현하는 것이 권장된다.

4개 corner color:

```text
Grip=0 Trigger=0 → Both Released
Grip=1 Trigger=0 → Grip Only
Grip=0 Trigger=1 → Trigger Only
Grip=1 Trigger=1 → Both Pressed
```

중간 값은 bilinear interpolation한다.

개념:

```csharp
Color triggerOff =
    Color.Lerp(
        bothReleasedColor,
        gripOnlyColor,
        grip
    );

Color triggerOn =
    Color.Lerp(
        triggerOnlyColor,
        bothPressedColor,
        grip
    );

Color result =
    Color.Lerp(
        triggerOff,
        triggerOn,
        trigger
    );
```

이렇게 하면 trajectory sample point의 색 변화만으로 Grip / Trigger가 연속적으로 풀리는 과정을 볼 수 있다.

---

# 16. Scene 책임

## Capture / Runtime Scene

Quest 필요.

책임:

```text
실제 XR motion
→ Controller telemetry
→ Grab / Throw
→ Ball telemetry
```

---

## Algorithm Evaluation Scene

Quest 없이도 CSV replay 기반으로 개발 가능하도록 한다.

A 조원 주요 책임:

```text
Controller CSV
→ 순차 replay
→ recent motion window
→ Proposed IThrowAlgorithm
→ ThrowState
→ Unity Ball simulation
→ Proposed Ball trajectory
```

### 중요
CSV 전체 배열을 한 번에 보고 future sample을 사용하지 않는다.

실시간과 동일하게:

```text
sample 1
sample 2
sample 3
...
```

순차 입력을 기준으로 개발한다.

---

## Result Evaluation Scene

B 조원 주요 책임:

입력:

```text
Baseline Ball trajectory
Proposed Ball trajectory
Reference trajectory
```

출력:

```text
Trajectory RMSE
Impact Error
Precision / dispersion
```

---

## Debug Visualizer Scene

기존 `CsvThrowLoader + ThrowVisualizer`.

연구 pipeline의 중심이 아니라 사람이 motion을 확인하기 위한 도구다.

---

# 17. 조원별 경계

## XR / Capture 담당

책임:

```text
XRI runtime
Grab / Throw infrastructure
Controller CSV
Ball CSV
실제 Quest trial
```

---

## A – Throw Algorithm

책임:

```text
Motion History
Release timing
ThrowState estimation
Proposed mapping
```

A가 반환해야 하는 최종 결과:

```text
ThrowDecision
+
ThrowState
```

A는 Ball CSV 평가 코드를 건드릴 필요가 없다.

---

## B – Evaluation

책임:

```text
Ball trajectory load
Reference trajectory load
trajectory alignment
RMSE
impact error
precision
```

B는 controller input / release algorithm을 수정하지 않는다.

---

# 18. 다른 AI가 작업할 때 반드시 지킬 규칙

## 수정 전에

1. 실제 현재 파일을 먼저 읽는다.
2. 존재하지 않는 클래스를 있다고 가정하지 않는다.
3. 기존 클래스 이름을 멋대로 바꾸지 않는다.
4. XRI 버전을 확인한다.
5. `XRBaseInteractor.StartManualInteraction`은 XRI 3.x 최신 인터페이스를 사용한다.

---

## 하지 말 것

### 1. 별도 Projectile 생성 금지

```text
HeldBall
→ Spawn Projectile
```

식으로 만들지 않는다.

**같은 Ball / 같은 Rigidbody / 같은 BallTelemetryRecorder**를 사용한다.

---

### 2. Baseline XRI Throw 복제 금지

Baseline은 반드시 Native XRI.

---

### 3. Release Threshold를 Grab Policy에 넣지 말 것

```text
Grab threshold
→ Grab Policy

Release timing
→ IThrowAlgorithm
```

---

### 4. Grip / Trigger raw data를 binary event로 대체하지 말 것

알고리즘이 analog 변화를 사용해야 한다.

---

### 5. CSV schema 임의 변경 금지

변경 필요 시 반드시 동시에 수정:

```text
Recorder
ThrowData
CsvThrowLoader
Visualizer
A/B 분석 코드
```

---

### 6. Future Sample 사용 금지

Proposed runtime algorithm은 현재 시점까지의 motion history만 사용한다.

과거 sample 선택(backtracking)은 가능하다.

미래 sample 참조는 실시간에서는 불가능하다.

---

# 19. 작업 시작 시 체크리스트

다른 AI / 조원이 이 프로젝트를 받았으면 먼저 다음을 확인한다.

```text
[ ] XR Interaction Toolkit version
[ ] Right Controller Interactor 타입
[ ] ThrowController Inspector 연결
[ ] XRI Select Input 자동 동작 비활성화 여부
[ ] Manual Grab 정상 동작
[ ] Baseline Native XRI Throw 정상 동작
[ ] Proposed throwOnDetach=false 정상 동작
[ ] Same Ball Rigidbody override 정상 동작
[ ] ThrowTelemetryRecorder grip/trigger raw 기록
[ ] xri_select가 actual Interactor state인지 확인
[ ] BallTelemetryRecorder held 기록
[ ] First held=0 sample이 올바른 flight state인지 확인
[ ] Controller/Ball CSV 동일 Trial ID
[ ] CsvThrowLoader가 *_controller.csv만 선택
[ ] Visualizer가 최신 schema를 읽는지 확인
```

---

# 20. 가장 중요한 한 문장

> **Grab은 Policy가 결정하고, Throw는 알고리즘이 결정하며, Baseline은 XRI Native Throw를 유지하고, Proposed는 동일 Ball의 Rigidbody initial state를 override한다. Controller CSV는 사용자 motion/input을, Ball CSV는 실제 projectile trajectory를 기록한다.**

---

# 21. 현재 코드 기준 참고 사항

현재 확인된 `ThrowTelemetryRecorder`는 이미 XR runtime에서:

```text
CommonUsages.grip
CommonUsages.trigger
```

를 읽는다.

따라서 Trigger raw telemetry는 이미 존재한다.

현재 수정 핵심은 기존:

```text
xri_grab
grab_pressed
grab_down_event
grab_up_event
```

의 Select-Input 의존 상태를 제거하고,

```text
xri_select
```

를 실제 XRI Interactor selection state로 기록하도록 바꾸는 것이다.

또한 현재 `CsvThrowLoader`는 이전 컬럼 이름을 읽고 있으므로 Recorder schema 변경과 함께 반드시 수정해야 한다.

---

# 22. 2026-10-09 Capture 저장 및 Reference Generator 업데이트

- 수집 CSV는 `Application.persistentDataPath/ThrowTelemetry/Trials/<trial_id>/`에 Controller/Ball을 함께 보관한다.
- Reference CSV는 `Application.persistentDataPath/ThrowTelemetry/Reference/<reference_id>/`에 저장한다.
- `ThrowCsvStorage`는 플랫폼별 영구 저장 경로, Trial 디렉토리 생성, 기존 루트 CSV의 정리 및 덮어쓰기 방지를 담당한다.
- `CsvThrowLoader`는 이미 `xri_select`를 사용하며, 최신 파일 검색은 Trial 하위 폴더와 기존 루트의 Controller CSV를 대상으로 한다.
- 현재 실제 Ball CSV 계약은 `is_held,release_event,impact_event`를 포함하는 23개 컬럼이다. 위의 초기 설계 예시 `held`와 구별해야 한다. 이번 변경에서 CSV 컬럼은 변경하지 않았다.
- `TrajectoryGenerator.unity`의 `BallLaunch`는 같은 공의 초기 상태를 설정한 후 `BeginReferenceTrial` → `RecordExternalRelease`로 첫 발사 행을 즉시 기록한다. 충돌/시간 제한/수동 종료 후 Reference CSV를 저장한다.
- 상세 사용법은 `Assets/ThrowResearch/Scripts/Trajectory/README.md`를 참조한다.
- 조원 소유 영역인 Evaluation 폴더 및 관련 씬·기능은 본 작업 범위에서 제외한다. 공유 Recorder의 기존 replay 저장 경로와 동작은 유지한다.
