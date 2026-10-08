using System;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

public enum EvaluationViewMode { Side, ElevatedDiagonal, ApproximateUser }

public class ThrowEvaluationManager : MonoBehaviour
{
    public CsvThrowLoader controllerLoader;
    public BallCsvLoader ballLoader;
    public ControllerReplayAdapter replayAdapter;
    public ThrowMotionHistory history;
    public MonoBehaviour proposedAlgorithm;
    public ThrowBall ball;
    public BallTelemetryRecorder ballRecorder;
    public BallTrajectoryVisualizer visualizer;
    [Header("관찰 화면")]
    public Camera evaluationCamera;
    public EvaluationViewMode viewMode = EvaluationViewMode.Side;
    [Range(60, 110)] public float userViewFieldOfView = 90;
    [Tooltip("Capture collision environment copied without changing colliders/materials/layers.")]
    public GameObject[] physicsEnvironment;
    public string controllerCsvPath = "Assets/ThrowResearch/ThrowData/Test/20261005_215221_908_trial_001_controller.csv";
    public string baselineCsvPath = "Assets/ThrowResearch/ThrowData/Test/20261005_215221_908_trial_001_ball.csv";
    public bool loadBaselineOnStart = true;
    [Tooltip("Explicit CSV time at which replay begins held. -1 requires selection. xri_select is not repaired.")]
    public double heldStartTime = -1;
    public float playbackSpeed = 1;
    public float maxFlightSeconds = 10;
    public bool showControls = true;
    public string Status { get; private set; } = "대기 중";
    public BallTrajectoryData Baseline { get; private set; }
    public BallTrajectoryData Proposed { get; private set; }
    public BallTrajectoryData Reference { get; private set; }
    public bool Running { get; private set; }
    private ThrowData controllerData;
    private IThrowAlgorithm algorithm;
    private int nextSample;
    private double cursor, releaseTime, nextPhysicsTime;
    private bool released, resultPlayback;
    private Scene simulationScene;
    private PhysicsScene physicsScene;
    private float captureStep;
    private Rigidbody[] environmentBodies;
    private Pose[] environmentPoses;
    private Bounds observationBounds;
    private Vector3 observationDirection = Vector3.back;
    private bool hasObservationBounds;
    private float lastViewAspect = -1;
    private Font koreanUiFont;
    private Pose? observerHeadPose;
    private EvaluationViewMode lastAppliedViewMode = (EvaluationViewMode)(-1);

    private void Awake()
    {
        captureStep = Time.fixedDeltaTime;
        // Isolate copied dynamic objects before the default scene can advance them.
        simulationScene = SceneManager.CreateScene("Evaluation Physics", new CreateSceneParameters(LocalPhysicsMode.Physics3D));
        SceneManager.MoveGameObjectToScene(ball.gameObject, simulationScene);
        var bodies = new System.Collections.Generic.List<Rigidbody>();
        foreach (var environment in physicsEnvironment)
        {
            SceneManager.MoveGameObjectToScene(environment, simulationScene);
            bodies.AddRange(environment.GetComponentsInChildren<Rigidbody>());
        }
        physicsScene = simulationScene.GetPhysicsScene();
        environmentBodies = bodies.ToArray();
        environmentPoses = new Pose[environmentBodies.Length];
        for (int i = 0; i < environmentBodies.Length; i++)
            environmentPoses[i] = new Pose(environmentBodies[i].position, environmentBodies[i].rotation);
        visualizer.ConfigureSimulationBall(ball);
    }

    private void Start()
    {
        captureStep = Time.fixedDeltaTime;
        if (loadBaselineOnStart) LoadBaseline();
    }

    [ContextMenu("Load Baseline")]
    public void LoadBaseline()
    {
        try
        {
            ValidateTrialPair();
            Baseline = ballLoader.Load(Path.GetFullPath(baselineCsvPath));
            visualizer.SetTrajectory("Baseline", Baseline);
            visualizer.SetVisibleTime(double.PositiveInfinity);
            Status = $"Baseline을 불러왔습니다. 놓은 이후의 구간 {Baseline.Segments.Count}개입니다. Proposed에는 시작 시간과 잡고 있는 공의 위치·회전 정보가 필요합니다.";
            RefreshObservationBounds();
            LoadObserverHeadPose();
        }
        catch (Exception e) { Fail(e); }
    }

