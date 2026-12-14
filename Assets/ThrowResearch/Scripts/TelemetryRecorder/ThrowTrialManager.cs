using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Filtering;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Turning;
using UnityEngine.XR.Interaction.Toolkit.Attachment;

public enum ThrowTrialStage { Loading, WaitingForGrab, WaitingForRecording, RecordingHeld, InFlight, Cooldown, Completed, Error, Stopped, GeneratingReference, PracticeHeld, PracticeInFlight }

public partial class ThrowTrialManager : MonoBehaviour, IXRSelectFilter
{
    [Header("Capture")]
    [SerializeField] private ThrowTelemetryRecorder controllerRecorder;
    [SerializeField] private BallTelemetryRecorder ballRecorder;
    [SerializeField] private ThrowController throwController;
    [SerializeField] private ThrowBall ball;
    [SerializeField] private Rigidbody[] resetBodies = Array.Empty<Rigidbody>();
    [Header("Reference: asset > path > latest saved > bundled fallback")]
    [SerializeField] private TextAsset referenceCsv;
    [Tooltip("Absolute path or path relative to persistentDataPath/ThrowTelemetry. Empty = latest Reference.")]
    [SerializeField] private string referenceCsvPath = "";
    [Tooltip("Used only if no Reference exists on this device. Reference stays fixed for the session.")]
    [SerializeField] private TextAsset bundledReferenceFallback;
    [SerializeField] private TrialReferenceDisplay referenceDisplay;
    [SerializeField] private TrialParticipantGuidance guidance;
    [Header("Session")]
    [Tooltip("Ordered algorithm blocks. Add/reorder any number of entries; repeated algorithms are allowed. Changes apply on the next session.")]
    [SerializeField] private List<ThrowScenarioBlock> scenario = new List<ThrowScenarioBlock>();
    [Tooltip("Manual testing: repetitions are ignored; no automatic switch or finish. A single FourWay algorithm uses its own mode selector.")]
    [SerializeField] private bool manualAlgorithmSelection;
    public bool IsManualSession { get; private set; }
    // The 2x2 scene uses one runtime algorithm; its selector exclusively owns B and the guidance mode title.
    public bool IsFourWayManualSession => IsManualSession && sessionAlgorithms.Length == 1 &&
        sessionAlgorithms[0] is FourWayThrowAlgorithm;
    public bool CanSwitchFourWayCondition(FourWayThrowAlgorithm algorithm) =>
        IsFourWayManualSession && initialized && isActiveAndEnabled && !resetting && !trialActive &&
        !calibrationPending && !referenceGenerating && Stage == ThrowTrialStage.WaitingForGrab &&
        ball != null && !ball.IsHeld && IsParticipantInArea && throwController != null &&
        algorithm != null && throwController.ActiveAlgorithmBehaviour == algorithm;
    public bool IsSupportPushManualSession => IsManualSession && sessionAlgorithms.Length == 1 &&
        sessionAlgorithms[0] is VelocitySupportPushAlgorithm;
    public bool CanSwitchSupportPushCondition(VelocitySupportPushAlgorithm algorithm) =>
        IsSupportPushManualSession && initialized && isActiveAndEnabled && !resetting && !trialActive &&
        !calibrationPending && !referenceGenerating && Stage == ThrowTrialStage.WaitingForGrab &&
        ball != null && !ball.IsHeld && IsParticipantInArea && throwController != null &&
        algorithm != null && throwController.ActiveAlgorithmBehaviour == algorithm;
    private bool IsDedicatedSelectorSession => IsFourWayManualSession || IsSupportPushManualSession;
    private string recordedConditionName;
    private bool recordedPostCorrectionConfigured;
    private int[] manualCompleted = Array.Empty<int>();
    // Compatibility for scenes saved before scenario blocks existed.
    [SerializeField, HideInInspector, Min(1)] private int repetitionCount = 10;
    [SerializeField, Min(0)] private float nextTrialDelay = 3f;
    [SerializeField, Min(1)] private float maxFlightSeconds = 10f;
    [SerializeField, Min(1)] private float maxRecordingHeldSeconds = 60f;
    [SerializeField] private bool startOnPlay = true;
    [Header("Experiment area and interaction")]
    [SerializeField] private Transform participantHead;
    [Tooltip("Fixed scene reference for the allowed horizontal area. Defaults to the initial XR rig position.")]
    [SerializeField] private Transform participantAreaCenter;
    [SerializeField, Min(0.1f)] private float participantAreaRadius = 1.25f;
    [Tooltip("Maximum controller-to-ball collider distance for starting a grab, in metres.")]
    [SerializeField, Min(0.01f)] private float maxGrabDistance = 0.2f;
    private Vector3 areaCenterPosition;
    private bool boundaryMessage, attemptLeftArea;
    private NearFarInteractor[] nearFarInteractors = Array.Empty<NearFarInteractor>();
    private bool[] originalFarCasting, originalNearCasting;
    private InteractionAttachController[] attachControllers = Array.Empty<InteractionAttachController>();
    private bool[] originalManipulation;
    private LocomotionProvider[] locomotionProviders = Array.Empty<LocomotionProvider>();
    private bool[] originalLocomotionEnabled;
    public bool IsParticipantInArea => participantHead == null ||
        new Vector2(participantHead.position.x - areaCenterPosition.x, participantHead.position.z - areaCenterPosition.z).sqrMagnitude <= participantAreaRadius * participantAreaRadius;
    [Header("Ball colors")]
    [SerializeField] private Color heldColor = new Color(1f, 0.8f, 0.1f);
    [SerializeField] private Color recordingColor = new Color(1f, 0.18f, 0.08f);
    [SerializeField] private Color flightColor = new Color(0.12f, 0.8f, 1f);
    [SerializeField] private Color finishedColor = new Color(0.2f, 1f, 0.45f);

