# 작업 2 마무리 — Floor Impact 점검

검사일: 2026-10-25. 기준: 현재 로컬 TestMode/ThrowEvaluation과 작업 2에서 생성한 실제 Attempt 10개. Algorithm C, Replay 입력/40ms Held pose 정책, 물리 설정 및 기존 연구 CSV는 변경하지 않았다.

## 원인 확인

004·008은 **Floor 범위 안에서 두께 없는 Plane MeshCollider를 통과한 물리 충돌 미검출**이다. 현재 Ball의 Collision Detection은 Discrete다. 동일한 Scene과 발사 상태를 실제 Unity 6000.3.24f1 Play Mode에서 재실행했으며 기존 CSV의 모든 위치가 0.1mm 이내로 재현됐다.

| 확인 항목 | Attempt 004 | Attempt 008 |
|---|---|---|
| 바닥을 지나는 물리 step의 CSV 시각 | 42.983420171 | 68.448625055 |
| step 직전 공 중심 world 좌표 | (-0.957901, 0.108521, -6.928985) | (-1.332830, 0.124351, -4.672442) |
| step 직후 공 중심 world 좌표 | (-0.949398, -0.022092, -7.063112) | (-1.333128, -0.003478, -4.756757) |
| 같은 이동 구간의 진단 SphereCast | Plane 검출 | Plane 검출 |
| 독립 관찰 컴포넌트 Floor Enter / Stay | 0 / 0 | 0 / 0 |
| 통과 시 Recorder 상태 | 기록 중 | 기록 중 |
| 저장된 impact 행 | 0 | 0 |

Plane은 중심 (0,0,0), world X/Z 범위 -25~25m이고 두 공 모두 최초 바닥 통과 당시 이 범위 안이었다. 10초 후에는 범위 밖까지 이동하지만 최초 미검출 원인이 바닥 범위 부족인 것은 아니다. 진단 SphereCast는 저장된 공 반지름 약 0.075m로 해당 물리 step의 이동 경로를 검사한 **진단 질의**다. 이 질의의 교차점은 실제 impact로 간주하지 않았으며, CSV나 마커에 쓰지 않았다.

독립 관찰 컴포넌트는 실제 Unity OnCollisionEnter/OnCollisionStay를 별도로 세었다. 004·008에서는 두 콜백 모두 0이고 기록기는 계속 활성 상태였다. 따라서 Recorder가 받은 Floor 충돌을 필터링하거나 저장 중 누락한 문제가 아니다. 다른 8개에서는 Floor Enter 1회와 impact 행 1개가 일치했다.

확인한 것은 **현재 Discrete + Plane MeshCollider 조건에서의 실제 통과 및 충돌 콜백 부재**다. PhysX 내부의 접촉 생성/삼각형 뒷면 처리까지 엔진 소스로 확정한 것은 아니다. 연속 충돌이나 다른 바닥으로 바꾸는 실험은 이번 작업에서 하지 않았다.

## 물리 조건 비교 및 보존

TestMode와 ThrowEvaluation의 Ball/Cube/Plane 위치·회전·스케일, Collider 유형·치수·활성/trigger·contact offset·material·layer override, Rigidbody 질량·감쇠·중력·kinematic·collision detection·interpolation·constraints·solver 설정을 비교했다. 검사한 값은 일치했다. 물리 갱신 간격과 중력은 같은 프로젝트 설정을 사용하며 약 0.02초와 (0,-9.81,0)이다. Ball은 mass 0.2, linear damping 0, angular damping 0.05, Discrete이고, Plane은 scale (5,1,5)의 비볼록 MeshCollider다.

Evaluation은 기존 구조대로 분리된 PhysicsScene을 같은 간격으로 Simulate한다. TestMode의 실제 XR 실행과 스케줄링까지 완전히 동일하다고 검증한 것은 아니다. 이번 작업에서는 Scene, Collider, Rigidbody, ProjectSettings, timestep, 충돌 검출 모드 및 Live 코드를 변경하지 않았다.