    [ContextMenu("Run Proposed")]
    public void RunProposed()
    {
        if (Running) return;
        try
        {
            ValidateTrialPair();
            if (heldStartTime < 0) throw new InvalidOperationException("Inspector의 Held Start Time에 잡고 있는 상태로 시작할 Controller CSV 시간을 지정해 주세요.");
            if (playbackSpeed <= 0 || maxFlightSeconds <= 0) throw new InvalidOperationException("재생 속도와 최대 비행 시간은 0보다 커야 합니다.");
            if (Time.timeScale != 1 || !Mathf.Approximately(Time.fixedDeltaTime, 0.02f) || Physics.gravity != new Vector3(0, -9.81f, 0))
                throw new InvalidOperationException("Capture와 같은 물리 조건이 필요합니다: Time Scale 1, Fixed Timestep 0.02초, 중력 (0,-9.81,0).");
            controllerData = controllerLoader.LoadPath(Path.GetFullPath(controllerCsvPath));
            nextSample = controllerData.Samples.FindIndex(s => s.time >= heldStartTime);
            if (nextSample < 0 || controllerData.Samples[nextSample].time != heldStartTime)
                throw new InvalidOperationException("Held Start Time은 Controller CSV에 실제로 기록된 time 값과 정확히 일치해야 합니다.");
            // Baseline is never consulted for pose, velocity, or release decisions.
            replayAdapter.Validate(controllerData.Samples, heldStartTime);
            algorithm = proposedAlgorithm as IThrowAlgorithm ?? throw new InvalidOperationException("IThrowAlgorithm을 구현한 알고리즘 컴포넌트를 연결해 주세요.");
            string file = Path.GetFileName(controllerCsvPath);
            const string suffix = "_controller.csv";
            if (!file.EndsWith(suffix, StringComparison.Ordinal)) throw new InvalidOperationException("Controller 파일 이름은 <trial_id>_controller.csv 형식이어야 합니다.");
            string trialId = file.Substring(0, file.Length - suffix.Length);
            string output = Path.Combine(Application.persistentDataPath, "ThrowTelemetry", trialId + "_proposed_ball.csv");
            if (File.Exists(output)) throw new IOException("같은 결과 파일이 이미 있습니다. 기존 파일을 보관하거나 이동한 뒤 다시 실행해 주세요: " + output);
            if (!physicsScene.IsValid()) throw new InvalidOperationException("Evaluation의 물리 Scene을 사용할 수 없습니다.");
            for (int i = 0; i < environmentBodies.Length; i++)
            {
                environmentBodies[i].position = environmentPoses[i].position;
                environmentBodies[i].rotation = environmentPoses[i].rotation;
                environmentBodies[i].linearVelocity = Vector3.zero;
                environmentBodies[i].angularVelocity = Vector3.zero;
                environmentBodies[i].WakeUp();
            }
            ball.GrabInteractable.enabled = false;
            ball.Rigidbody.isKinematic = false;
            ball.Rigidbody.linearVelocity = Vector3.zero;
            ball.Rigidbody.angularVelocity = Vector3.zero;
            ball.Rigidbody.isKinematic = true;
            history.BeginReplay();
            algorithm.BeginThrow();
            ballRecorder.BeginReplayTrial(trialId);
            Proposed = new BallTrajectoryData(null, Array.Empty<BallTrajectorySample>());
            visualizer.SetTrajectory("Proposed", Proposed);
            cursor = heldStartTime;
            released = false;
            resultPlayback = false;
            Running = true;
            visualizer.SetSimulationVisible(true);
            Status = "Controller CSV를 시간 순서대로 입력하는 중입니다.";
            ProcessUntil(cursor);
        }
        catch (Exception e) { Fail(e); }
    }

    private void Update()
    {
        if (!Running)
        {
            if (resultPlayback && Baseline != null)
            {
                cursor += Time.unscaledDeltaTime * playbackSpeed;
                visualizer.SetVisibleTime(cursor);
            }
            return;
        }
        try
        {
            if (!Mathf.Approximately(Time.fixedDeltaTime, captureStep)) throw new InvalidOperationException("실행 중 물리 계산 주기가 변경되어 중단했습니다.");
            cursor += Time.unscaledDeltaTime * playbackSpeed;
            ProcessUntil(cursor);
            Proposed = ballRecorder.GetTrajectory();
            visualizer.SetTrajectory("Proposed", Proposed);
            visualizer.SetVisibleTime(cursor);
        }
        catch (Exception e) { Fail(e); }
    }

