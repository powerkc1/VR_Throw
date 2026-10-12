# Throw Evaluation

Architecture authority: `VR_Throw_Architecture_Handoff.md`. Existing algorithm contracts and Capture CSV schemas are unchanged.

## Open the scene

Open `Assets/Scenes/ThrowEvaluation.unity` and enter Play Mode. Baseline loads automatically from the supplied sample. Cyan is Baseline, orange is Proposed. Only recorded release→impact segments are drawn; regrab/unfinished segments remain in the data but are hidden. Darker spheres mark release; ball-sized spheres centered on the floor contact show an above-ground hemisphere in the original trajectory color. Playback Results reveals these paths progressively using absolute CSV time; Show All restores complete paths and hides moving balls.

### 카메라 시점 전환과 한글 UI

Evaluation Camera는 하단 버튼으로 측면·대각선 위·사용자 시점(임시)을 전환합니다. 측면은 직교 투영이며 궤적과 받침대가 화면에 들어오도록 Orthographic Size를 자동으로 맞춥니다. 대각선은 이전 Evaluation Camera의 관찰 방향을 유지하는 원근 투영(FOV 60도)이며, 잡힌 동안의 공 위치와 비행 경로가 들어오도록 거리를 맞춥니다. 화면 비율이 바뀌면 다시 맞추고, Proposed/Reference 결과가 추가되면 그 범위도 포함합니다. Plane 전체 크기를 기준으로 확대 범위를 정하지는 않습니다. Camera Transform Scale은 `(1,1,1)`입니다. Game 탭의 Scale은 Editor 미리보기 확대율이므로 이 카메라의 물리·시각 좌표와 별개입니다.

사용자 시점은 더 넓은 원근 투영(기본 FOV 90도, Inspector의 User View Field Of View에서 조정)입니다. Controller CSV 시작 sample의 HMD 위치·회전 한 개를 참고한 고정 화면이며, Controller/HMD 동작을 따라 재생하지 않습니다. 유효한 HMD 기록이 없으면 Scene 시작 시 공이 놓인 Cube 영역 뒤쪽에 대략적인 관찰 위치를 정합니다. HMD 기록 또는 임시 방향에 기본 12도의 아래보기 각도를 추가합니다(Inspector: User View Look Down Degrees). 따라서 화면은 관찰용으로 조정된 시점이며 실제 HMD 방향을 그대로 재현한 결과가 아닙니다. 이는 카메라 표현만을 위한 값이며 Proposed 알고리즘의 history나 held Ball pose로 전달하지 않습니다.

Playback Results에서만 Ball CSV의 world 위치·회전으로 색상별 공 표시 모델을 움직입니다. 잡기 전 unheld 구간에서는 공을 숨기며, held 구간에서도 기록된 공 좌표를 그대로 사용합니다. Controller 위치를 공 위치로 대체하지 않습니다. 화면 표시만을 위해 같은 상태의 인접 sample 사이를 보간하며 release/regrab/impact 경계는 보간하지 않습니다. 보간 값은 알고리즘·Motion History·Rigidbody·CSV 저장에 전달되지 않습니다. impact 시점에는 움직이는 공을 숨기고 접촉점의 반 구만 남깁니다. 실제 물리 Ball의 Renderer는 Proposed 실행 중에도 숨깁니다. Rigidbody 및 collider 동작은 유지합니다.

표시 모델에는 Rigidbody가 없고 Collider를 즉시 비활성화해 물리에 영향을 주지 않습니다. Proposed 계산 중에는 기존 실제 Ball의 Renderer를 표시하고 Proposed 재생 모델은 숨겨 중복 표시하지 않습니다. 저장된 결과 재생 중에는 실제 물리 Ball의 Renderer를 숨기며 물리 계산을 다시 실행하지 않습니다. Capture 좌표를 바꾸지 않은 현재 Evaluation Scene에서만 같은 world 좌표로 환경에 맞습니다. 환경을 옮기거나 회전·스케일을 변경하면 별도의 정합이 필요합니다. Baseline 시각화가 가능하다는 사실은 Proposed의 held pose 재현 조건을 해결하지는 않습니다.