    public ThrowTrialStage Stage { get; private set; } = ThrowTrialStage.Loading;
    public bool TrialActive => trialActive;
    public int CompletedTrials { get; private set; }
    public int CurrentIteration => IsManualSession ? CompletedTrials + 1 : Mathf.Min(CompletedTrials + 1, TotalRepetitions);
    public int TotalRepetitions { get; private set; }
    public int CurrentBlockIndex { get; private set; }
    public int CompletedInBlock { get; private set; }
    public int BlockCount => sessionPlan.Length;
    public int CurrentBlockRepetitions => sessionPlan.Length == 0 ? 0 : sessionPlan[CurrentBlockIndex].repetitions;
    private SessionBlock[] sessionPlan = Array.Empty<SessionBlock>();
    private MonoBehaviour[] sessionAlgorithms = Array.Empty<MonoBehaviour>();
    public string LastTrialId { get; private set; }
    public string LastOutputFolder { get; private set; }
    public CaptureReferenceTrajectory Reference { get; private set; }
    public bool canProcess => true;
    private InputAction recordAction;
    private InputAction switchAlgorithmAction;
    private bool switchPressValid;
    private double switchPressedAt, unavailableNoticeUntil;
    private bool lastHudCanSwitch, lastHudNotice;
    private const double LongPressSeconds = 0.5;
    public const string ManualHudCharacters = "현재 투척 방식 R0V0 R1V0 R1 ON OFF V1: / B 짧게 전환 길게 미구현 공 준비 후 가능 기준 궤적 생성 중 오류 테스트 조건 -";
    private bool initialized, trialActive, resetting, subscribed, filterRegistered;
    private int attemptIndex;
    private double phaseStarted, nextIterationAt;
    private string sessionId, sessionUid, sessionOutputFolder, currentTrialId, currentOutputFolder, cooldownReason;
    private DateTimeOffset sessionStartedAt;
    private Pose initialBallPose;
    private bool initialBallKinematic;
    private Pose[] initialEnvironmentPoses;
    private bool[] initialEnvironmentKinematic;
    private Renderer[] ballRenderers;
    private MaterialPropertyBlock[] originalColors;
    private MaterialPropertyBlock colorBlock;
    // Editor validation only; device capture always uses ThrowCsvStorage.
    private string validationOutputRoot;
    public const string GrabInstruction = "오른손의 중지 버튼을 눌러 공을 잡고\n표시된 궤적을 따라 던져주세요.";
    public const string ArmInstruction = "A 버튼을 눌러 녹화를 활성화하세요.";
    public const string ThrowInstruction = "녹화 중\n공을 머리 위로 올려\n표시된 궤적을 따라 투척하세요.";
    public const string FlightInstruction = "공이 바닥에 닿기를 기다리는 중입니다.";
    public const string UnarmedInstruction = "아직 녹화가 켜지지 않았습니다.\n다시 공을 잡고 A 버튼을 눌러주세요.";
    public const string FlightTimeoutInstruction = "비행 시간이 초과되었습니다.\n기록을 저장하고 다시 진행합니다.";
    public const string HeldTimeoutInstruction = "녹화 대기가 오래 걸렸습니다.\n다시 진행합니다.";
    public const string CompleteInstruction = "모든 시행이 완료되었습니다.\n수고하셨습니다.";
    public const string ErrorInstruction = "실험 설정 확인이 필요합니다.\n담당자에게 알려주세요.";
    public const string AreaInstruction = "실험 범위를 벗어났습니다.\n처음 위치로 돌아와 주세요.";
    public const string AreaRetryInstruction = "실험 범위를 벗어나 기록을 중단했습니다.\n처음 위치로 돌아와 다시 진행하세요.";
    public const string GuidanceCharacters = "0123456789 /().:ABRV\n시행기록 저장 완료초 후 다음 시행을 시작합니다.실험 준비 중입니다." + GrabInstruction + ArmInstruction + ThrowInstruction + FlightInstruction + UnarmedInstruction + FlightTimeoutInstruction + HeldTimeoutInstruction + CompleteInstruction + ErrorInstruction + AreaInstruction + AreaRetryInstruction + CalibrationGrabInstruction + CalibrationThrowInstruction + ReferenceInstruction + "B: R0V0 R1V0 R0V1 R1V1" + ManualHudCharacters + PracticeThrowInstruction + PracticeGrabInstruction + NextParticipantInstruction + "실험 0123456789 테스트 투척 (A0B0) 공을 잡아주세요. A 버튼: 녹화 중 / 투척하세요. F: ON OFF";

