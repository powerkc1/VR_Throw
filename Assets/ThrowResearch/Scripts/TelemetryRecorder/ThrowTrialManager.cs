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

public enum ThrowTrialStage { Loading, WaitingForGrab, WaitingForRecording, RecordingHeld, InFlight, Cooldown, Completed, Error, Stopped, GeneratingReference, WaitingForStudyContinuation }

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
    public int CurrentIteration => Mathf.Min(CompletedTrials + 1, TotalRepetitions);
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
    public const string GuidanceCharacters = "0123456789 /().:A\n시행기록 저장 완료초 후 다음 시행을 시작합니다.실험 준비 중입니다." + GrabInstruction + ArmInstruction + ThrowInstruction + FlightInstruction + UnarmedInstruction + FlightTimeoutInstruction + HeldTimeoutInstruction + CompleteInstruction + ErrorInstruction + AreaInstruction + AreaRetryInstruction + CalibrationGrabInstruction + CalibrationThrowInstruction + ReferenceInstruction;

    private void Awake()
    {
        colorBlock = new MaterialPropertyBlock();
        recordAction = new InputAction("ArmThrowTrial", InputActionType.Button, "<XRController>{RightHand}/primaryButton");
        studyContinueAction = new InputAction("ResumeStudyCondition", InputActionType.Button);
        studyContinueAction.AddBinding("<Keyboard>/enter");
        studyContinueAction.AddBinding("<XRController>{RightHand}/secondaryButton");
    }
    private void OnEnable()
    {
        recordAction.performed += OnRecordButton;
        recordAction.Enable();
        studyContinueAction.performed += OnStudyContinue;
        studyContinueAction.Enable();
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
        // Keep the sample's configured turn mode available; block translation providers only.
        foreach (var provider in locomotionProviders)
            if (provider is not SnapTurnProvider && provider is not ContinuousTurnProvider) provider.enabled = false;
    }
    private void OnDisable()
    {
        recordAction.performed -= OnRecordButton;
        recordAction.Disable();
        studyContinueAction.performed -= OnStudyContinue;
        studyContinueAction.Disable();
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
        if (ball != null) ball.UnlockWaitingBall();
        recordAction?.Dispose();
        studyContinueAction?.Dispose();
        if (filterRegistered && ball != null && ball.GrabInteractable != null) ball.GrabInteractable.selectFilters.Remove(this);
        RestoreBallColor();
    }
    public bool Process(IXRSelectInteractor interactor, IXRSelectInteractable interactable) =>
        initialized && isActiveAndEnabled && !resetting && interactor == (IXRSelectInteractor)throwController.Interactor &&
        (ball.IsHeld || (IsParticipantInArea && throwController.IsBallWithinGrabDistance())) &&
        (Stage == ThrowTrialStage.WaitingForGrab || Stage == ThrowTrialStage.WaitingForRecording || Stage == ThrowTrialStage.RecordingHeld);

    [ContextMenu("Restart Experiment Session")]
    public void RestartSession()
    {
        if (!Application.isPlaying || !initialized || resetting || trialActive || referenceGenerating || ball.IsHeld) return;
        try
        {
            if (!ValidDuration(nextTrialDelay, true) || !ValidDuration(maxFlightSeconds) || !ValidDuration(maxRecordingHeldSeconds)) throw new ArgumentException("Invalid session configuration.");
            if (UsesExternalScenario) scenarioExperiment.BeginSession();
            SnapshotScenario();
            calibrationPending = calibrateBeforeScenario && !IsFixedStudy;
            calibrationAttemptIndex = -1;
            calibrationSample = null;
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
                algorithmSettings = JsonUtility.ToJson(block.algorithm) };
        }
        sessionPlan = plan;
        sessionAlgorithms = algorithms;
        TotalRepetitions = total;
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
        if (CompletedInBlock >= CurrentBlockRepetitions && CurrentBlockIndex + 1 < BlockCount)
        {
            CurrentBlockIndex++;
            CompletedInBlock = 0;
        }
        try { PrepareScenarioReference(); }
        catch (Exception error) { resetting = false; Fail(error); yield break; }
        throwController.SetScenarioAlgorithm(calibrationPending ? throwController.BaselineAlgorithmBehaviour : sessionAlgorithms[CurrentBlockIndex]);
        RestoreBallColor();
        resetting = false;
        SetStage(ThrowTrialStage.WaitingForGrab, CurrentGrabInstruction, Color.white);
        throwController.SetExperimentInteractionEnabled(true);
    }
    private void OnRecordButton(InputAction.CallbackContext _) => TryArmRecording();
    public bool TryArmRecording()
    {
        if (Stage != ThrowTrialStage.WaitingForRecording || !ball.IsHeld || resetting || !IsParticipantInArea) return false;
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
        SetBallColor(heldColor);
        SetStage(ThrowTrialStage.WaitingForRecording, ArmInstruction, heldColor);
    }
    private void OnReleased(SelectExitEventArgs _)
    {
        if (resetting) return;
        if (Stage == ThrowTrialStage.WaitingForRecording) { BeginCooldown(UnarmedInstruction); return; }
        if (Stage != ThrowTrialStage.RecordingHeld) return;
        if (calibrationPending) calibrationSample.Release(controllerRecorder.ControllerTransform.position, Time.realtimeSinceStartupAsDouble);
        phaseStarted = Time.realtimeSinceStartupAsDouble;
        SetBallColor(flightColor);
        SetStage(ThrowTrialStage.InFlight, CurrentFlightInstruction, flightColor);
        throwController.SetExperimentInteractionEnabled(false);
    }
    public void NotifyBallImpact(Collider surface = null)
    {
        if (trialActive && Stage == ThrowTrialStage.InFlight)
        {
            if (UsesExternalScenario && !calibrationPending) scenarioExperiment.RecordImpact(ballRecorder.GetTrajectory(), surface);
            bool validArea = !attemptLeftArea && IsParticipantInArea;
            FinishAttempt(validArea ? "impact" : "out_of_bounds", validArea, validArea ? "기록 저장 완료" : AreaRetryInstruction);
        }
    }
    private void Update()
    {
        if (referenceGenerating) { UpdateReferenceGeneration(); return; }
        double now = Time.realtimeSinceStartupAsDouble;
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
        if (Stage == ThrowTrialStage.InFlight && now - phaseStarted >= maxFlightSeconds)
        {
            if (IsFixedStudy && (attemptLeftArea || !IsParticipantInArea))
                FinishAttempt("out_of_bounds", false, AreaRetryInstruction);
            else
                FinishAttempt("flight_timeout", IsFixedStudy, IsFixedStudy ? "비행 시간 초과. 기록 저장 완료" : FlightTimeoutInstruction);
        }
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
            if (success) { CompletedTrials++; CompletedInBlock++; }
            SetBallColor(finishedColor);
            if (CompletedTrials >= TotalRepetitions)
            {
                throwController.SetExperimentInteractionEnabled(false);
                ball.Rigidbody.isKinematic = true;
                SetStage(ThrowTrialStage.Completed, IsFixedStudy ? StudyCompletedInstruction : CompleteInstruction, finishedColor);
            }
            else if (!PauseBetweenStudyConditions()) BeginCooldown(message);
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
        var metadata = new TrialMetadata { sessionId = sessionId, sessionUid = sessionUid, trialId = currentTrialId, iteration = CurrentIteration, attempt = attemptIndex, referenceSource = Reference.Source, referenceSha256 = Reference.Sha256, throwMode = throwController.Mode.ToString(), outcome = outcome, timestampUtc = DateTime.UtcNow.ToString("O"),
            scenarioBlock = CurrentBlockIndex + 1, blockIteration = CompletedInBlock + 1, blockRepetitions = block.repetitions,
            algorithmType = block.algorithmType, algorithmObject = block.algorithmObject };
        if (UsesExternalScenario)
        {
            var task = scenarioExperiment.Config.blocks[CurrentBlockIndex];
            metadata.algorithmId = task.algorithmId;
            metadata.taskType = task.task;
            metadata.distanceM = task.distanceM;
            metadata.referenceId = scenarioExperiment.ReferenceMetadata.source.id;
            if (task.IsStudy)
            {
                metadata.taskId = task.taskId;
                metadata.conditionIndex = task.conditionIndex;
                metadata.phase = task.phase;
            }
            scenarioExperiment.SaveTask(currentOutputFolder, outcome);
        }
        ThrowCsvStorage.WriteNew(Path.Combine(currentOutputFolder, "trial_metadata.json"), JsonUtility.ToJson(metadata, true));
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
    private string Progress() => calibrationPending ? "테스트 투척\n\n" : ScenarioLabel() + $"({CurrentBlockIndex + 1} / {BlockCount}) 시행 {Mathf.Min(CompletedInBlock + 1, CurrentBlockRepetitions)} / {CurrentBlockRepetitions}\n\n";
    private void SetStage(ThrowTrialStage stage, string message, Color color) { Stage = stage; guidance?.SetMessage(Progress() + message, color); }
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
    [Serializable] private class TrialMetadata { public string algorithmId, taskType, referenceId, taskId, phase; public float distanceM; public int layoutVersion = 3; public string sessionId, sessionUid, trialId, referenceSource, referenceSha256, throwMode, outcome, timestampUtc, algorithmType, algorithmObject; public int iteration, attempt, scenarioBlock, blockIteration, blockRepetitions, conditionIndex; }
    [Serializable] private class SessionBlock { public int block, repetitions; public string algorithmType, algorithmObject, algorithmSettings; }
    [Serializable] private class SessionScenario { public int totalRepetitions; public SessionBlock[] blocks; }
}