기존 안내와 실행 버튼 네 개는 상단 위치를 유지합니다. 시점 버튼 세 개만 화면 맨 아래의 얇은 바에 배치하고, 카메라는 두 UI 영역 사이에 표시합니다. UI 글자와 버튼 크기는 Game 화면 크기에 대응하고, 폭이 640px보다 좁으면 실행 버튼 네 개를 두 줄로 배치합니다. 실행 버튼 이름은 유지했고, 제목·범례·상태·입력 오류·Reference 안내는 한글입니다. 선택한 시점 버튼은 강조됩니다. 버튼에 마우스를 올리면 상단 안내 영역에 한글 기능 설명을 표시합니다. 재생 중에는 녹화 시작 기준 경과 시간도 표시합니다. 시점은 Proposed 실행 중에도 바꿀 수 있습니다.

Scene의 Throw Evaluation 컴포넌트에서 Evaluation Camera를 연결합니다. 이전에 저장한 Scene처럼 연결이 비어 있어도 실행 시 같은 Scene의 이름이 `Evaluation Camera`인 Camera를 자동으로 찾아 적용합니다. 시점 버튼은 클릭 즉시 카메라 위치·방향·투영을 적용하며 기본 시점은 측면입니다. 카메라가 없으면 Console에 연결 오류를 표시합니다.

이미 Scene을 열어 둔 상태라면 Play Mode를 종료하고 저장된 `ThrowEvaluation.unity`를 다시 열어 새 카메라 연결을 적용하세요. 이 변경은 Cube/Plane의 위치·크기·Rigidbody·Collider를 수정하지 않습니다.

The scene is created by **Throw Research > Create Evaluation Scene From Capture**. This copies the complete Ball (including child Sphere collider), Plane, Cube, and light from `TestMode.unity`; the Capture scene is not saved or modified. The Evaluation copy removes only the console logger, clears the recorder's Trial Manager reference, and disables its XRGrabInteractable. Regenerating overwrites Evaluation scene customization, so preserve any changes first.

## Inspector

On **Throw Evaluation**, the manager references Controller Loader, Ball Loader, Replay Adapter, Motion History, Proposed Algorithm, Ball, Ball Recorder, Visualizer, and copied collision environment. The generated scene wires all of these. The default algorithm is `TestBacktrackThrowAlgorithm`, a pipeline test algorithm, not a research algorithm. Replace the assigned component with an existing `IThrowAlgorithm` implementation when available.

Set `controllerCsvPath` and `baselineCsvPath` to the same trial's files. `heldStartTime` must exactly equal a Controller CSV timestamp at which the replay is explicitly declared held. It defaults to -1 and blocks execution until selected. Nothing repairs `xri_select`; the supplied sample has 672 zero values. A run evaluates one explicitly selected held episode through its algorithm release and impact/timeout; it does not infer subsequent Proposed regrabs from Baseline outcomes. The outcome model/visualizer supports multiple segments in any loaded Ball CSV.

On **Controller Replay Adapter**, choose velocity source explicitly:

- `CalculatedWorld`: recorded world pose-difference velocity, default.
- `RuntimeAsRecorded`: recorded XR feature values without automatic zero fallback or coordinate conversion. Establish their coordinate convention before using them for research. CSV does not record whether the XR velocity query succeeded.

### Required held-pose evidence

The supplied Controller CSV does not contain actual XR interactor attach pose, grab initialization, or held Ball pose. Capture uses Near/Far interaction, Ball dynamic attach disabled, and attach ease-in 0.15 seconds. A controller transform is not sufficient to establish its actual attach/held relation. Ball samples are recorded on a different clock cadence (FixedUpdate); their timestamps do not supply exact Ball pose at each Controller sample.

Consequently the supplied sample supports Baseline playback, **but Proposed simulation is deliberately blocked until held-pose evidence is supplied**. No Proposed research CSV is manufactured from an assumed `ballPosition = handPosition`.

Two explicit input options are supported:

1. `SynchronizedPoseCsv`: a separate auxiliary held-pose log with `time,px,py,pz,rx,ry,rz,rw` at the exact Controller timestamps needed until the Proposed algorithm decides. Missing timestamps stop the run without export. No interpolation, nearest future pose, or Baseline flight data is used. This auxiliary input does not change either existing Capture schema; recording it is outside this change.
2. `VerifiedRigidAttach`: independently establish a constant controller-to-ball position/rotation over the selected interval, enter that relation, and enable `rigidAttachVerified`. This is a declaration of verified input, not an automatic calibration. Do not enable it for the supplied sample without evidence, or during unverified ease-in/moving attach behavior.

No Baseline pose/velocity/release result is passed to the algorithm. Choosing a replay interval manually is explicit experiment configuration, not a Proposed release rule. The adapter feeds one row, then invokes the existing algorithm against the bounded history. `ThrowMotionHistory.BeginReplay` clears prior samples; reversed/equal controller timestamps are rejected.

## Physics and output

Evaluation moves the same copied Ball and collision environment to a local Unity Physics Scene before default physics advances them. It uses `PhysicsScene.Simulate(0.02)`; playback speed changes scheduling only, not integration step. Project gravity remains `(0,-9.81,0)` and time scale 1. Ball mass 0.2, linear damping 0, angular damping 0.05, scale 0.15, SphereCollider radius 0.5 (world radius 0.075), materials, layers, interpolation, constraints, collision mode, and Floor MeshCollider are copied. Initial dynamic environment poses are restored on each run. Flight stepping starts at the Proposed decision timestamp; this preserves the timestep but does not claim to reproduce Capture's original fixed-step phase or native smoothing.

ThrowBall applies the OverrideState on the same Rigidbody and synchronizes its Transform before telemetry transitions to released. First flight row contains that state. Subsequent rows come from Unity physics, ending on the first valid Floor collision or the configured timeout. A timeout has no fabricated impact. Replay `time` is source CSV time advanced by simulation time; `fixed_time` is elapsed replay time; `frame` is the Evaluation Unity frame, not a copied Capture frame. Multiple simulated steps in one frame can share `frame`.

Output is `Application.persistentDataPath/ThrowTelemetry/<trial_id>_proposed_ball.csv`. Existing files are protected: move/preserve an earlier result before rerunning the same trial. The 23-column Ball header remains exactly:

```csv
time,fixed_time,frame,sample_interval,px,py,pz,rx,ry,rz,rw,vx,vy,vz,avx,avy,avz,is_held,release_event,impact_event,impact_x,impact_y,impact_z
```

The held row and exact release row can share a timestamp; Ball loading permits nondecreasing time. Controller replay requires strictly increasing time. Baseline segments terminate on regrab or impact. Initial unheld rows before any release are excluded. A recorded release marker is the first observed flight row, not an inferred sub-frame release instant.

`BallTrajectoryData` is shared outcome data; `ThrowEvaluationManager.SetReference` accepts later Reference data. No RMSE, Impact Error, or Precision calculation is implemented or given a placeholder numeric value.

## Validation

Headless validation entry point: `ThrowEvaluationSceneBuilder.CreateAndValidate` in Unity 6000.3.24f1, batchmode. It builds the scene and checks copied Ball physics properties, supplied CSV schemas/counts, two flight segments, first segment regrab termination, second segment impact, causal bounded history, reverse-time rejection, reset, the existing backtrack algorithm, unknown-pose rejection, first flight state, Proposed naming, and CSV export/load round trip. Synthetic contract output lives only in `Temp/EvaluationContractChecks`, never under the research trial folder.

Headless Play Mode integration entry point: `ThrowEvaluationPlayModeChecks.Run` (batchmode without `-quit`; the checker exits Unity). It checks automatic Baseline initialization, segment line creation, no default Proposed result, frozen Ball before simulation, local physics scene isolation, one 0.02 gravity step, actual Floor collision callback/termination, atomic launch telemetry, export/load round trip, and Proposed line creation. This uses an explicitly synthetic Ball initial state and exports only to `Temp/EvaluationContractChecks`. Both checks passed in Unity 6000.3.24f1. Logs: `Temp/ThrowEvaluationValidation.log`, `Temp/ThrowEvaluationPlayMode.log`.

Manual checks:

1. Play the generated scene; verify one cyan release→impact path, one dark release sphere and one ball-sized impact hemisphere. The data still contains two segments; the release→regrab segment is not drawn.
2. Run Proposed with default missing pose/start configuration; verify it reports missing input and creates no research result.
3. Supply verified held input and select its exact Controller start time. Run Proposed; inspect orange trajectory and exported first `is_held=0` row against ThrowState.
4. Confirm Floor collision adds `impact_event=1` and ends recording. Confirm timeout produces a partial trajectory without impact.
5. Repeat at different playback speeds using preserved/removed previous output. Compare positions and velocities by simulation time, not Unity frame number.
6. Run the unchanged Capture Scene on Quest to check the original grab/native release/recording path. XR operation and held-pose equivalence need device validation.

Headless checks establish the tested synthetic physics/collision path, but do not establish rendered appearance, Quest XR behavior, exact recorded held pose, complete controller-to-flight outcome fidelity, or identical Capture/Evaluation trajectories. The supplied trial cannot validate Proposed outcome fidelity until the missing pose evidence is provided.

카메라 조정: 측면은 이전의 반대쪽에서 관찰하며 거리를 10m에서 9m로 줄였습니다. 직교 투영에서는 이동만으로 확대되지 않으므로 Orthographic Size의 여백 계수도 1.18에서 1.12로 줄여 조금 확대합니다. 대각선은 회전·관찰 벡터를 유지하면서 거리 여백 계수를 1.18에서 1.02로 줄여 가까이 관찰합니다. Cube/Plane과 공의 좌표·물리 조건 및 기존 UI 위치는 변경하지 않습니다.

추가 시점 조정: 측면은 반대쪽 측면을 기준으로 수평 8도·높이 3도의 작은 사선 각도를 추가합니다. 대각선은 현재 카메라의 화면 오른쪽으로 0.20m, 전방으로 0.12m 이동합니다. 사용자 시점의 위치는 Controller CSV 첫 sample의 HMD 위치로 고정합니다. Cube·초기 공·Baseline release 위치의 범위는 로드 시 snapshot으로 보관하고, 아래보기 각도와 FOV(기본 90도, 최대 110도)를 화면 비율에 맞춰 보정합니다. Playback에 따라 시점을 이동시키지 않습니다. HMD 기록이 없으면 Cube 주변의 임시 고정 위치를 사용합니다. 이 화면은 실제 HMD 시야의 정확한 복원이 아닌 관찰용 화면입니다.

측면·대각선은 Game의 관찰 화면 위에서 마우스 휠을 올리면 확대, 내리면 축소합니다. 기준 대비 0.3~8배 범위의 줌을 시점별로 따로 유지합니다. 측면은 직교 화면 범위를, 대각선은 같은 관찰 벡터상의 거리를 변경합니다. 사용자 시점은 휠을 무시하며 첫 HMD 위치를 고정합니다. HMD의 roll(좌우 기울기)을 제거해 카메라 오른쪽 축이 바닥과 수평이 되게 합니다. 기록된 좌우 관찰 방향은 유지하고 기존 아래보기·수직 화면 맞춤은 적용합니다. 상단 기존 버튼과 하단 시점 버튼의 배치는 유지합니다.

이번 표시/줌 변경의 Runtime 및 Editor C# 컴파일을 확인했습니다. 기존 Play Mode 검사에 줌, 사용자 시점 줌 무시, 완료 구간 필터, 마커 크기·색, 재생 공 표시 상태 검사를 추가했습니다. 추가된 Play Mode 검사의 실행과 실제 Game 화면의 휠/렌더링 확인은 별도로 필요합니다. 위의 과거 PASS 로그는 이번 변경 전체를 검증한 기록이 아닙니다.

Impact 접촉 좌표는 collision contact offset으로 바닥보다 약간 높을 수 있습니다. 반 구 표시의 중심만 복사된 Floor Plane 표면에 투영합니다. 원래 impact 좌표와 CSV 및 물리 결과는 변경하지 않습니다.

휠 입력은 Input System의 기본 정규화 범위를 그대로 사용합니다. Windows 원시 입력 범위를 사용하는 설정에서만 120으로 나눕니다. 줌 감도는 휠 한 단계당 지수 계수 0.3으로 높였습니다.