향후 해결 대안은 Ball의 연속 충돌 검출 적용, 두께 있는 바닥 Collider 사용, 물리 timestep 축소다. 어느 방법이 두 Attempt를 해결하는지 아직 비교 검증하지 않았으며, 특히 Cube 같은 동적 물체와의 충돌까지 고려해야 한다. 채택할 경우 **TestMode와 Evaluation에 동일 조건으로 적용하고 재검증**해야 한다. Evaluation에만 변경하면 물리 조건 일치가 깨진다. 기존 결과는 그대로 보관하고 변경된 설정의 결과는 별도로 생성해야 한다.

## 수정 완료

- `Assets/ThrowResearch/Scripts/Evaluation/BallTrajectoryVisualizer.cs`: impact 없이 끝난 Proposed의 실제 기록 전체를 주황색 점선으로 표시한다. Release 표시는 유지하고 impact 표시는 활성화하지 않는다. 완료 궤적의 실선, 어두운 release 구, impact 반 구와 Baseline release→regrab 제외 규칙은 유지한다. Playback 시간에 따라 실제 기록 선이 늘어난다. 표시 전용 texture/material을 정리한다.
- `Assets/ThrowResearch/Scripts/Evaluation/ThrowEvaluationManager.cs`: 미완료 점선 안내 및 Show All 설명을 추가했다. `Frame Incomplete Trajectory`는 바닥 아래의 전체 기록까지 카메라 범위에 포함하는 표시 전용 옵션이다. 기본값 false로 기존 구도를 유지한다. 켜면 측면/대각선의 전체 범위 관찰이 가능하고, 측면의 깊이 및 far clipping도 범위에 맞춘다. 사용자 시점의 기존 고정 정책은 유지한다.
- `Assets/ThrowResearch/Scripts/Evaluation/Editor/AlgorithmCReplayChecks.cs`: 미완료 Proposed도 표시하는 새 요구에 맞춰 기존 회귀 검사의 표시 개수 기대값만 갱신했다.
- `Assets/ThrowResearch/Scripts/Evaluation/FloorImpactProbe.cs`와 `.meta`: 검사 중에만 붙이는 독립 충돌 관찰 컴포넌트. UNITY_EDITOR에서만 존재하며 Scene에 저장하지 않는다.
- `Assets/ThrowResearch/Scripts/Evaluation/Editor/FloorImpactAuditChecks.cs`와 `.meta`: Scene 물리 비교, 실제 10개 재실행, 진단 sweep/콜백/CSV 재현, 표시 및 파일 보존 검사.
- `Assets/ThrowResearch/Scripts/Evaluation/README.md`: 미완료 결과 관찰 방법과 진단 실행 방법 추가.

이번 작업에서 Algorithm C, ThrowBall, ControllerReplayAdapter, BallTelemetryRecorder 및 Scene 파일은 추가 수정하지 않았다. 기존 작업의 미커밋 변경은 그대로 유지한다.

## 사용 방법

1. ThrowEvaluation Play Mode에서 Attempt Folder Path에 004 또는 008 폴더를 지정하고 Load Baseline을 누른다.
2. Playback Results를 누르면 이미 저장된 Proposed CSV를 읽어 Baseline과 함께 재생한다. 알고리즘을 다시 실행하지 않는다. Show All은 움직이는 공을 숨기고 기록된 궤적 전체를 표시한다.
3. 미완료 Proposed는 점선과 release 구로 표시되고 impact 반 구는 없다. 기본 구도에서는 바닥 아래 경로 일부가 시야 밖일 수 있으나 데이터/선은 잘리지 않는다.
4. 바닥 아래 마지막 기록까지 한 화면에 보려면 Manager Inspector의 Frame Incomplete Trajectory를 켜고 측면 또는 대각선을 선택한다. 끄면 기존 범위로 돌아간다. 약 470m 아래의 기록까지 포함하므로 공·Cube·정상 궤적은 매우 작아지는 것이 정상이다.
5. 기존 결과가 있으므로 Run Proposed를 다시 누를 필요가 없다. 기존 덮어쓰기 차단은 유지한다.

## 검증 결과