    private void Awake()
    {
        colorBlock = new MaterialPropertyBlock();
        recordAction = new InputAction("ArmThrowTrial", InputActionType.Button, "<XRController>{RightHand}/primaryButton");
        switchAlgorithmAction = new InputAction("SwitchThrowAlgorithm", InputActionType.Button, "<XRController>{RightHand}/secondaryButton");
    }
    private void OnEnable()
    {
        recordAction.performed += OnRecordButton;
        recordAction.Enable();
        switchAlgorithmAction.performed += OnSwitchAlgorithmPressed;
        switchAlgorithmAction.canceled += OnSwitchAlgorithmReleased;
        switchAlgorithmAction.Enable();
        if (initialized) Subscribe();
    }
    private void Start()
    {
        try
        {
            if (ball == null || throwController == null || controllerRecorder == null || ballRecorder == null || referenceDisplay == null || guidance == null || throwController.Interactor == null)
                throw new InvalidOperationException("Trial Manager references are incomplete.");
            controllerRecorder.UseTrialManagerControl();
            initialBallPose = new Pose(ball.transform.position, ball.transform.rotation);
            initialBallKinematic = ball.Rigidbody.isKinematic;
            ConfigureExperimentControls();
            ball.LockUntilGrabbed();
            initialEnvironmentPoses = resetBodies.Select(b => new Pose(b.position, b.rotation)).ToArray();
            initialEnvironmentKinematic = resetBodies.Select(b => b.isKinematic).ToArray();
            ballRenderers = ball.GetComponentsInChildren<Renderer>();
            originalColors = ballRenderers.Select(_ => new MaterialPropertyBlock()).ToArray();
            for (int i = 0; i < ballRenderers.Length; i++) ballRenderers[i].GetPropertyBlock(originalColors[i]);
            ball.GrabInteractable.selectFilters.Add(this);
            filterRegistered = true;
            initialized = true;
            Subscribe();
            throwController.SetExperimentInteractionEnabled(false);
            if (startOnPlay) RestartSession();
        }
        catch (Exception error) { Fail(error); }
    }
    private void Subscribe()
    {
        if (subscribed) return;
        ball.GrabInteractable.selectEntered.AddListener(OnGrabbed);
        ball.GrabInteractable.selectExited.AddListener(OnReleased);
        subscribed = true;
    }
    private void ConfigureExperimentControls()
    {
        var rig = throwController.transform.root;
        if (participantHead == null) participantHead = rig.GetComponentInChildren<Camera>(true)?.transform;
        if (participantHead == null || !ValidDuration(participantAreaRadius) || !ValidDuration(maxGrabDistance))
            throw new InvalidOperationException("Assign participant head and valid area/grab distances.");
        areaCenterPosition = participantAreaCenter != null ? participantAreaCenter.position : rig.position;
        throwController.SetManagedGrabDistance(maxGrabDistance);
        nearFarInteractors = rig.GetComponentsInChildren<NearFarInteractor>(true);
        originalFarCasting = nearFarInteractors.Select(i => i.enableFarCasting).ToArray();
        originalNearCasting = nearFarInteractors.Select(i => i.enableNearCasting).ToArray();
        foreach (var interactor in nearFarInteractors) { interactor.enableFarCasting = false; interactor.enableNearCasting = true; }
        attachControllers = nearFarInteractors.Select(i => i.interactionAttachController as InteractionAttachController).Where(a => a != null).ToArray();
        originalManipulation = attachControllers.Select(a => a.useManipulationInput).ToArray();
        foreach (var attach in attachControllers) attach.useManipulationInput = false;
        locomotionProviders = rig.GetComponentsInChildren<LocomotionProvider>(true);
        originalLocomotionEnabled = locomotionProviders.Select(p => p.enabled).ToArray();
        // AB world-position differencing must not include virtual rig turning.
        // Preserve the original locomotion policy in all other scenes.
        bool abSession = UsesSupportPushScenario || scenario.Any(block => block != null && block.algorithm is VelocitySupportPushAlgorithm);
        foreach (var provider in locomotionProviders)
            if (abSession || (provider is not SnapTurnProvider && provider is not ContinuousTurnProvider)) provider.enabled = false;
    }
    private void OnDisable()
    {
        recordAction.performed -= OnRecordButton;
        recordAction.Disable();
        switchAlgorithmAction.performed -= OnSwitchAlgorithmPressed;
        switchAlgorithmAction.canceled -= OnSwitchAlgorithmReleased;
        switchPressValid = false;
        guidance?.SetAlgorithmStatus(null);
        switchAlgorithmAction.Disable();
        if (subscribed && ball != null)
        {
            ball.GrabInteractable.selectEntered.RemoveListener(OnGrabbed);
            ball.GrabInteractable.selectExited.RemoveListener(OnReleased);
            subscribed = false;
        }
        StopAllCoroutines();
        if (referenceGenerating)
        {
            try { ballRecorder.EndTrial(); } catch (Exception error) { Debug.LogException(error, this); }
            referenceGenerating = false;
        }
        if (trialActive)
        {
            try { SaveAttempt("interrupted"); }
            catch (Exception error) { Debug.LogException(error, this); }
        }
        throwController?.SetExperimentInteractionEnabled(false);
        Stage = ThrowTrialStage.Stopped;
        RefreshSupportPushScenarioHud();
    }
    private void OnDestroy()
    {
        for (int i = 0; i < nearFarInteractors.Length; i++)
            if (nearFarInteractors[i] != null) { nearFarInteractors[i].enableFarCasting = originalFarCasting[i]; nearFarInteractors[i].enableNearCasting = originalNearCasting[i]; }
        for (int i = 0; i < locomotionProviders.Length; i++)
            if (locomotionProviders[i] != null) locomotionProviders[i].enabled = originalLocomotionEnabled[i];
        for (int i = 0; i < attachControllers.Length; i++)
            if (attachControllers[i] != null) attachControllers[i].useManipulationInput = originalManipulation[i];
        throwController?.SetManagedGrabDistance(0f);
        ball?.UnlockWaitingBall();
        recordAction?.Dispose();
        switchAlgorithmAction?.Dispose();
        if (filterRegistered && ball != null && ball.GrabInteractable != null) ball.GrabInteractable.selectFilters.Remove(this);
        RestoreBallColor();
    }
    public bool Process(IXRSelectInteractor interactor, IXRSelectInteractable interactable) =>
        initialized && isActiveAndEnabled && !resetting && interactor == (IXRSelectInteractor)throwController.Interactor &&
        (ball.IsHeld || (IsParticipantInArea && throwController.IsBallWithinGrabDistance())) &&
        (Stage == ThrowTrialStage.WaitingForGrab || Stage == ThrowTrialStage.WaitingForRecording || Stage == ThrowTrialStage.RecordingHeld || Stage == ThrowTrialStage.PracticeHeld);