    private void ProcessUntil(double targetTime)
    {
        while (Running)
        {
            if (!released)
            {
                if (nextSample >= controllerData.Samples.Count)
                    throw new InvalidOperationException("알고리즘이 놓기로 결정하기 전에 Controller 기록이 끝났습니다. 결과는 저장하지 않았습니다.");
                var row = controllerData.Samples[nextSample];
                if (row.time > targetTime) return;
                nextSample++;
                replayAdapter.Feed(row, ball, history);
                ballRecorder.SetReplayClock(row.time, row.time - heldStartTime, Time.frameCount);
                ballRecorder.RecordReplayHeldSample();
                if (algorithm.TryDecide(history, out ThrowDecision decision))
                {
                    ball.ExecuteReplayThrow(decision);
                    ballRecorder.RecordReplayRelease();
                    algorithm.EndThrow();
                    history.End();
                    releaseTime = row.time;
                    nextPhysicsTime = releaseTime + captureStep;
                    released = true;
                    Status = "Proposed 공의 비행을 Unity 물리로 계산하는 중입니다.";
                }
            }
            else
            {
                if (nextPhysicsTime > targetTime) return;
                ballRecorder.SetReplayClock(nextPhysicsTime, nextPhysicsTime - heldStartTime, Time.frameCount);
                physicsScene.Simulate(captureStep);
                if (!ballRecorder.IsRecording) { Finish(); return; }
                ballRecorder.RecordReplayPhysicsSample();
                if (nextPhysicsTime - releaseTime >= maxFlightSeconds)
                {
                    ballRecorder.EndTrial();
                    Finish();
                    Status += " (최대 시간이 지나 종료했습니다. 충돌 위치는 기록되지 않았습니다.)";
                    return;
                }
                nextPhysicsTime += captureStep;
            }
        }
    }

    private void Finish()
    {
        Running = false;
        visualizer.SetSimulationVisible(false);
        Proposed = ballRecorder.GetTrajectory();
        visualizer.SetTrajectory("Proposed", Proposed);
        Status = "Proposed 결과를 저장했습니다: " + ballRecorder.LastSavedPath;
        RefreshObservationBounds();
        Debug.Log("[Evaluation] " + Status);
    }

    private void ValidateTrialPair()
    {
        string controllerFile = Path.GetFileName(controllerCsvPath);
        const string suffix = "_controller.csv";
        if (!controllerFile.EndsWith(suffix, StringComparison.Ordinal))
            throw new InvalidOperationException("Controller 파일 이름은 <trial_id>_controller.csv 형식이어야 합니다.");
        string expectedBall = controllerFile.Substring(0, controllerFile.Length - suffix.Length) + "_ball.csv";
        if (Path.GetFileName(baselineCsvPath) != expectedBall)
            throw new InvalidOperationException("Baseline과 Controller 파일은 같은 trial ID를 사용해야 합니다.");
    }

    public void SetReference(BallTrajectoryData reference)
    {
        Reference = reference;
        visualizer.SetTrajectory("Reference", reference);
        RefreshObservationBounds();
    }

    [ContextMenu("Playback Results")]
    public void PlaybackResults()
    {
        if (Running || Baseline == null) return;
        cursor = Baseline.Samples[0].time;
        resultPlayback = true;
        visualizer.SetVisibleTime(cursor);
    }

    private void Fail(Exception error)
    {
        Running = resultPlayback = false;
        if (visualizer != null) visualizer.SetSimulationVisible(false);
        algorithm?.EndThrow();
        if (history != null) history.End();
        if (ballRecorder != null) ballRecorder.CancelReplayTrial();
        Status = error.Message;
        Debug.LogError("[Evaluation] " + error);
    }

    private void OnDisable()
    {
        Running = resultPlayback = false;
        algorithm?.EndThrow();
        if (history != null) history.End();
        if (ballRecorder != null) ballRecorder.CancelReplayTrial();
        if (simulationScene.IsValid() && simulationScene.isLoaded) SceneManager.UnloadSceneAsync(simulationScene);
    }