- Runtime/Editor C# 컴파일 통과. Unity 복제 프로젝트의 실제 Scene에서 Play Mode 진단 통과.
- 실제 Attempt 10개 재실행: 004·008의 동일 미검출 재현, 다른 8개 Floor Enter/impact 정상. 모든 Proposed sample 위치가 보관 CSV와 0.1mm 이내로 일치.
- 미완료 점선 객체 활성화, 기록의 마지막 위치까지 선 데이터 일치, 실제 release 표시, impact 표시 비활성화 확인. 정상 완료 8개의 impact 표시 유지 확인.
- Playback의 점진적 선/이동 공, Show All에서 이동 공 숨김, 카메라 3종 전환, 기존 카메라/UI 배치 검사 통과. 전체 범위 옵션과 기본 관찰 범위 복귀 검사 포함.
- 기존 작업 1 입력 검증과 작업 2 Algorithm C 회귀 검사 통과: 실제 10개, Release 경계, xri_select와 독립 판단, 과거 Held pose/40ms 제한, 프레임/배속 변경의 재현성, Cancel/실행 불가, 저장/재로딩, 기존 파일 보호.
- 보호 대상 40개(Controller 10 + Baseline Ball 10 + metadata 10 + 기존 Proposed 10)의 SHA-256 변경 없음. 진단/회귀 재실행은 복제 프로젝트의 FA/CV 실행별 폴더에만 별도 CSV를 생성했다.

Unity 시작 시 SearchDatabase 인덱싱의 기존 ArgumentOutOfRangeException이 별도로 발생했다. 테스트 PASS와 별개인 Editor 환경 오류이며 전체 Unity 로그가 무오류라고 주장하지 않는다. nographics 자동 검사이므로 실제 픽셀에서 점선의 가독성, 수동 버튼/휠 입력, 원본 Editor의 실제 Game 화면, XR 기기 실행 및 Player 빌드는 이번에 확인하지 않았다.

## 미해결 및 작업 3에 대한 영향

물리 통과 현상은 그대로 남아 있다. 가짜 impact를 만들거나 기존 CSV를 수정해 완료 상태로 바꾸지 않았다. 004·008은 **알고리즘 실행/CSV 생성 성공, Floor impact 미완료**로 구분해야 한다.

Reference 로딩 및 비교 구현을 시작하는 것 자체를 막지는 않지만, 10개 전부를 정상 착지 결과로 사용해 impact 오차/precision을 평가하려면 먼저 충돌 해결 방침을 정하고 동일 조건으로 재생성하거나 두 결과를 명시적인 미완료/실패 사례로 처리해야 한다. 미완료를 정상 impact로 취급해서는 안 된다. 알고리즘 성능·발사 위치 차이·Held pose 정밀 복원·Reference 평가는 수행하지 않았다.

## 최종 Native Play Mode 검사 원문

# Floor impact native audit