    [ContextMenu("Restart Experiment Session")]
    public void RestartSession()
    {
        if (!Application.isPlaying || !initialized || resetting || trialActive || referenceGenerating || ball.IsHeld) return;
        try
        {
            if (!ValidDuration(nextTrialDelay, true) || !ValidDuration(maxFlightSeconds) || !ValidDuration(maxRecordingHeldSeconds)) throw new ArgumentException("Invalid session configuration.");
            if (UsesExternalScenario) scenarioExperiment.BeginSession();
            SnapshotScenario();
            switchPressValid = false;
            unavailableNoticeUntil = 0;
            if (!IsManualSession) guidance?.SetAlgorithmStatus(null);
            calibrationPending = calibrateBeforeScenario;
            calibrationAttemptIndex = -1;
            calibrationSample = null;
            practiceCompleted = 0;
            practiceTargetCount = UsesSupportPushScenario && calibrationPending ? unrecordedPracticeThrows : 0;
            participantNumber = UsesSupportPushScenario && allowNextParticipant
                ? ThrowCsvStorage.NextParticipantNumber(validationOutputRoot) : 0;
            participantId = null;
            LastTrialId = LastOutputFolder = currentTrialId = currentOutputFolder = null;
            attemptLeftArea = false;
            if (practiceTargetCount > 0 && throwController.BaselineAlgorithmBehaviour is not XriBaselineThrowAlgorithm)
                throw new InvalidOperationException("Unrecorded practice requires the original XRI baseline.");
            ValidateCalibration();
            Reference = calibrationPending || UsesExternalScenario ? null : LoadReference();
            if (calibrationPending) referenceDisplay.ShowTargetOnly(calibrationTarget);
            else if (!UsesExternalScenario) referenceDisplay.Show(Reference);
            ShowParticipantArea();
            sessionStartedAt = DateTimeOffset.Now;
            sessionUid = Guid.NewGuid().ToString("N");
            sessionId = null;
            sessionOutputFolder = null;
            CompletedTrials = 0;
            CurrentBlockIndex = 0;
            CompletedInBlock = 0;
            attemptIndex = -1;
            StartCoroutine(PrepareIteration());
            Debug.Log(calibrationPending ? "[Trial Session] Waiting for calibration throw." : "[Trial Session] Scenario ready.", this);
        }
        catch (Exception error) { Fail(error); }
    }
    private void SnapshotScenario()
    {
        var blocks = UsesExternalScenario ? scenarioExperiment.AlgorithmBlocks() : scenario.Count == 0
            ? new[] { new ThrowScenarioBlock { algorithm = throwController.ActiveAlgorithmBehaviour, repetitions = repetitionCount } }
            : scenario.ToArray();
        var plan = new SessionBlock[blocks.Length];
        var algorithms = new MonoBehaviour[blocks.Length];
        int total = 0;
        for (int i = 0; i < blocks.Length; i++)
        {
            var block = blocks[i];
            if (block == null || block.algorithm == null || block.algorithm is not IThrowAlgorithm || block.repetitions < 1)
                throw new ArgumentException($"Scenario block {i + 1}: choose an IThrowAlgorithm component and repetitions >= 1.");
            if (!block.algorithm.gameObject.scene.IsValid() || !block.algorithm.gameObject.activeInHierarchy)
                throw new ArgumentException($"Scenario block {i + 1}: algorithm must belong to an active scene object.");
            total = checked(total + block.repetitions);
            algorithms[i] = block.algorithm;
            plan[i] = new SessionBlock { block = i + 1, algorithmType = block.algorithm.GetType().FullName,
                algorithmObject = block.algorithm.gameObject.name, repetitions = block.repetitions,
                conditionName = ScenarioConditionName(i),
                algorithmSettings = UsesSupportPushScenario && block.algorithm is VelocitySupportPushAlgorithm ab
                    ? ab.SnapshotScenarioSettings(ExperimentScenarioLoader.ParseSupportPushCondition(ScenarioConditionName(i)))
                    : JsonUtility.ToJson(block.algorithm) };
        }
        if (UsesSupportPushScenario && manualAlgorithmSelection)
            throw new InvalidOperationException("AB distance scenario requires automatic block progression; use the manual AB scene for toggles.");
        IsManualSession = manualAlgorithmSelection;
        if (IsManualSession)
            foreach (var block in plan) block.repetitions = 0; // unlimited; scenario.json marks manual mode
        sessionPlan = plan;
        sessionAlgorithms = algorithms;
        manualCompleted = new int[plan.Length];
        TotalRepetitions = IsManualSession ? 0 : total;
    }
    private void ShowParticipantArea()
    {
        var area = transform.Find("Participant area");
        if (area == null) { area = new GameObject("Participant area").transform; area.SetParent(transform, false); }
        var line = area.GetComponent<LineRenderer>();
        if (line == null) line = area.gameObject.AddComponent<LineRenderer>();
        line.sharedMaterial = referenceDisplay.GetComponentInChildren<LineRenderer>().sharedMaterial;
        line.useWorldSpace = true;
        line.loop = true;
        line.widthMultiplier = 0.015f;
        line.positionCount = 96;
        for (int i = 0; i < line.positionCount; i++)
        {
            float angle = 2f * Mathf.PI * i / line.positionCount;
            line.SetPosition(i, areaCenterPosition + new Vector3(Mathf.Cos(angle) * participantAreaRadius, 0.015f, Mathf.Sin(angle) * participantAreaRadius));
        }
    }
    private CaptureReferenceTrajectory LoadReference()
    {
        if (referenceCsv != null) return CaptureReferenceTrajectory.Parse(referenceCsv.text, "Asset:" + referenceCsv.name);
        if (!string.IsNullOrWhiteSpace(referenceCsvPath))
        {
            string path = Path.IsPathRooted(referenceCsvPath) ? referenceCsvPath : Path.Combine(ThrowCsvStorage.Root, referenceCsvPath);
            return CaptureReferenceTrajectory.Parse(File.ReadAllText(path), Path.GetFullPath(path));
        }
        string folder = Path.Combine(ThrowCsvStorage.Root, "Reference");
        string latest = Directory.Exists(folder) ? Directory.EnumerateFiles(folder, "*_ball.csv", SearchOption.AllDirectories).OrderByDescending(File.GetLastWriteTimeUtc).ThenBy(p => p, StringComparer.Ordinal).FirstOrDefault() : null;
        if (latest != null) return CaptureReferenceTrajectory.Parse(File.ReadAllText(latest), latest);
        if (bundledReferenceFallback != null) return CaptureReferenceTrajectory.Parse(bundledReferenceFallback.text, "Bundled:" + bundledReferenceFallback.name);
        throw new FileNotFoundException("No Reference CSV found on this device; assign an asset/path or bundled reference.");
    }
    private IEnumerator PrepareIteration()
    {
        resetting = true;
        boundaryMessage = false;
        throwController.SetExperimentInteractionEnabled(false);
        throwController.ResetManagedThrow();
        // Restore after XRI's deferred Drop/Detach finishes.
        yield return null;
        var rb = ball.Rigidbody;
        if (!rb.isKinematic) { rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero; }
        rb.isKinematic = true;
        ball.transform.SetPositionAndRotation(initialBallPose.position, initialBallPose.rotation);
        rb.position = initialBallPose.position;
        rb.rotation = initialBallPose.rotation;
        for (int i = 0; i < resetBodies.Length; i++)
        {
            var environment = resetBodies[i];
            if (!environment.isKinematic) { environment.linearVelocity = Vector3.zero; environment.angularVelocity = Vector3.zero; }
            environment.isKinematic = true;
            environment.position = initialEnvironmentPoses[i].position;
            environment.rotation = initialEnvironmentPoses[i].rotation;
            environment.transform.SetPositionAndRotation(environment.position, environment.rotation);
            environment.isKinematic = initialEnvironmentKinematic[i];
        }
        Physics.SyncTransforms();
        // Keep the initial dynamic state before grab, allowing XRI native detach to throw normally.
        rb.isKinematic = initialBallKinematic;
        rb.WakeUp();
        ball.LockUntilGrabbed();
        // Advance only after saving the previous attempt and ending deferred XRI detach.
        if (!IsManualSession && CompletedInBlock >= CurrentBlockRepetitions && CurrentBlockIndex + 1 < BlockCount)
        {
            CurrentBlockIndex++;
            CompletedInBlock = 0;
        }
        try
        {
            if (UsesSupportPushScenario && !calibrationPending)
                scenarioExperiment.ApplyAlgorithmCondition(CurrentBlockIndex, sessionAlgorithms[CurrentBlockIndex]);
            PrepareScenarioReference();
        }
        catch (Exception error) { resetting = false; Fail(error); yield break; }
        throwController.SetScenarioAlgorithm(calibrationPending ? throwController.BaselineAlgorithmBehaviour : sessionAlgorithms[CurrentBlockIndex]);
        RestoreBallColor();
        resetting = false;
        SetStage(ThrowTrialStage.WaitingForGrab, CurrentGrabInstruction, Color.white);
        throwController.SetExperimentInteractionEnabled(true);
    }
    private void OnRecordButton(InputAction.CallbackContext _)
    {
        if (Stage == ThrowTrialStage.Completed && UsesSupportPushScenario && allowNextParticipant)
        {
            RestartSession();
            return;
        }
        if (!UsesSupportPushScenario) TryArmRecording();
    }
    private bool CanSwitchManualAlgorithm => IsManualSession && !IsDedicatedSelectorSession && initialized && isActiveAndEnabled &&
        !resetting && !trialActive && !calibrationPending && !referenceGenerating &&
        Stage == ThrowTrialStage.WaitingForGrab && ball != null && !ball.IsHeld && IsParticipantInArea && BlockCount > 1;