    private void LateUpdate()
    {
        UpdateObservationCamera();
    }

    private bool ResolveEvaluationCamera()
    {
        if (evaluationCamera != null) return true;
        // Older saved scenes may lack the serialized reference. Never select an XR camera.
        foreach (var candidate in FindObjectsByType<Camera>(FindObjectsSortMode.None))
        {
            if (candidate.gameObject.scene == gameObject.scene && candidate.name == "Evaluation Camera")
            {
                evaluationCamera = candidate;
                lastViewAspect = -1;
                return true;
            }
        }
        return false;
    }

    private void UpdateObservationCamera()
    {
        if (!ResolveEvaluationCamera()) return;
        if (!hasObservationBounds) RefreshObservationBounds();
        evaluationCamera.rect = showControls ? ObservationViewportRect(Screen.width, Screen.height) : new Rect(0, 0, 1, 1);
        float aspect = Screen.width / Mathf.Max(1f, Screen.height * evaluationCamera.rect.height);
        if (!Mathf.Approximately(lastViewAspect, aspect) || lastAppliedViewMode != viewMode)
        {
            ApplyObservationView(aspect);
            lastViewAspect = aspect;
            lastAppliedViewMode = viewMode;
        }
    }

    public void SetViewMode(EvaluationViewMode mode)
    {
        viewMode = mode;
        lastViewAspect = -1;
        if (!ResolveEvaluationCamera())
        {
            Debug.LogError("[Evaluation] 시점을 변경할 카메라가 없습니다. Inspector의 Evaluation Camera를 연결하거나 같은 Scene에 Evaluation Camera를 배치해 주세요.");
            return;
        }
        // Apply immediately, including clicks made after a script reload in Play Mode.
        UpdateObservationCamera();
    }

    private void LoadObserverHeadPose()
    {
        observerHeadPose = null;
        // Camera-only snapshot. Never passed to the throw algorithm or its history.
        try
        {
            var preview = controllerLoader.LoadPath(Path.GetFullPath(controllerCsvPath));
            double time = Baseline.Segments.Count > 0 ? Baseline.Segments[Baseline.Segments.Count - 1].Release.time : preview.Samples[0].time;
            ThrowSample sample = preview.Samples[0];
            foreach (var row in preview.Samples)
            {
                if (row.time > time) break;
                sample = row;
            }
            float norm = sample.headWorldRotation.x * sample.headWorldRotation.x + sample.headWorldRotation.y * sample.headWorldRotation.y + sample.headWorldRotation.z * sample.headWorldRotation.z + sample.headWorldRotation.w * sample.headWorldRotation.w;
            if (sample.headWorldPosition.sqrMagnitude > 0.0001f && Mathf.Abs(norm - 1) < 0.01f)
                observerHeadPose = new Pose(sample.headWorldPosition, sample.headWorldRotation);
        }
        catch (Exception e)
        {
            Debug.LogWarning("[Evaluation] 사용자 시점의 HMD 기록을 읽지 못해 대략적인 관찰 위치를 사용합니다: " + e.Message);
        }
        lastViewAspect = -1;
    }

    private void ApplyObservationView(float aspect)
    {
        if (viewMode == EvaluationViewMode.Side)
            FrameSideCamera(evaluationCamera, observationBounds, observationDirection, aspect);
        else if (viewMode == EvaluationViewMode.ElevatedDiagonal)
        {
            // Preserve the original Evaluation Camera viewing direction (2, 3, -7 preset).
            Quaternion rotation = new Quaternion(0.15494533f, -0.31551343f, 0.05230139f, 0.93472344f).normalized;
            FramePerspectiveCamera(evaluationCamera, observationBounds, rotation, aspect);
        }
        else
        {
            Pose pose;
            if (observerHeadPose.HasValue) pose = observerHeadPose.Value;
            else
            {
                Vector3 release = Baseline != null && Baseline.Segments.Count > 0
                    ? Baseline.Segments[Baseline.Segments.Count - 1].Release.position
                    : observationBounds.center;
                pose = new Pose(release - observationDirection * 0.65f + Vector3.up * 0.35f,
                    Quaternion.LookRotation(observationDirection + Vector3.down * 0.15f, Vector3.up));
            }
            evaluationCamera.transform.SetPositionAndRotation(pose.position, pose.rotation);
            evaluationCamera.transform.localScale = Vector3.one;
            evaluationCamera.orthographic = false;
            evaluationCamera.fieldOfView = userViewFieldOfView;
            evaluationCamera.nearClipPlane = 0.03f;
            evaluationCamera.farClipPlane = 100;
        }
    }

