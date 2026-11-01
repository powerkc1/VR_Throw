using System;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.InputSystem;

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
    [Tooltip("관찰용 사용자 시점을 기록된 방향 또는 임시 방향보다 아래로 기울입니다. 실제 HMD 방향 복원이 아닙니다.")]
    [Range(0, 30)] public float userViewLookDownDegrees = 12;
    [Tooltip("Capture collision environment copied without changing colliders/materials/layers.")]
    public GameObject[] physicsEnvironment;
    [Header("CSV 입력")]
    [Tooltip("비워 두면 기존 CSV 두 경로를 사용합니다. 입력하면 Attempt 폴더에서 CSV 두 개와 metadata를 검증합니다. 상대 경로는 persistentDataPath/ThrowTelemetry 기준입니다.")]
    public string attemptFolderPath = "";
    public string controllerCsvPath = "Assets/ThrowResearch/ThrowData/Test/20261005_215221_908_trial_001_controller.csv";
    public string baselineCsvPath = "Assets/ThrowResearch/ThrowData/Test/20261005_215221_908_trial_001_ball.csv";
    public bool loadBaselineOnStart = true;
    [Tooltip("Explicit CSV time at which replay begins held. -1 requires selection. xri_select is not repaired.")]
    public double heldStartTime = -1;
    public float playbackSpeed = 1;
    public float maxFlightSeconds = 10;
    public bool showControls = true;
    [Tooltip("표시 범위만 변경합니다. 켜면 impact 없는 Proposed의 바닥 아래 기록까지 카메라 범위에 포함합니다. 물리 및 CSV는 변경하지 않습니다.")]
    public bool frameIncompleteTrajectory;
    public event Action<string, EvaluationNoticeKind> Notice;
    public EvaluationGameView GameView { get; private set; }
    public EvaluationFreeCamera FreeCamera { get; private set; }
    public EvaluationAttemptGroup AttemptGroup { get; private set; }
    public TrajectoryEvaluationResult Evaluation { get; private set; } = TrajectoryEvaluation.Evaluate(null, null, null, false);
    private void RefreshEvaluation()
    {
        if (AttemptGroup != null && AttemptGroup.ShowingAll) { SetGroupEvaluation(); return; }
        Evaluation = TrajectoryEvaluation.Evaluate(Reference, Baseline, Proposed, ReferenceMatchesAttempt == true);
    }
    internal void SetGroupEvaluation()
    {
        Evaluation = TrajectoryEvaluation.EvaluateGroup(AttemptGroup.Attempts,Reference,ReferenceSha256);
    }
    internal void ReportGroupNotice(string text, EvaluationNoticeKind kind=EvaluationNoticeKind.Information) => Notify(text,kind);
    internal void StopRecordedPlayback() => ShowAllCore(false);
    internal void RefreshGroupObservation() => RefreshObservationBounds();
    internal void SetGroupOutputDirectory(string directory) => groupOutputDirectory=directory;
    internal void ResetGroupInput()
    {
        groupOutputDirectory=null;
        ResetLoadedInputs();
        visualizer.ClearGroupTrajectories();
    }

    public bool ReferenceVisible { get; private set; }
    public string LoadedReferencePath { get; private set; }
    public string ReferenceSha256 { get; private set; }
    public bool? ReferenceMatchesAttempt { get; private set; }
    public string ReferenceStatus { get; private set; } = "Reference 미연결";
    public bool ReferenceReady => Reference != null && ReferenceMatchesAttempt != false;
    public string Status { get; private set; } = "대기 중";
    public BallTrajectoryData Baseline { get; private set; }
    public BallTrajectoryData Proposed { get; private set; }
    public BallTrajectoryData Reference { get; private set; }
    private BallTrajectoryData CompleteProposedOutcome(BallTrajectoryData data)
    {
        var floors=physicsEnvironment.SelectMany(e=>e.GetComponentsInChildren<MeshCollider>())
            .Where(f=>f.gameObject.layer==LayerMask.NameToLayer("Floor") && f.enabled && !f.isTrigger).ToArray();
        // An ambiguous environment has no automatic fallback.
        return floors.Length==1 ? EvaluationFloorImpact.Complete(data,ball.GetComponentInChildren<SphereCollider>(),
            ball.transform,floors[0]) : data;
    }
    public bool Running { get; private set; }
    public EvaluationAttemptInput LoadedAttempt { get; private set; }
    public string LoadedControllerPath { get; private set; }
    public string LoadedBallPath { get; private set; }
    public ReplayInputReport ReplayInputReport { get; private set; }
    public ProposedReplayResult ProposedRun { get; private set; }
    // Test harness override is intentionally not serialized or shown in the Inspector.
    private string replayOutputDirectoryOverride;
    private string groupOutputDirectory;
    public string ProposedOutputDirectory => string.IsNullOrEmpty(replayOutputDirectoryOverride)
        ? groupOutputDirectory ?? Path.Combine(Application.persistentDataPath, "ProposedTelemetry") : replayOutputDirectoryOverride;
    private bool attemptAlgorithmRun;
    private double runStartTime;
    private int replayInputIndex;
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
    private Pose? observerHeadPose;
    private Vector3 initialBallObservationPosition;
    private Bounds userObservationBounds;
    private bool hasUserObservationBounds;
    private EvaluationViewMode lastAppliedViewMode = (EvaluationViewMode)(-1);
    private float sideZoom = 1, diagonalZoom = 1;
    private bool lastFrameIncompleteTrajectory;

    private void Awake()
    {
        initialBallObservationPosition = ball.transform.position;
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
        foreach (var environment in physicsEnvironment)
            if (environment.GetComponent<MeshCollider>() != null && environment.layer == LayerMask.NameToLayer("Floor"))
                visualizer.ConfigureImpactFloor(environment.transform);
        AttemptGroup = GetComponent<EvaluationAttemptGroup>() ?? gameObject.AddComponent<EvaluationAttemptGroup>();
        AttemptGroup.Initialize(this);
        GameView = GetComponent<EvaluationGameView>() ?? gameObject.AddComponent<EvaluationGameView>();
        GameView.Initialize(this);
        if (ResolveEvaluationCamera())
        {
            FreeCamera = evaluationCamera.GetComponent<EvaluationFreeCamera>() ?? evaluationCamera.gameObject.AddComponent<EvaluationFreeCamera>();
            FreeCamera.Initialize(GameView);
            viewMode = EvaluationViewMode.ElevatedDiagonal;
        }
    }

    private void Start()
    {
        captureStep = Time.fixedDeltaTime;
        if (loadBaselineOnStart) LoadBaseline();
    }

    private void Notify(string message, EvaluationNoticeKind kind = EvaluationNoticeKind.Information) => Notice?.Invoke(message, kind);

    // Game View's one-button workflow. Existing ContextMenu APIs remain available for diagnostics.
    public void LoadAttemptAndPrepare(string folderPath)
    {
        if (Running) return;
        string folder = (folderPath ?? "").Trim().Trim('"');
        if (string.IsNullOrWhiteSpace(folder))
        {
            ResetLoadedInputs();
            Notify("Attempt 폴더 경로를 입력해 주세요.", EvaluationNoticeKind.Error);
            return;
        }
        attemptFolderPath = folder;
        LoadBaseline();
        if (Baseline == null || LoadedAttempt == null) return;
        string existing = Path.Combine(ProposedOutputDirectory, LoadedAttempt.TrialId + "_proposed_ball.csv");
        if (File.Exists(existing)) LoadProposedResult();
        else StartProposed(false);
    }

    [ContextMenu("Load Baseline")]
    public void LoadBaseline()
    {
        if (Running) return;
        ResetLoadedInputs();
        try
        {
            if (!string.IsNullOrWhiteSpace(attemptFolderPath))
            {
                LoadedAttempt = ballLoader.ResolveAttempt(attemptFolderPath);
                LoadedControllerPath = LoadedAttempt.ControllerPath;
                LoadedBallPath = LoadedAttempt.BallPath;
                controllerData = controllerLoader.LoadPath(LoadedControllerPath);
            }
            else
            {
                ValidateTrialPair();
                LoadedControllerPath = Path.GetFullPath(controllerCsvPath);
                LoadedBallPath = Path.GetFullPath(baselineCsvPath);
            }
            Baseline = ballLoader.Load(LoadedBallPath);
            if (LoadedAttempt != null)
            {
                bool impact = false;
                foreach (var sample in Baseline.Samples) impact |= sample.impactEvent;
                if ((LoadedAttempt.Metadata.outcome == "impact") != impact)
                    throw new InvalidDataException("metadata.outcome과 Ball CSV의 impact 기록이 일치하지 않습니다.");
                ReplayInputReport = replayAdapter.ValidateRecordedHeldInputs(controllerData.Samples, Baseline, history);
            }
            resultPlayback = false;
            visualizer.SetPlaybackEnabled(false);
            visualizer.SetTrajectory("Baseline", Baseline);
            visualizer.SetVisibleTime(double.PositiveInfinity);
            Notify("CSV 불러오기 완료.", EvaluationNoticeKind.Success);
            int completed = 0;
            foreach (var segment in Baseline.Segments) if (BallTrajectoryVisualizer.IsVisibleFlight(segment)) completed++;
            Status = $"Baseline을 불러왔습니다. Release→impact 구간 {completed}개를 표시합니다. Proposed에는 시작 시간과 잡고 있는 공의 위치·회전 정보가 필요합니다.";
            if (LoadedAttempt != null)
            {
                Status = $"Attempt {LoadedAttempt.Metadata.attempt:D3}: Held 공급 {ReplayInputReport.appliedHeld}행, 대응 불가 {ReplayInputReport.UnavailableSamples}행. "
                    + "Algorithm C 미실행. 상세 제한은 Console에서 확인해 주세요.";
                Debug.Log("[Evaluation Input] " + LoadedAttempt.FolderPath + "\n" + ReplayInputReport.Summary
                    + "\n첫 제한: " + (ReplayInputReport.firstIssue ?? "없음"));
                if (ReplayInputReport.UnavailableSamples > 0)
                {
                    Debug.LogWarning("[Evaluation Input] 정확한 전체 입력 복원이 아닙니다. " + ReplayInputReport.Summary);
                    Notify("일부 입력 대응 불가.", EvaluationNoticeKind.Warning);
                }
            }
            RefreshObservationBounds();
            LoadObserverHeadPose();
            ValidateReferenceAssociation();
        }
        catch (Exception e) { ResetLoadedInputs(); Fail(e); }
    }

    private void ResetLoadedInputs()
    {
        resultPlayback = false;
        if (history != null) replayAdapter.ResetRecordedHeldReplay(history);
        Baseline = Proposed = null;
        RefreshEvaluation();
        ReferenceMatchesAttempt = null;
        if (Reference != null) ReferenceStatus = "Reference 대응 미확인";
        LoadedAttempt = null;
        LoadedControllerPath = LoadedBallPath = null;
        controllerData = null;
        ReplayInputReport = null;
        ProposedRun = null;
        replayAdapter.EndAlgorithmReplay();
        replayInputIndex = 0;
        observerHeadPose = null;
        hasUserObservationBounds = hasObservationBounds = false;
        lastViewAspect = -1;
        visualizer.ClearTrajectories();
        if (Reference != null) visualizer.SetTrajectory("Reference", ReferenceVisible ? Reference : EmptyTrajectory());
    }

    [ContextMenu("Run Proposed")]
    public void RunProposed() => StartProposed(true);

    private void StartProposed(bool reloadInputs)
    {
        if (Running) return;
        try
        {
            // ContextMenu runs reload independently; the Game View workflow has just
            // validated these same inputs and can proceed without a duplicate load.
            if (reloadInputs) LoadBaseline();
            if (Baseline == null)
            {
                ProposedRun = new ProposedReplayResult { outcome = ProposedReplayOutcome.InputUnavailable, reason = Status };
                return;
            }
            attemptAlgorithmRun = LoadedAttempt != null;
            ProposedRun = new ProposedReplayResult { outcome = ProposedReplayOutcome.Running };
            if (!float.IsFinite(playbackSpeed) || !float.IsFinite(maxFlightSeconds) || playbackSpeed <= 0 || maxFlightSeconds <= 0)
                throw new InvalidOperationException("재생 속도와 최대 비행 시간은 유한한 양수여야 합니다.");
            if (Time.timeScale != 1 || !Mathf.Approximately(Time.fixedDeltaTime, 0.02f) || Physics.gravity != new Vector3(0, -9.81f, 0))
                throw new InvalidOperationException("Capture와 같은 물리 조건이 필요합니다: Time Scale 1, Fixed Timestep 0.02초, 중력 (0,-9.81,0).");
            algorithm = proposedAlgorithm as IThrowAlgorithm ?? throw new InvalidOperationException("IThrowAlgorithm을 구현한 알고리즘 컴포넌트를 연결해 주세요.");
            var cAlgorithm = algorithm as ProposedCThrowAlgorithm;
            if (cAlgorithm != null && cAlgorithm.PostReleaseFrames != 0)
                throw new InvalidOperationException("현재 Evaluation replay는 Algorithm C의 Post Release Frames=0만 지원합니다. Live의 기본값 3은 변경하지 않습니다.");
            controllerData = controllerData ?? controllerLoader.LoadPath(LoadedControllerPath);
            if (attemptAlgorithmRun)
            {
                nextSample = 0;
                runStartTime = controllerData.Samples[0].time;
            }
            else
            {
                if (heldStartTime < 0) throw new InvalidDataException("개별 CSV 모드의 Held Start Time을 지정해 주세요. Attempt 모드에서는 자동으로 시작합니다.");
                nextSample = controllerData.Samples.FindIndex(s => s.time >= heldStartTime);
                if (nextSample < 0 || controllerData.Samples[nextSample].time != heldStartTime)
                    throw new InvalidDataException("Held Start Time은 Controller CSV에 기록된 time과 일치해야 합니다.");
                replayAdapter.Validate(controllerData.Samples, heldStartTime);
                runStartTime = heldStartTime;
            }
            string file = Path.GetFileName(LoadedControllerPath);
            const string suffix = "_controller.csv";
            if (!file.EndsWith(suffix, StringComparison.Ordinal)) throw new InvalidOperationException("Controller 파일 이름은 <trial_id>_controller.csv 형식이어야 합니다.");
            string trialId = file.Substring(0, file.Length - suffix.Length);
            ProposedRun.trialId = trialId;
            ProposedRun.replayStartTime = runStartTime;
            string output = Path.Combine(ProposedOutputDirectory, trialId + "_proposed_ball.csv");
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
            float required = (algorithm as IThrowHistoryRequirement)?.RequiredHistorySeconds ?? 0;
            ProposedRun.requiredHistorySeconds = required;
            if (attemptAlgorithmRun) replayAdapter.BeginAlgorithmReplay(Baseline, history, required);
            else { history.BeginReplay(); history.EnsureMinimumHistorySeconds(required); }
            algorithm.BeginThrow();
            ballRecorder.BeginReplayTrial(trialId, ProposedOutputDirectory);
            Proposed = new BallTrajectoryData(null, Array.Empty<BallTrajectorySample>());
            visualizer.SetTrajectory("Proposed", Proposed);
            cursor = runStartTime;
            released = false;
            resultPlayback = false;
            Running = true;
            visualizer.SetPlaybackEnabled(false);
            visualizer.SetSimulationVisible(false);
            Status = "Controller CSV를 시간 순서대로 입력하는 중입니다.";
            Notify("Replay 계산 중.");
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
                try
                {
                    if (!float.IsFinite(playbackSpeed) || playbackSpeed <= 0)
                        throw new InvalidOperationException("재생 속도는 유한한 양수여야 합니다.");
                    AdvanceResultPlayback(cursor + Time.unscaledDeltaTime * playbackSpeed);
                }
                catch (Exception e) { Fail(e); }
            }
            return;
        }
        try
        {
            if (!float.IsFinite(playbackSpeed) || playbackSpeed <= 0)
                throw new InvalidOperationException("재생 속도는 유한한 양수여야 합니다.");
            if (!Mathf.Approximately(Time.fixedDeltaTime, captureStep)) throw new InvalidOperationException("실행 중 물리 계산 주기가 변경되어 중단했습니다.");
            cursor += Time.unscaledDeltaTime * playbackSpeed;
            ProcessUntil(cursor);
            if (Running || ProposedRun?.outcome == ProposedReplayOutcome.Success)
            {
                Proposed = ballRecorder.GetTrajectory();
                visualizer.SetTrajectory("Proposed", Proposed);
                visualizer.SetVisibleTime(cursor);
            }
        }
        catch (Exception e) { Fail(e); }
    }

    private void AdvanceResultPlayback(double targetTime)
    {
        double end = Baseline.Samples[Baseline.Samples.Count - 1].time;
        if (Proposed != null && Proposed.Samples.Count > 0) end = Math.Max(end, Proposed.Samples[Proposed.Samples.Count - 1].time);
        cursor = Math.Min(targetTime, end);
        AdvanceRecordedInputs(cursor);
        visualizer.SetVisibleTime(cursor);
        if (cursor >= end)
        {
            ShowAllCore(false);
            Notify("재생 완료.");
        }
    }

    private void ProcessUntil(double targetTime)
    {
        while (Running)
        {
            if (!released)
            {
                if (nextSample >= controllerData.Samples.Count)
                    throw new InvalidDataException("알고리즘이 놓기로 결정하기 전에 Controller 기록이 끝났습니다. 결과는 저장하지 않았습니다.");
                var row = controllerData.Samples[nextSample];
                if (row.time > targetTime) return;
                nextSample++;
                var c = algorithm as ProposedCThrowAlgorithm;
                bool threshold = c != null && row.grip <= c.GripReleaseThreshold && row.trigger <= c.TriggerReleaseThreshold;
                if (threshold && ProposedRun.thresholdTime < 0)
                {
                    ProposedRun.thresholdTime = row.time;
                    ProposedRun.thresholdXriSelect = row.xriSelect;
                }
                if (attemptAlgorithmRun)
                {
                    if (!replayAdapter.FeedAlgorithmReplay(row, ball, history, ProposedRun)) continue;
                }
                else replayAdapter.Feed(row, ball, history);
                if (threshold && row.time == ProposedRun.thresholdTime) ProposedRun.thresholdRowDelivered = true;
                ballRecorder.SetReplayClock(row.time, row.time - runStartTime, Time.frameCount);
                ballRecorder.RecordReplayHeldSample();
                if (algorithm.TryDecide(history, out ThrowDecision decision))
                {
                    ProposedRun.decisionTime = row.time;
                    if (decision.executionType == ThrowExecutionType.Cancel)
                    {
                        StopProposed(ProposedReplayOutcome.Cancelled, c?.LastFailureReason ?? "알고리즘이 투척을 취소했습니다.");
                        return;
                    }
                    ProposedRun.launchState = decision.state;
                    ball.ExecuteReplayThrow(decision);
                    ballRecorder.RecordReplayRelease();
                    algorithm.EndThrow();
                    history.End();
                    replayAdapter.EndAlgorithmReplay();
                    releaseTime = row.time;
                    nextPhysicsTime = releaseTime + captureStep;
                    released = true;
                    Status = "Proposed 공의 비행을 Unity 물리로 계산하는 중입니다.";
                    Notify("비행 계산 중.");
                }
            }
            else
            {
                if (nextPhysicsTime > targetTime) return;
                ballRecorder.SetReplayClock(nextPhysicsTime, nextPhysicsTime - runStartTime, Time.frameCount);
                physicsScene.Simulate(captureStep);
                if (!ballRecorder.IsRecording) { Finish(); return; }
                ballRecorder.RecordReplayPhysicsSample();
                if (nextPhysicsTime - releaseTime >= maxFlightSeconds)
                {
                    ballRecorder.EndTrial();
                    Finish();
                    if (Proposed.EstimatedImpactDetails == null)
                    {
                        ProposedRun.reason = $"최대 비행 시간 {maxFlightSeconds:F1}초 동안 유효한 Floor impact가 없었습니다.";
                        Status += " (최대 시간이 지나 종료했습니다. 충돌 위치는 기록되지 않았습니다.)";
                    }
                    return;
                }
                nextPhysicsTime += captureStep;
            }
        }
    }

    private void Finish()
    {
        Running = false;
        if (string.IsNullOrEmpty(ballRecorder.LastSavedPath)) throw new IOException("Proposed CSV 저장이 완료되지 않았습니다.");
        visualizer.SetSimulationVisible(false);
        var recorded = ballRecorder.GetTrajectory();
        Proposed = CompleteProposedOutcome(recorded);
        RefreshEvaluation();
        ProposedRun.outcome = ProposedReplayOutcome.Success;
        ProposedRun.outputPath = ballRecorder.LastSavedPath;
        foreach (var sample in recorded.Samples) ProposedRun.impactComplete |= sample.impactEvent;
        // Comparison only, after the algorithm/physics run. Never provided to algorithm input.
        foreach (var sample in Baseline.Samples)
            if (sample.releaseEvent) { ProposedRun.baselineReleaseTime = sample.time; break; }
        visualizer.SetTrajectory("Proposed", Proposed);
        Status = "Proposed 결과 준비. 저장: " + ballRecorder.LastSavedPath;
        RefreshObservationBounds();
        Debug.Log("[Evaluation] " + Status);
        Notify("Replay 완료 · Proposed Ball CSV 생성.", EvaluationNoticeKind.Success);
        if (!ProposedRun.impactComplete && Proposed.EstimatedImpactDetails == null) Notify("Floor impact 미검출.", EvaluationNoticeKind.Warning);
    }

    private void StopProposed(ProposedReplayOutcome outcome, string reason)
    {
        Running = resultPlayback = false;
        if (ProposedRun != null) { ProposedRun.outcome = outcome; ProposedRun.reason = reason; }
        algorithm?.EndThrow();
        history.End();
        replayAdapter.EndAlgorithmReplay();
        ballRecorder.CancelReplayTrial();
        ball.Rigidbody.isKinematic = true;
        Proposed = null;
        RefreshEvaluation();
        visualizer.SetTrajectory("Proposed", new BallTrajectoryData(null, Array.Empty<BallTrajectorySample>()));
        visualizer.SetSimulationVisible(false);
        visualizer.SetPlaybackEnabled(false);
        visualizer.SetVisibleTime(double.PositiveInfinity);
        Status = $"Proposed {outcome}: {reason} (CSV 미생성)";
        Debug.LogWarning("[Evaluation] " + Status);
        if (reason.StartsWith("알고리즘이 놓기로 결정하기 전에")) Notify("Release 판단 0개.");
        else if (outcome == ProposedReplayOutcome.Cancelled) Notify("알고리즘 투척 취소 · CSV 미생성.", EvaluationNoticeKind.Warning);
        else Notify(outcome == ProposedReplayOutcome.InputUnavailable ? "Replay 입력 부족 · CSV 미생성." : "Replay 실행 실패 · CSV 미생성.", EvaluationNoticeKind.Error);
    }

    [ContextMenu("Load Existing Proposed Result")]
    public void LoadProposedResult()
    {
        if (Running || Baseline == null || LoadedControllerPath == null) return;
        try
        {
            string file = Path.GetFileName(LoadedControllerPath);
            string id = file.Substring(0, file.Length - "_controller.csv".Length);
            Proposed = CompleteProposedOutcome(ballLoader.Load(Path.Combine(ProposedOutputDirectory, id + "_proposed_ball.csv")));
            RefreshEvaluation();
            visualizer.SetTrajectory("Proposed", Proposed);
            ShowAllCore(false);
            RefreshObservationBounds();
            bool complete = false;
            foreach (var sample in Proposed.Samples) complete |= sample.impactEvent;
            Status = "저장된 Proposed CSV를 불러왔습니다" + (complete ? " (impact 있음): " : " (비행 미완료: 점선, impact 마커 없음): ") + Proposed.SourcePath;
            Debug.Log("[Evaluation] " + Status);
            Notify("기존 Proposed Ball CSV 불러오기 완료.", EvaluationNoticeKind.Success);
            if (!complete) Notify("Floor impact 미검출.", EvaluationNoticeKind.Warning);
        }
        catch (Exception e) { Fail(e); }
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
        ReferenceVisible = false;
        LoadedReferencePath = reference?.SourcePath;
        ReferenceSha256 = null;
        ReferenceMatchesAttempt = null;
        ReferenceStatus = reference == null ? "Reference 미연결" : "Reference 대응 미확인";
        RefreshEvaluation();
        AttemptGroup?.RefreshPrecision();
        visualizer.SetTrajectory("Reference", EmptyTrajectory());
        RefreshObservationBounds();
        AttemptGroup?.RefreshReference();
    }

    private static BallTrajectoryData EmptyTrajectory() => new BallTrajectoryData(null, Array.Empty<BallTrajectorySample>());
    public void ClearReference() => SetReference(null);

    public void LoadReferenceCsv(string filePath)
    {
        if (Running) return;
        ClearReference();
        if (string.IsNullOrWhiteSpace(filePath)) return;
        try
        {
            string path = Path.GetFullPath(filePath.Trim().Trim('"'));
            var loaded = ballLoader.LoadReference(path, out string hash);
            SetReference(loaded);
            LoadedReferencePath = path;
            ReferenceSha256 = hash;
            Notify("Reference CSV 불러오기 완료.", EvaluationNoticeKind.Success);
            ValidateReferenceAssociation();
            Debug.Log("[Evaluation Reference] " + path + "\nSHA-256=" + hash + "\n" + ReferenceStatus);
        }
        catch (Exception error)
        {
            ClearReference();
            ReferenceStatus = error.Message;
            Notify("Reference CSV 경로·형식·읽기 오류.", EvaluationNoticeKind.Error);
            Debug.LogWarning("[Evaluation Reference] " + error);
        }
    }

    private void ValidateReferenceAssociation()
    {
        if (Reference == null) return;
        string expected = LoadedAttempt?.Metadata.referenceSha256;
        ReferenceMatchesAttempt = string.IsNullOrWhiteSpace(expected) || ReferenceSha256 == null ? (bool?)null
            : string.Equals(expected.Trim(), ReferenceSha256, StringComparison.OrdinalIgnoreCase);
        ReferenceStatus = ReferenceMatchesAttempt == true ? "Reference 해시 일치" : ReferenceMatchesAttempt == false ? "Reference 해시 불일치" : "Reference 대응 미확인";
        if (ReferenceMatchesAttempt == false)
        {
            ReferenceVisible = false;
            visualizer.SetTrajectory("Reference", EmptyTrajectory());
            RefreshObservationBounds();
        }
        RefreshEvaluation();
        Notify(ReferenceStatus + ".", ReferenceMatchesAttempt == true ? EvaluationNoticeKind.Success : EvaluationNoticeKind.Warning);
        AttemptGroup?.RefreshPrecision();
    }

    public void SetReferenceVisible(bool visible)
    {
        if (visible && !ReferenceReady)
        {
            Notify(ReferenceMatchesAttempt == false ? "Reference 해시 불일치." : "Reference 미연결.", EvaluationNoticeKind.Warning);
            return;
        }
        ReferenceVisible = visible && ReferenceReady;
        visualizer.SetTrajectory("Reference", ReferenceVisible ? Reference : EmptyTrajectory());
        RefreshObservationBounds();
        Notify(ReferenceVisible ? "Reference 표시." : "Reference 숨김.");
    }

    [ContextMenu("Playback Results")]
    public void PlaybackResults()
    {
        if (Running || Baseline == null) return;
        if (!float.IsFinite(playbackSpeed) || playbackSpeed <= 0)
        {
            Fail(new InvalidOperationException("재생 속도는 유한한 양수여야 합니다."));
            return;
        }
        if (LoadedAttempt != null && Proposed == null
            && File.Exists(Path.Combine(ProposedOutputDirectory, LoadedAttempt.TrialId + "_proposed_ball.csv")))
        {
            LoadProposedResult();
            if (Proposed == null) return;
        }
        if (LoadedAttempt != null)
        {
            replayAdapter.BeginRecordedHeldReplay(Baseline, history);
            ReplayInputReport = replayAdapter.InputReport;
            replayInputIndex = 0;
            cursor = Math.Min(Baseline.Samples[0].time, controllerData.Samples[0].time);
            AdvanceRecordedInputs(cursor);
        }
        else cursor = Baseline.Samples[0].time;
        resultPlayback = true;
        visualizer.SetPlaybackEnabled(true);
        visualizer.SetVisibleTime(cursor);
        Notify("재생 시작.");
    }

    private void AdvanceRecordedInputs(double targetTime)
    {
        if (LoadedAttempt == null || ReplayInputReport == null || ReplayInputReport.Complete) return;
        while (replayInputIndex < controllerData.Samples.Count && controllerData.Samples[replayInputIndex].time <= targetTime)
            replayAdapter.FeedRecordedHeld(controllerData.Samples[replayInputIndex++], history);
        if (replayInputIndex == controllerData.Samples.Count)
        {
            replayAdapter.EndRecordedHeldReplay(history);
            Debug.Log("[Evaluation Input] " + ReplayInputReport.Summary);
        }
    }

    public void ShowAll() => ShowAllCore(true);

    private void ShowAllCore(bool announce)
    {
        resultPlayback = false;
        if (LoadedAttempt != null) replayAdapter.EndRecordedHeldReplay(history, false);
        visualizer.SetPlaybackEnabled(false);
        visualizer.SetVisibleTime(double.PositiveInfinity);
        if (announce) Notify("전체 궤적 표시.");
    }

    private void Fail(Exception error)
    {
        if (Running && ProposedRun != null)
        {
            StopProposed(error is InvalidDataException ? ProposedReplayOutcome.InputUnavailable : ProposedReplayOutcome.Failed, error.Message);
            return;
        }
        if (ProposedRun != null && ProposedRun.outcome == ProposedReplayOutcome.Running)
        {
            ProposedRun.outcome = error is InvalidDataException ? ProposedReplayOutcome.InputUnavailable : ProposedReplayOutcome.Failed;
            ProposedRun.reason = error.Message;
        }
        Running = resultPlayback = false;
        if (LoadedAttempt != null) replayAdapter.EndRecordedHeldReplay(history, false);
        if (visualizer != null) { visualizer.SetSimulationVisible(false); visualizer.SetPlaybackEnabled(false); }
        algorithm?.EndThrow();
        replayAdapter.EndAlgorithmReplay();
        if (history != null) history.End();
        if (ballRecorder != null) ballRecorder.CancelReplayTrial();
        Status = error.Message;
        Debug.LogError("[Evaluation] " + error);
        string message = error is DirectoryNotFoundException || error is FileNotFoundException ? "CSV 경로 또는 파일 오류."
            : error is UnauthorizedAccessException ? "CSV 접근 권한 오류."
            : error is InvalidDataException ? "CSV 또는 metadata 형식 오류."
            : error is IOException ? "CSV 읽기·저장 실패."
            : error is InvalidOperationException ? "Replay 실행 조건 오류." : "처리 중 오류 발생.";
        Notify(message, EvaluationNoticeKind.Error);
    }

    private void OnDisable()
    {
        Running = resultPlayback = false;
        if (LoadedAttempt != null) replayAdapter.EndRecordedHeldReplay(history, false);
        if (visualizer != null) visualizer.SetPlaybackEnabled(false);
        algorithm?.EndThrow();
        replayAdapter.EndAlgorithmReplay();
        if (history != null) history.End();
        if (ballRecorder != null) ballRecorder.CancelReplayTrial();
        if (simulationScene.IsValid() && simulationScene.isLoaded) SceneManager.UnloadSceneAsync(simulationScene);
    }

    private void LateUpdate()
    {
        UpdateObservationCamera();
        if (FreeCamera != null && FreeCamera.enabled) return;
        var mouse = Mouse.current;
        if (mouse != null && evaluationCamera != null && evaluationCamera.pixelRect.Contains(mouse.position.ReadValue()))
        {
            float wheel = mouse.scroll.ReadValue().y;
            // Current Input System normally already reports wheel steps as +/-1.
            if (InputSystem.settings.scrollDeltaBehavior == InputSettings.ScrollDeltaBehavior.KeepPlatformSpecificInputRange
                && (Application.platform == RuntimePlatform.WindowsEditor || Application.platform == RuntimePlatform.WindowsPlayer))
                wheel /= 120f;
            if (wheel != 0) AdjustObservationZoom(wheel);
        }
    }

    // Positive wheel steps zoom in. Each observation mode retains its own zoom.
    public void AdjustObservationZoom(float wheelSteps)
    {
        if (viewMode == EvaluationViewMode.ApproximateUser || !float.IsFinite(wheelSteps)) return;
        float factor = Mathf.Exp(-wheelSteps * 0.3f);
        if (viewMode == EvaluationViewMode.Side) sideZoom = Mathf.Clamp(sideZoom * factor, 0.3f, 8f);
        else diagonalZoom = Mathf.Clamp(diagonalZoom * factor, 0.3f, 8f);
        lastViewAspect = -1;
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
        if (lastFrameIncompleteTrajectory != frameIncompleteTrajectory)
        {
            lastFrameIncompleteTrajectory = frameIncompleteTrajectory;
            FreeCamera?.RequestFraming();
            RefreshObservationBounds();
        }
        if (!hasObservationBounds) RefreshObservationBounds();
        evaluationCamera.rect = new Rect(0, 0, 1, 1);
        float aspect = Screen.width / Mathf.Max(1f, Screen.height * evaluationCamera.rect.height);
        if (FreeCamera != null && FreeCamera.enabled && FreeCamera.HasNavigated) return;
        if (!Mathf.Approximately(lastViewAspect, aspect) || lastAppliedViewMode != viewMode)
        {
            ApplyObservationView(aspect);
            lastViewAspect = aspect;
            lastAppliedViewMode = viewMode;
        }
    }

    public void SetViewMode(EvaluationViewMode mode)
    {
        FreeCamera?.RequestFraming();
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
        RefreshUserObservationBounds();
        // Camera-only snapshot. Never passed to the throw algorithm or its history.
        try
        {
            var preview = controllerData ?? controllerLoader.LoadPath(LoadedControllerPath ?? Path.GetFullPath(controllerCsvPath));
            // A fixed observation point from the start of the Controller recording.
            ThrowSample sample = preview.Samples[0];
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
        {
            FrameSideCamera(evaluationCamera, observationBounds, observationDirection, aspect);
            evaluationCamera.orthographicSize *= sideZoom;
            if (frameIncompleteTrajectory)
            {
                // The underground timeout record can be hundreds of metres long.
                // Include its depth as well as its screen-space size in this opt-in view.
                float depth = Vector3.Dot(observationBounds.extents, Abs(evaluationCamera.transform.forward));
                evaluationCamera.transform.position = observationBounds.center - evaluationCamera.transform.forward * (depth + 9);
                evaluationCamera.farClipPlane = Mathf.Max(100, depth * 2 + 18);
            }
        }
        else if (viewMode == EvaluationViewMode.ElevatedDiagonal)
        {
            // Preserve the original Evaluation Camera viewing direction (2, 3, -7 preset).
            Quaternion rotation = new Quaternion(0.15494533f, -0.31551343f, 0.05230139f, 0.93472344f).normalized;
            FramePerspectiveCamera(evaluationCamera, observationBounds, rotation, aspect);
            // Screen-right translation, followed by a small forward move.
            evaluationCamera.transform.position += evaluationCamera.transform.right * 0.20f
                + evaluationCamera.transform.forward * 0.12f;
            float distance = Vector3.Dot(observationBounds.center - evaluationCamera.transform.position, evaluationCamera.transform.forward);
            evaluationCamera.transform.position -= evaluationCamera.transform.forward * distance * (diagonalZoom - 1);
            evaluationCamera.farClipPlane = Mathf.Max(100, distance * diagonalZoom + observationBounds.size.magnitude);
        }
        else
        {
            Pose pose;
            if (observerHeadPose.HasValue) pose = observerHeadPose.Value;
            else
            {
                // Without HMD evidence, observe the initial ball/rest area above the Cube.
                pose = new Pose(initialBallObservationPosition - observationDirection * 0.65f + Vector3.up * 0.35f,
                    Quaternion.LookRotation(observationDirection + Vector3.down * 0.15f, Vector3.up));
            }
            // Preserve recorded heading/pitch while removing HMD roll relative to the floor.
            Vector3 forward = pose.rotation * Vector3.forward;
            if (Vector3.Cross(forward, Vector3.up).sqrMagnitude < 0.0001f)
                forward = observationDirection;
            Quaternion levelRotation = Quaternion.LookRotation(forward, Vector3.up);
            evaluationCamera.transform.SetPositionAndRotation(pose.position,
                levelRotation * Quaternion.Euler(userViewLookDownDegrees, 0, 0));
            evaluationCamera.transform.localScale = Vector3.one;
            evaluationCamera.orthographic = false;
            evaluationCamera.fieldOfView = userViewFieldOfView;
            evaluationCamera.nearClipPlane = 0.03f;
            evaluationCamera.farClipPlane = 100;
            FitUserObservation(aspect);
        }
    }

    private static Vector3 Abs(Vector3 value) => new Vector3(Mathf.Abs(value.x), Mathf.Abs(value.y), Mathf.Abs(value.z));

    private void RefreshUserObservationBounds()
    {
        userObservationBounds = new Bounds(initialBallObservationPosition, Vector3.one * 0.15f);
        foreach (var environment in physicsEnvironment)
        {
            if (environment.GetComponent<MeshCollider>() != null) continue;
            foreach (var renderer in environment.GetComponentsInChildren<Renderer>()) userObservationBounds.Encapsulate(renderer.bounds);
        }
        if (Baseline != null)
            foreach (var segment in Baseline.Segments)
                userObservationBounds.Encapsulate(new Bounds(segment.Release.position, Vector3.one * 0.15f));
        // Snapshot only: playback and simulation must not move the user camera.
        hasUserObservationBounds = true;
    }

    private void FitUserObservation(float aspect)
    {
        if (!hasUserObservationBounds) RefreshUserObservationBounds();
        float minAngle = 90, maxAngle = -90;
        for (int x = -1; x <= 1; x += 2)
        for (int y = -1; y <= 1; y += 2)
        for (int z = -1; z <= 1; z += 2)
        {
            Vector3 point = userObservationBounds.center + Vector3.Scale(userObservationBounds.extents, new Vector3(x, y, z));
            Vector3 local = evaluationCamera.transform.InverseTransformPoint(point);
            float angle = Mathf.Atan2(local.y, local.z) * Mathf.Rad2Deg;
            minAngle = Mathf.Min(minAngle, angle);
            maxAngle = Mathf.Max(maxAngle, angle);
        }
        float halfView = Mathf.Max(userViewFieldOfView * 0.5f, (maxAngle - minAngle) * 0.5f + 3);
        float lower = -halfView + 3 - minAngle;
        float upper = halfView - 3 - maxAngle;
        float pitch = Mathf.Clamp(0, lower, upper);
        evaluationCamera.transform.rotation *= Quaternion.Euler(pitch, 0, 0);
        float requiredTangent = Mathf.Tan(userViewFieldOfView * Mathf.Deg2Rad * 0.5f);
        for (int x = -1; x <= 1; x += 2)
        for (int y = -1; y <= 1; y += 2)
        for (int z = -1; z <= 1; z += 2)
        {
            Vector3 point = userObservationBounds.center + Vector3.Scale(userObservationBounds.extents, new Vector3(x, y, z));
            Vector3 local = evaluationCamera.transform.InverseTransformPoint(point);
            if (local.z <= evaluationCamera.nearClipPlane) continue;
            requiredTangent = Mathf.Max(requiredTangent, Mathf.Abs(local.y) / local.z * 1.05f,
                Mathf.Abs(local.x) / (local.z * Mathf.Max(0.1f, aspect)) * 1.05f);
        }
        evaluationCamera.fieldOfView = Mathf.Clamp(2 * Mathf.Atan(requiredTangent) * Mathf.Rad2Deg, userViewFieldOfView, 110);
    }

    private void RefreshObservationBounds()
    {
        // The hidden physics ball may have fallen below the finite floor on timeout.
        // Keep the usual framing by default; the explicit display option includes the
        // complete recorded unfinished path, even hundreds of metres below the floor.
        observationBounds = new Bounds(initialBallObservationPosition, Vector3.one * 0.15f);
        foreach (var environment in physicsEnvironment)
        {
            // A large floor must not force the observation camera to zoom out.
            if (environment.GetComponent<MeshCollider>() != null) continue;
            foreach (var renderer in environment.GetComponentsInChildren<Renderer>()) observationBounds.Encapsulate(renderer.bounds);
        }
        var trajectories = AttemptGroup != null && AttemptGroup.ShowingAll
            ? AttemptGroup.Attempts.SelectMany(a=>new[] { a.Baseline,a.Proposed }).Concat(new[] { ReferenceVisible ? Reference : null })
            : new[] { Baseline, Proposed, ReferenceVisible ? Reference : null }.AsEnumerable();
        foreach (var trajectory in trajectories)
        {
            if (trajectory == null) continue;
            // Held motion is now displayed too; keep it inside the observation frame.
            foreach (var sample in trajectory.Samples)
                if (sample.isHeld) observationBounds.Encapsulate(sample.position);
            foreach (var segment in trajectory.Segments)
            {
                bool proposed = trajectory == Proposed || AttemptGroup != null && AttemptGroup.ShowingAll && AttemptGroup.Attempts.Any(a=>a.Proposed==trajectory);
                if (proposed && !BallTrajectoryVisualizer.IsVisibleFlight(segment)
                    && !(frameIncompleteTrajectory && BallTrajectoryVisualizer.IsIncompleteFlight(segment))) continue;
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
        Vector3 side = -Vector3.Cross(Vector3.up, direction.normalized);
        Vector3 offset = side * Mathf.Cos(8 * Mathf.Deg2Rad) - direction.normalized * Mathf.Sin(8 * Mathf.Deg2Rad)
            + Vector3.up * Mathf.Tan(3 * Mathf.Deg2Rad);
        FrameOrthographicCamera(camera, bounds, offset, aspect);
    }

    private static void FrameOrthographicCamera(Camera camera, Bounds bounds, Vector3 cameraOffset, float aspect)
    {
        camera.transform.SetPositionAndRotation(bounds.center + cameraOffset.normalized * 9f, Quaternion.LookRotation(-cameraOffset.normalized, Vector3.up));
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
        camera.orthographicSize = Mathf.Max(0.6f, halfHeight, halfWidth / Mathf.Max(0.1f, aspect)) * 1.12f + 0.1f;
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
        camera.transform.SetPositionAndRotation(bounds.center - rotation * Vector3.forward * (distance * 1.02f + 0.2f), rotation);
        camera.transform.localScale = Vector3.one;
    }

}