    private void OnSwitchAlgorithmPressed(InputAction.CallbackContext _)
    {
        switchPressValid = CanSwitchManualAlgorithm;
        switchPressedAt = Time.realtimeSinceStartupAsDouble;
    }
    private void OnSwitchAlgorithmReleased(InputAction.CallbackContext _)
    {
        bool valid = switchPressValid && CanSwitchManualAlgorithm;
        switchPressValid = false;
        if (!valid) return;
        if (Time.realtimeSinceStartupAsDouble - switchPressedAt >= LongPressSeconds)
        {
            // The redesigned V1 is not implemented. Never silently enable an older model.
            unavailableNoticeUntil = Time.realtimeSinceStartupAsDouble + 2.5;
            RefreshManualHud();
            return;
        }
        unavailableNoticeUntil = 0;
        TryCycleManualAlgorithm();
    }

    private void RefreshManualHud()
    {
        if (guidance == null) return;
        if (!IsManualSession || IsDedicatedSelectorSession || Stage == ThrowTrialStage.Stopped) { guidance.SetAlgorithmStatus(null); return; }
        if (Stage == ThrowTrialStage.Error) { guidance.SetAlgorithmStatus("오류", recordingColor); return; }
        if (referenceGenerating) { guidance.SetAlgorithmStatus("기준 궤적 생성 중", Color.white); return; }
        if (resetting && Stage == ThrowTrialStage.Loading) { guidance.SetAlgorithmStatus("공 준비 중", Color.white); return; }
        var algorithm = throwController != null ? throwController.ActiveAlgorithmBehaviour : null;
        string label, flags;
        Color color = Color.white;
        if (algorithm is XriBaselineThrowAlgorithm) { label = "R0V0"; flags = "R1: OFF / V1: OFF"; }
        else if (algorithm is R1V0ThrowAlgorithm) { label = "R1V0"; flags = "R1: ON / V1: OFF"; color = new Color(0.55f, 1f, 0.78f); }
        else { label = $"조건 {CurrentBlockIndex + 1}"; flags = "R1: - / V1: -"; }
        string hint = calibrationPending ? "테스트 투척" : !CanSwitchManualAlgorithm ? "공 준비 후 전환 가능" :
            Time.realtimeSinceStartupAsDouble < unavailableNoticeUntil ? "V1 미구현" : "B 짧게: 전환 / 길게: V1 미구현";
        guidance.SetAlgorithmStatus($"현재 투척 방식\n{label}\n{flags}\n{hint}", color);
    }