    private void RefreshObservationBounds()
    {
        observationBounds = new Bounds(ball.transform.position, Vector3.one * 0.15f);
        foreach (var environment in physicsEnvironment)
        {
            // A large floor must not force the observation camera to zoom out.
            if (environment.GetComponent<MeshCollider>() != null) continue;
            foreach (var renderer in environment.GetComponentsInChildren<Renderer>()) observationBounds.Encapsulate(renderer.bounds);
        }
        foreach (var trajectory in new[] { Baseline, Proposed, Reference })
        {
            if (trajectory == null) continue;
            // Held motion is now displayed too; keep it inside the observation frame.
            foreach (var sample in trajectory.Samples)
                if (sample.isHeld) observationBounds.Encapsulate(sample.position);
            foreach (var segment in trajectory.Segments)
            {
                foreach (var sample in segment.Samples) observationBounds.Encapsulate(sample.position);
                if (segment.Impact.HasValue) observationBounds.Encapsulate(segment.Impact.Value.impactPosition);
            }
        }
        if (Baseline != null && Baseline.Segments.Count > 0)
        {
            var segment = Baseline.Segments[Baseline.Segments.Count - 1];
            Vector3 end = segment.Impact.HasValue ? segment.Impact.Value.impactPosition : segment.Samples[segment.Samples.Count - 1].position;
            Vector3 direction = Vector3.ProjectOnPlane(end - segment.Release.position, Vector3.up);
            if (direction.sqrMagnitude > 0.0001f) observationDirection = direction.normalized;
        }
        hasObservationBounds = true;
        lastViewAspect = -1;
    }

    // Presentation only: no Transform/Collider/Rigidbody in the environment is changed.
    public static void FrameSideCamera(Camera camera, Bounds bounds, Vector3 travelDirection, float aspect)
    {
        Vector3 direction = Vector3.ProjectOnPlane(travelDirection, Vector3.up);
        if (direction.sqrMagnitude < 0.0001f) direction = Vector3.back;
        Vector3 side = Vector3.Cross(Vector3.up, direction.normalized);
        FrameOrthographicCamera(camera, bounds, side, aspect);
    }

    private static void FrameOrthographicCamera(Camera camera, Bounds bounds, Vector3 cameraOffset, float aspect)
    {
        camera.transform.SetPositionAndRotation(bounds.center + cameraOffset.normalized * 10f, Quaternion.LookRotation(-cameraOffset.normalized, Vector3.up));
        camera.transform.localScale = Vector3.one;
        camera.orthographic = true;
        camera.nearClipPlane = 0.1f;
        camera.farClipPlane = 100f;
        float halfWidth = 0, halfHeight = 0;
        for (int x = -1; x <= 1; x += 2)
        for (int y = -1; y <= 1; y += 2)
        for (int z = -1; z <= 1; z += 2)
        {
            Vector3 offset = Vector3.Scale(bounds.extents, new Vector3(x, y, z));
            halfWidth = Mathf.Max(halfWidth, Mathf.Abs(Vector3.Dot(offset, camera.transform.right)));
            halfHeight = Mathf.Max(halfHeight, Mathf.Abs(Vector3.Dot(offset, camera.transform.up)));
        }
        camera.orthographicSize = Mathf.Max(0.6f, halfHeight, halfWidth / Mathf.Max(0.1f, aspect)) * 1.18f + 0.1f;
    }