Capture physics:
```
step=0.0199999921, gravity=(0.00, -9.81, 0.00), queriesHitBackfaces=False
Ball: world=(-1.207000, 1.075000, -1.376000), rotation=(0.000000, 0.000000, 0.000000, 1.000000), scale=(0.150000, 0.150000, 0.150000), layer=0
 SphereCollider: enabled=True, trigger=False, contactOffset=0.01, material=, include=0, exclude=0, priority=0
 radius=0.5, center=(0.000000, 0.000000, 0.000000), scale=(0.150000, 0.150000, 0.150000)
 rb: mass=0.2, damping=0/0.05, gravity=True, kinematic=False, collisions=True, ccd=Discrete, interpolation=None, constraints=None, solver=6/1, maxAngular=50, maxDepenetration=10, sleep=0.005
Cube: world=(-1.161580, 0.500000, -1.650600), rotation=(0.000000, 0.000000, 0.000000, 1.000000), scale=(1.000000, 1.000000, 1.000000), layer=0
 BoxCollider: enabled=True, trigger=False, contactOffset=0.01, material=, include=0, exclude=0, priority=0
 size=(1.000000, 1.000000, 1.000000), center=(0.000000, 0.000000, 0.000000)
 rb: mass=10, damping=0/0.05, gravity=True, kinematic=False, collisions=True, ccd=Discrete, interpolation=None, constraints=None, solver=6/1, maxAngular=50, maxDepenetration=10, sleep=0.005
Plane: world=(0.000000, 0.000000, 0.000000), rotation=(0.000000, 0.000000, 0.000000, 1.000000), scale=(5.000000, 1.000000, 5.000000), layer=3
 MeshCollider: enabled=True, trigger=False, contactOffset=0.01, material=, include=8, exclude=0, priority=0
 mesh=Plane, bounds=Center: (0.00, 0.00, 0.00), Extents: (25.00, 0.00, 25.00), convex=False, cooking=CookForFasterSimulation, EnableMeshCleaning, WeldColocatedVertices, UseFastMidphase

```
Evaluation physics:
```
step=0.0199999921, gravity=(0.00, -9.81, 0.00), queriesHitBackfaces=False
Ball: world=(-1.207000, 1.075000, -1.376000), rotation=(0.000000, 0.000000, 0.000000, 1.000000), scale=(0.150000, 0.150000, 0.150000), layer=0
 SphereCollider: enabled=True, trigger=False, contactOffset=0.01, material=, include=0, exclude=0, priority=0
 radius=0.5, center=(0.000000, 0.000000, 0.000000), scale=(0.150000, 0.150000, 0.150000)
 rb: mass=0.2, damping=0/0.05, gravity=True, kinematic=False, collisions=True, ccd=Discrete, interpolation=None, constraints=None, solver=6/1, maxAngular=50, maxDepenetration=10, sleep=0.005
Cube: world=(-1.161580, 0.500000, -1.650600), rotation=(0.000000, 0.000000, 0.000000, 1.000000), scale=(1.000000, 1.000000, 1.000000), layer=0
 BoxCollider: enabled=True, trigger=False, contactOffset=0.01, material=, include=0, exclude=0, priority=0
 size=(1.000000, 1.000000, 1.000000), center=(0.000000, 0.000000, 0.000000)
 rb: mass=10, damping=0/0.05, gravity=True, kinematic=False, collisions=True, ccd=Discrete, interpolation=None, constraints=None, solver=6/1, maxAngular=50, maxDepenetration=10, sleep=0.005
Plane: world=(0.000000, 0.000000, 0.000000), rotation=(0.000000, 0.000000, 0.000000, 1.000000), scale=(5.000000, 1.000000, 5.000000), layer=3
 MeshCollider: enabled=True, trigger=False, contactOffset=0.01, material=, include=8, exclude=0, priority=0
 mesh=Plane, bounds=Center: (0.00, 0.00, 0.00), Extents: (25.00, 0.00, 25.00), convex=False, cooking=CookForFasterSimulation, EnableMeshCleaning, WeldColocatedVertices, UseFastMidphase

```

|Attempt|CSV impacts|Independent Floor Enter/Stay|Center crossing and swept Floor hit|Preserved result reproduced|
|---|---:|---|---|---|
|001|1|1/0|none before recorded impact|all sample positions within 0.1mm|
|002|1|1/0|none before recorded impact|all sample positions within 0.1mm|
|003|1|1/0|none before recorded impact|all sample positions within 0.1mm|
|004|0|0/0|t=42.983420170965019; before=(-0.957901, 0.108521, -6.928985); after=(-0.949398, -0.022092, -7.063112); radius=0.07500005; step=0.0199999921; sweep=True; collider=Plane; contact=(-0.955719, 0.000000, -6.963408); normal=(0.000000, 1.000000, 0.000006); bounds=Center: (0.00, 0.00, 0.00), Extents: (25.00, 0.00, 25.00); recording=True|all sample positions within 0.1mm|
|005|1|1/0|none before recorded impact|all sample positions within 0.1mm|
|006|1|1/0|none before recorded impact|all sample positions within 0.1mm|
|007|1|1/0|none before recorded impact|all sample positions within 0.1mm|
|008|0|0/0|t=68.448625055169487; before=(-1.332830, 0.124351, -4.672442); after=(-1.333128, -0.003478, -4.756757); radius=0.07500005; step=0.0199999921; sweep=True; collider=Plane; contact=(-1.332945, 0.000000, -4.704993); normal=(0.000002, 1.000000, 0.000000); bounds=Center: (0.00, 0.00, 0.00), Extents: (25.00, 0.00, 25.00); recording=True|all sample positions within 0.1mm|
|009|1|1/0|none before recorded impact|all sample positions within 0.1mm|
|010|1|1/0|none before recorded impact|all sample positions within 0.1mm|

PASS: all 10 native Play Mode runs; unchanged physics; independent callbacks; sphere sweep; protected file hashes; incomplete/full/progressive display; complete marker regression; camera and UI geometry. Headless pixels, hardware XR and manual Game clicks remain unverified.