    // Only change the algorithm after the previous ball reset and before BeginThrow.
    public bool TryCycleManualAlgorithm()
    {
        if (!CanSwitchManualAlgorithm) return false;
        int next = (CurrentBlockIndex + 1) % BlockCount;
        throwController.SetScenarioAlgorithm(sessionAlgorithms[next]);
        CurrentBlockIndex = next;
        CompletedInBlock = manualCompleted[next];
        SetStage(ThrowTrialStage.WaitingForGrab, CurrentGrabInstruction, Color.white);
        Debug.Log("[Manual Throw] " + sessionAlgorithms[next].GetType().Name, this);
        return true;
    }

    private string ManualAlgorithmLabel()
    {
        if (sessionAlgorithms.Length == 0) return "";
        var algorithm = sessionAlgorithms[CurrentBlockIndex];
        if (algorithm is XriBaselineThrowAlgorithm) return "R0V0";
        if (algorithm is R1V0ThrowAlgorithm) return "R1V0";
        // Other configured algorithms are identified by their scenario index,
        // not mislabelled as the new R/V models.
        return $"{CurrentBlockIndex + 1} / {BlockCount}";
    }
    public bool TryArmRecording()
    {
        if (IsUnrecordedPractice || Stage != ThrowTrialStage.WaitingForRecording || !ball.IsHeld || resetting || !IsParticipantInArea) return false;
        try
        {
            EnsureSessionOutput();
            if (calibrationPending)
            {
                currentTrialId = sessionId + $"_calibration_{++calibrationAttemptIndex:D3}";
                currentOutputFolder = Path.Combine(sessionOutputFolder, "Calibration", $"attempt_{calibrationAttemptIndex:D3}");
            }
            else
            {
                currentTrialId = sessionId + $"_attempt_{++attemptIndex:D3}";
                currentOutputFolder = ThrowCsvStorage.ScenarioAttemptFolder(sessionId, CurrentBlockIndex + 1, attemptIndex, validationOutputRoot);
            }
            if (Directory.Exists(currentOutputFolder) || File.Exists(currentOutputFolder))
                throw new IOException("Attempt output already exists: " + currentOutputFolder);
            Directory.CreateDirectory(currentOutputFolder);
            // Capture the selected condition before recording; do not infer it from the
            // legacy ThrowMode (all FourWay conditions share the same component).
            var activeAlgorithm = throwController.ActiveAlgorithmBehaviour;
            var conditionInfo = activeAlgorithm as IThrowConditionInfo;
            recordedConditionName = conditionInfo?.ConditionName ??
                (activeAlgorithm is XriBaselineThrowAlgorithm ? "R0V0" :
                 activeAlgorithm is R1V0ThrowAlgorithm ? "R1V0" : null);
            recordedPostCorrectionConfigured = conditionInfo?.PostCorrectionConfiguredForCondition ?? false;
            controllerRecorder.BeginTrial(currentTrialId, currentOutputFolder);
            ballRecorder.BeginTrial(currentTrialId, currentOutputFolder);
            trialActive = true;
            attemptLeftArea = false;
            phaseStarted = Time.realtimeSinceStartupAsDouble;
            SetBallColor(recordingColor);
            SetStage(ThrowTrialStage.RecordingHeld, calibrationPending ? CalibrationThrowInstruction : ThrowInstruction, recordingColor);
            return true;
        }
        catch (Exception error) { trialActive = controllerRecorder.IsRecording || ballRecorder.IsRecording; Fail(error); return false; }
    }
    private void OnGrabbed(SelectEnterEventArgs _)
    {
        if (resetting || Stage != ThrowTrialStage.WaitingForGrab) return;
        if (calibrationPending)
        {
            calibrationSample = new ThrowCalibrationSample();
            ObserveCalibrationController();
        }
        if (IsUnrecordedPractice)
        {
            if (controllerRecorder.IsRecording || ballRecorder.IsRecording)
            {
                Fail(new InvalidOperationException("Recording must be off during practice."));
                return;
            }
            attemptLeftArea = false;
            phaseStarted = Time.realtimeSinceStartupAsDouble;
            SetBallColor(heldColor);
            SetStage(ThrowTrialStage.PracticeHeld, PracticeThrowInstruction, heldColor);
            return;
        }
        if (UsesSupportPushScenario)
        {
            // selectEntered is the actual successful XRI grab, not a grip threshold.
            // Reuse the existing guarded capture lifecycle; no A button required.
            Stage = ThrowTrialStage.WaitingForRecording;
            if (!TryArmRecording() && Stage != ThrowTrialStage.Error)
                BeginCooldown(AreaRetryInstruction);
            return;
        }
        SetBallColor(heldColor);
        SetStage(ThrowTrialStage.WaitingForRecording, ArmInstruction, heldColor);
    }
    private void OnReleased(SelectExitEventArgs _)
    {
        if (resetting) return;
        if (Stage == ThrowTrialStage.PracticeHeld)
        {
            if (ball.IsManagedCancellationPending || !IsParticipantInArea || attemptLeftArea)
            {
                FinishPractice(false);
                return;
            }
            calibrationSample.Release(controllerRecorder.ControllerTransform.position, Time.realtimeSinceStartupAsDouble);
            phaseStarted = Time.realtimeSinceStartupAsDouble;
            SetBallColor(flightColor);
            SetStage(ThrowTrialStage.PracticeInFlight, FlightInstruction, flightColor);
            throwController.SetExperimentInteractionEnabled(false);
            return;
        }
        if (Stage == ThrowTrialStage.WaitingForRecording) { BeginCooldown(UnarmedInstruction); return; }
        if (Stage != ThrowTrialStage.RecordingHeld) return;
        // A failed R1 contact calculation is NOT a successful flight. Save
        // the attempt with an explicit cancellation outcome and retry it.
        if (ball.IsManagedCancellationPending)
        {
            FinishAttempt("algorithm_cancel", false, "릴리즈 추정 실패: 시행을 제외하고 다시 시도합니다.");
            return;
        }
        if (calibrationPending) calibrationSample.Release(controllerRecorder.ControllerTransform.position, Time.realtimeSinceStartupAsDouble);
        phaseStarted = Time.realtimeSinceStartupAsDouble;
        SetBallColor(flightColor);
        SetStage(ThrowTrialStage.InFlight, CurrentFlightInstruction, flightColor);
        throwController.SetExperimentInteractionEnabled(false);
    }
    public void NotifyBallImpact()
    {
        if (trialActive && Stage == ThrowTrialStage.InFlight)
        {
            if (UsesExternalScenario && !calibrationPending) scenarioExperiment.RecordImpact(ballRecorder.GetTrajectory());
            bool validArea = !attemptLeftArea && IsParticipantInArea;
            FinishAttempt(validArea ? "impact" : "out_of_bounds", validArea, validArea ? "기록 저장 완료" : AreaRetryInstruction);
        }
    }
    private void Update()
    {
        bool canSwitch = CanSwitchManualAlgorithm;
        if (!canSwitch) switchPressValid = false;
        bool notice = Time.realtimeSinceStartupAsDouble < unavailableNoticeUntil;
        if (lastHudCanSwitch != canSwitch || lastHudNotice != notice)
        {
            lastHudCanSwitch = canSwitch;
            lastHudNotice = notice;
            RefreshManualHud();
        }
        if (referenceGenerating) { UpdateReferenceGeneration(); return; }
        double now = Time.realtimeSinceStartupAsDouble;
        if (IsUnrecordedPractice && !resetting)
        {
            if (Stage == ThrowTrialStage.PracticeHeld && (!IsParticipantInArea || now - phaseStarted >= maxRecordingHeldSeconds))
            {
                FinishPractice(false);
                return;
            }
            if (Stage == ThrowTrialStage.PracticeInFlight)
            {
                if (!IsParticipantInArea) attemptLeftArea = true;
                if (now - phaseStarted >= maxFlightSeconds)
                {
                    FinishPractice(false);
                    return;
                }
            }
        }
        if (trialActive && !IsParticipantInArea)
        {
            attemptLeftArea = true;
            if (Stage == ThrowTrialStage.RecordingHeld) { FinishAttempt("out_of_bounds", false, AreaRetryInstruction); return; }
        }
        if (!resetting && (Stage == ThrowTrialStage.WaitingForGrab || Stage == ThrowTrialStage.WaitingForRecording))
        {
            bool outside = !IsParticipantInArea;
            // Keep release processing available when the participant already holds the ball.
            throwController.SetExperimentInteractionEnabled(!outside || ball.IsHeld);
            if (outside) { guidance.SetMessage(Progress() + AreaInstruction, recordingColor); boundaryMessage = true; }
            else if (boundaryMessage) { boundaryMessage = false; SetStage(Stage, ball.IsHeld ? ArmInstruction : CurrentGrabInstruction, ball.IsHeld ? heldColor : Color.white); }
        }
        if (Stage == ThrowTrialStage.InFlight && now - phaseStarted >= maxFlightSeconds) FinishAttempt("flight_timeout", false, FlightTimeoutInstruction);
        else if (Stage == ThrowTrialStage.RecordingHeld && now - phaseStarted >= maxRecordingHeldSeconds) FinishAttempt("held_timeout", false, HeldTimeoutInstruction);
        else if (Stage == ThrowTrialStage.Cooldown)
        {
            if (now >= nextIterationAt && !resetting) StartCoroutine(PrepareIteration());
            else guidance.SetMessage(Progress() + cooldownReason + $"\n{Mathf.CeilToInt((float)Math.Max(0, nextIterationAt - now))}초 후 다음 시행을 시작합니다.", Color.white);
        }
    }
    private void FinishAttempt(string outcome, bool success, string message)
    {
        try
        {
            SaveAttempt(outcome);
            if (calibrationPending)
            {
                if (success) StartCoroutine(GenerateSessionReference());
                else BeginCooldown(message);
                return;
            }
            if (success)
            {
                CompletedTrials++; CompletedInBlock++;
                if (IsManualSession) manualCompleted[CurrentBlockIndex] = CompletedInBlock;
            }
            SetBallColor(finishedColor);
            if (!IsManualSession && CompletedTrials >= TotalRepetitions)
            {
                throwController.SetExperimentInteractionEnabled(false);
                ball.Rigidbody.isKinematic = true;
                if (UsesSupportPushScenario && allowNextParticipant)
                {
                    SaveParticipantCompletion();
                    SetStage(ThrowTrialStage.Completed, CompleteInstruction + "\n" + NextParticipantInstruction, finishedColor);
                }
                else SetStage(ThrowTrialStage.Completed, CompleteInstruction, finishedColor);
            }
            else BeginCooldown(message);
        }
        catch (Exception error) { Fail(error); }
    }
    private void SaveAttempt(string outcome)
    {
        Exception saveError = null;
        try { controllerRecorder.EndTrial(); } catch (Exception error) { saveError = error; }
        try { ballRecorder.EndTrial(); } catch (Exception error) { saveError ??= error; }
        trialActive = false;
        if (saveError != null) throw saveError;
        if (calibrationPending)
        {
            SaveCalibrationMetadata(outcome);
            LastTrialId = currentTrialId;
            LastOutputFolder = currentOutputFolder;
            return;
        }
        var block = sessionPlan[CurrentBlockIndex];
        var metadata = new TrialMetadata { participantId = participantId, manualAlgorithmSelection = IsManualSession, sessionId = sessionId, sessionUid = sessionUid, trialId = currentTrialId, iteration = CurrentIteration, attempt = attemptIndex, referenceSource = Reference.Source, referenceSha256 = Reference.Sha256, throwMode = throwController.Mode.ToString(), outcome = outcome, timestampUtc = DateTime.UtcNow.ToString("O"),
            scenarioBlock = CurrentBlockIndex + 1, blockIteration = CompletedInBlock + 1, blockRepetitions = block.repetitions,
            algorithmType = block.algorithmType, algorithmObject = block.algorithmObject,
            conditionName = recordedConditionName, postCorrectionConfiguredForCondition = recordedPostCorrectionConfigured,
            algorithmFailureReason = outcome == "algorithm_cancel"
                ? (throwController.ActiveAlgorithmBehaviour as IThrowAlgorithmDiagnostics)?.LastFailureReason : null };
        if (UsesExternalScenario)
        {
            var task = scenarioExperiment.Config.blocks[CurrentBlockIndex];
            metadata.algorithmId = task.algorithmId;
            metadata.taskType = task.task;
            metadata.distanceM = task.distanceM;
            metadata.referenceId = scenarioExperiment.ReferenceMetadata.referenceId;
            metadata.referenceSourceKind = scenarioExperiment.ReferenceMetadata.sourceKind;
            metadata.referenceHasGtSource = scenarioExperiment.ReferenceMetadata.hasGtSource;
            scenarioExperiment.SaveTask(currentOutputFolder, outcome);
        }
        ThrowCsvStorage.WriteNew(Path.Combine(currentOutputFolder, "trial_metadata.json"), JsonUtility.ToJson(metadata, true));
        if (throwController.ActiveAlgorithmBehaviour is VelocitySupportPushAlgorithm ab)
            ab.SaveDiagnostics(currentOutputFolder, outcome);
        LastTrialId = currentTrialId;
        LastOutputFolder = currentOutputFolder;
    }
    private void BeginCooldown(string reason)
    {
        cooldownReason = reason;
        nextIterationAt = Time.realtimeSinceStartupAsDouble + nextTrialDelay;
        throwController.SetExperimentInteractionEnabled(false);
        SetStage(ThrowTrialStage.Cooldown, reason, Color.white);
    }
    private string Progress()
    {
        if (IsUnrecordedPractice)
        {
            int displayed = Stage == ThrowTrialStage.Cooldown ? practiceCompleted : Mathf.Min(practiceCompleted + 1, practiceTargetCount);
            return $"실험 {participantNumber:D3}\n테스트 투척 (A0B0) {displayed} / {practiceTargetCount}\n기록 OFF\n\n";
        }
        if (calibrationPending) return "테스트 투척\n\n";
        if (UsesSupportPushScenario && allowNextParticipant && Stage == ThrowTrialStage.Completed)
            return $"실험 {participantNumber:D3} / {CompletedTrials}\n\n";
        if (IsDedicatedSelectorSession) return "";
        if (IsManualSession) return $"{ManualAlgorithmLabel()} / {CompletedTrials}\n" +
            (Stage == ThrowTrialStage.WaitingForGrab && BlockCount > 1 ? "B: 다음\n\n" : "\n");
        string participant = UsesSupportPushScenario && allowNextParticipant ? $"실험 {participantNumber:D3}\n" : "";
        return participant + $"({CurrentBlockIndex + 1} / {BlockCount}) 시행 {Mathf.Min(CompletedInBlock + 1, CurrentBlockRepetitions)} / {CurrentBlockRepetitions}\n\n";
    }
    private void SetStage(ThrowTrialStage stage, string message, Color color)
    {
        Stage = stage;
        if (stage != ThrowTrialStage.WaitingForGrab) switchPressValid = false;
        if (IsDedicatedSelectorSession && !calibrationPending)
        {
            if (message == GrabInstruction) message = "공을 잡아주세요.";
            else if (message == ArmInstruction) message = "A 버튼: 녹화";
            else if (message == ThrowInstruction) message = "녹화 중 / 투척하세요.";
        }
        guidance?.SetMessage(Progress() + message, color);
        RefreshManualHud();
        RefreshSupportPushScenarioHud();
    }
    private void SetBallColor(Color color)
    {
        if (ballRenderers == null) return;
        foreach (var renderer in ballRenderers) { renderer.GetPropertyBlock(colorBlock); colorBlock.SetColor("_BaseColor", color); colorBlock.SetColor("_Color", color); renderer.SetPropertyBlock(colorBlock); }
    }
    private void RestoreBallColor()
    {
        if (ballRenderers == null) return;
        for (int i = 0; i < ballRenderers.Length; i++) if (ballRenderers[i] != null) ballRenderers[i].SetPropertyBlock(originalColors[i]);
    }
    private void Fail(Exception error)
    {
        throwController?.SetExperimentInteractionEnabled(false);
        SetStage(ThrowTrialStage.Error, ErrorInstruction, recordingColor);
        Debug.LogException(error, this);
    }
    private static bool ValidDuration(float value, bool allowZero = false) => !float.IsNaN(value) && !float.IsInfinity(value) && (allowZero ? value >= 0 : value > 0);
    [Serializable] private class TrialMetadata { public string participantId, algorithmId, taskType, referenceId, referenceSourceKind; public bool referenceHasGtSource; public float distanceM; public int layoutVersion = 3; public bool manualAlgorithmSelection; public string sessionId, sessionUid, trialId, referenceSource, referenceSha256, throwMode, outcome, timestampUtc, algorithmType, algorithmObject, algorithmFailureReason, conditionName; public bool postCorrectionConfiguredForCondition; public int iteration, attempt, scenarioBlock, blockIteration, blockRepetitions; }
    [Serializable] private class SessionBlock { public int block, repetitions; public string algorithmType, algorithmObject, algorithmSettings, conditionName; }
    [Serializable] private class SessionScenario { public bool manualAlgorithmSelection; public int totalRepetitions, unrecordedPracticeThrows; public SessionBlock[] blocks; }
}