    private static void FramePerspectiveCamera(Camera camera, Bounds bounds, Quaternion rotation, float aspect)
    {
        camera.orthographic = false;
        camera.fieldOfView = 60;
        camera.nearClipPlane = 0.1f;
        camera.farClipPlane = 100;
        float tanVertical = Mathf.Tan(camera.fieldOfView * Mathf.Deg2Rad * 0.5f);
        float distance = 1;
        for (int x = -1; x <= 1; x += 2)
        for (int y = -1; y <= 1; y += 2)
        for (int z = -1; z <= 1; z += 2)
        {
            Vector3 local = Quaternion.Inverse(rotation) * Vector3.Scale(bounds.extents, new Vector3(x, y, z));
            distance = Mathf.Max(distance, Mathf.Abs(local.y) / tanVertical - local.z,
                Mathf.Abs(local.x) / (tanVertical * Mathf.Max(0.1f, aspect)) - local.z);
        }
        camera.transform.SetPositionAndRotation(bounds.center - rotation * Vector3.forward * (distance * 1.18f + 0.2f), rotation);
        camera.transform.localScale = Vector3.one;
    }

    public static float PresentationScale(float width, float height) => Mathf.Clamp(Mathf.Min(width / 1280f, height / 720f), 0.8f, 1.3f);

    public static Rect ControlPanelRect(float width, float height)
    {
        float scale = PresentationScale(width, height);
        float margin = 12 * scale;
        float panelHeight = (width < 640 ? 288 : 208) * scale;
        return new Rect(margin, margin, Mathf.Max(1, width - 2 * margin), panelHeight);
    }

    public static Rect CameraPanelRect(float width, float height)
    {
        float scale = PresentationScale(width, height);
        float margin = 12 * scale;
        float panelHeight = 40 * scale;
        return new Rect(margin, Mathf.Max(margin, height - margin - panelHeight), Mathf.Max(1, width - 2 * margin), panelHeight);
    }

    public static Rect ObservationViewportRect(float width, float height)
    {
        Rect top = ControlPanelRect(width, height);
        Rect bottom = CameraPanelRect(width, height);
        float screenHeight = Mathf.Max(1, height);
        float lower = Mathf.Clamp01((height - bottom.y + top.x) / screenHeight);
        float upper = Mathf.Clamp01(1 - (top.yMax + top.x) / screenHeight);
        return new Rect(0, lower, 1, Mathf.Max(0.01f, upper - lower));
    }

    public static Rect[] ControlButtonRects(float width, float height)
    {
        float scale = PresentationScale(width, height);
        Rect panel = ControlPanelRect(width, height);
        int columns = width < 640 ? 2 : 4;
        float padding = 12 * scale, gap = 8 * scale;
        float buttonWidth = (panel.width - 2 * padding - (columns - 1) * gap) / columns;
        var result = new Rect[4];
        for (int i = 0; i < 4; i++)
            result[i] = new Rect(panel.x + padding + (i % columns) * (buttonWidth + gap), panel.y + (width < 640 ? 144 : 112) * scale + (i / columns) * 40 * scale, buttonWidth, 34 * scale);
        return result;
    }

    public static Rect[] CameraButtonRects(float width, float height)
    {
        float scale = PresentationScale(width, height);
        Rect panel = CameraPanelRect(width, height);
        float padding = 6 * scale, gap = 8 * scale;
        float buttonWidth = (panel.width - 2 * padding - 2 * gap) / 3;
        var result = new Rect[3];
        for (int i = 0; i < 3; i++)
            result[i] = new Rect(panel.x + padding + i * (buttonWidth + gap), panel.y + 6 * scale, buttonWidth, 28 * scale);
        return result;
    }

    private void OnGUI()
    {
        if (!showControls) return;
        if (koreanUiFont == null) koreanUiFont = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "Apple SD Gothic Neo", "Noto Sans CJK KR" }, 18);
        float scale = PresentationScale(Screen.width, Screen.height);
        Rect panel = ControlPanelRect(Screen.width, Screen.height);
        float padding = 12 * scale;
        float width = panel.width - 2 * padding;
        var label = new GUIStyle(GUI.skin.label) { font = koreanUiFont, fontSize = Mathf.RoundToInt(14 * scale), wordWrap = true };
        var title = new GUIStyle(label) { fontSize = Mathf.RoundToInt(19 * scale), fontStyle = FontStyle.Bold };
        var button = new GUIStyle(GUI.skin.button) { font = koreanUiFont, fontSize = Mathf.RoundToInt(15 * scale) };
        GUI.Box(panel, GUIContent.none);
        string viewName = viewMode == EvaluationViewMode.Side ? "측면" : viewMode == EvaluationViewMode.ElevatedDiagonal ? "대각선 위" : "사용자 시점 (임시 고정)";
        GUI.Label(new Rect(panel.x + padding, panel.y + 8 * scale, width, 28 * scale), "투척 결과 비교 · " + viewName, title);
        bool compact = Screen.width < 640;
        GUI.Label(new Rect(panel.x + padding, panel.y + 38 * scale, width, (compact ? 40 : 28) * scale), "Baseline: 청록색 · Proposed: 주황색  |  구: 놓은 위치 · 작은 큐브: 충돌 위치", label);
        string status = resultPlayback && Baseline != null
            ? $"공과 궤적을 재생 중입니다. 녹화 시작부터 {Math.Max(0, cursor - Baseline.Samples[0].time):F1}초 경과했습니다. 잡기 전 공은 숨기고, 잡힌 상태와 비행은 Ball CSV를 따라 표시합니다."
            : Status;
        GUI.Label(new Rect(panel.x + padding, panel.y + (compact ? 80 : 68) * scale, width, (compact ? 60 : 42) * scale), status, label);
        Rect[] buttons = ControlButtonRects(Screen.width, Screen.height);
        GUI.enabled = !Running;
        if (GUI.Button(buttons[0], new GUIContent("Load Baseline", "Load Baseline: Capture에서 기록한 Ball CSV를 불러와 전체 경로를 표시합니다."), button)) LoadBaseline();
        if (GUI.Button(buttons[1], new GUIContent("Run Proposed", "Run Proposed: Controller 기록을 기존 알고리즘에 입력해 새 투척을 계산하고 CSV로 저장합니다."), button)) RunProposed();
        if (GUI.Button(buttons[2], new GUIContent("Playback Results", "Playback Results: Ball CSV의 공 위치·회전과 비행 궤적을 시간 순서대로 재생합니다. 새 투척을 계산하지 않습니다."), button)) PlaybackResults();
        if (GUI.Button(buttons[3], new GUIContent("Show All", "Show All: 재생 시간에 관계없이 기록된 전체 경로와 위치 표시를 보여 줍니다."), button)) { resultPlayback = false; visualizer.SetVisibleTime(double.PositiveInfinity); }
        GUI.enabled = true;
        GUI.Box(CameraPanelRect(Screen.width, Screen.height), GUIContent.none);
        Rect[] cameraButtons = CameraButtonRects(Screen.width, Screen.height);
        string[] cameraNames = { "측면", "대각선 위", "사용자 시점 (임시)" };
        string[] cameraHints = { "측면: 공의 높이 변화와 비행 거리를 옆에서 관찰합니다.", "대각선 위: 궤적과 받침대·바닥의 공간 관계를 위쪽 사선에서 관찰합니다.",
            observerHeadPose.HasValue ? "사용자 시점: CSV의 마지막 놓기 직전 HMD 위치·방향을 참고한 고정 화면입니다. 머리 움직임을 재생하지 않습니다." : "사용자 시점: 놓은 위치 뒤쪽의 대략적인 고정 화면입니다. 실제 사용자 pose를 복원한 결과가 아닙니다." };
        Color originalButtonColor = GUI.backgroundColor;
        for (int i = 0; i < cameraButtons.Length; i++)
        {
            GUI.backgroundColor = (int)viewMode == i ? new Color(0.35f, 0.8f, 1f) : originalButtonColor;
            if (GUI.Button(cameraButtons[i], new GUIContent(cameraNames[i], cameraHints[i]), button)) SetViewMode((EvaluationViewMode)i);
        }
        GUI.backgroundColor = originalButtonColor;
        float noteY = buttons[3].yMax + 10 * scale;
        string note = Reference == null
            ? "Reference는 아직 연결되지 않았습니다. RMSE·충돌 오차·반복 정밀도의 계산 기능은 앞으로 추가할 예정입니다."
            : "Reference 경로를 표시합니다. RMSE·충돌 오차·반복 정밀도의 계산 기능은 앞으로 추가할 예정입니다.";
        GUI.Label(new Rect(panel.x + padding, noteY, width, 42 * scale), string.IsNullOrEmpty(GUI.tooltip) ? note : GUI.tooltip, label);
    }

    private void OnDestroy()
    {
        if (koreanUiFont != null) Destroy(koreanUiFont);
    }
}
