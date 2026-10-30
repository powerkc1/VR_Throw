using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Filtering;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

public enum ThrowTrialStage { Loading, WaitingForGrab, WaitingForRecording, RecordingHeld, InFlight, Cooldown, Completed, Error, Stopped }

public class ThrowTrialManager : MonoBehaviour, IXRSelectFilter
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
    [SerializeField, Min(1)] private int repetitionCount = 10;
    [SerializeField, Min(0)] private float nextTrialDelay = 3f;
    [SerializeField, Min(1)] private float maxFlightSeconds = 10f;
    [SerializeField, Min(1)] private float maxRecordingHeldSeconds = 60f;
    [SerializeField] private bool startOnPlay = true;
    [Header("Ball colors")]
    [SerializeField] private Color heldColor = new Color(1f, 0.8f, 0.1f);
    [SerializeField] private Color recordingColor = new Color(1f, 0.18f, 0.08f);
    [SerializeField] private Color flightColor = new Color(0.12f, 0.8f, 1f);
    [SerializeField] private Color finishedColor = new Color(0.2f, 1f, 0.45f);

    public ThrowTrialStage Stage { get; private set; } = ThrowTrialStage.Loading;
    public bool TrialActive => trialActive;
    public int CompletedTrials { get; private set; }
    public int CurrentIteration => Mathf.Min(CompletedTrials + 1, repetitionCount);
    public string LastTrialId { get; private set; }
    public string LastOutputFolder { get; private set; }
    public CaptureReferenceTrajectory Reference { get; private set; }
    public bool canProcess => true;
    private InputAction recordAction;
    private bool initialized, trialActive, resetting, subscribed, filterRegistered;
    private int attemptIndex;
    private double phaseStarted, nextIterationAt;
    private string sessionId, currentTrialId, currentOutputFolder, cooldownReason;
    private Pose initialBallPose;
    private bool initialBallKinematic;
    private Pose[] initialEnvironmentPoses;
    private bool[] initialEnvironmentKinematic;
    private Renderer[] ballRenderers;
    private MaterialPropertyBlock[] originalColors;
    private MaterialPropertyBlock colorBlock;
    // Editor validation only; device capture always uses ThrowCsvStorage.
    private string validationOutputRoot;
    public const string GrabInstruction = "오른손의 중지·검지 버튼을 함께 눌러\n공을 잡고 표시된 궤적을 따라 던져주세요.";
    public const string ArmInstruction = "A 버튼을 눌러 녹화를 활성화하세요.";
    public const string ThrowInstruction = "녹화 중\n공을 머리 위로 올려\n표시된 궤적을 따라 투척하세요.";
    public const string FlightInstruction = "공이 바닥에 닿기를 기다리는 중입니다.";
    public const string UnarmedInstruction = "아직 녹화가 켜지지 않았습니다.\n다시 공을 잡고 A 버튼을 눌러주세요.";
    public const string FlightTimeoutInstruction = "비행 시간이 초과되었습니다.\n기록을 저장하고 다시 진행합니다.";
    public const string HeldTimeoutInstruction = "녹화 대기가 오래 걸렸습니다.\n다시 진행합니다.";
    public const string CompleteInstruction = "모든 시행이 완료되었습니다.\n수고하셨습니다.";
    public const string ErrorInstruction = "실험 설정 확인이 필요합니다.\n담당자에게 알려주세요.";
    public const string GuidanceCharacters = "0123456789 /().:A\n시행기록 저장 완료초 후 다음 시행을 시작합니다.실험 준비 중입니다." + GrabInstruction + ArmInstruction + ThrowInstruction + FlightInstruction + UnarmedInstruction + FlightTimeoutInstruction + HeldTimeoutInstruction + CompleteInstruction + ErrorInstruction;

    private void Awake()
    {
        colorBlock = new MaterialPropertyBlock();
        recordAction = new InputAction("ArmThrowTrial", InputActionType.Button, "<XRController>{RightHand}/primaryButton");
    }
    private void OnEnable()
    {
        recordAction.performed += OnRecordButton;
        recordAction.Enable();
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
    private void OnDisable()
    {
        recordAction.performed -= OnRecordButton;
        recordAction.Disable();
        if (subscribed && ball != null)
        {
            ball.GrabInteractable.selectEntered.RemoveListener(OnGrabbed);
            ball.GrabInteractable.selectExited.RemoveListener(OnReleased);
            subscribed = false;
        }
        StopAllCoroutines();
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
        recordAction?.Dispose();
        if (filterRegistered && ball != null && ball.GrabInteractable != null) ball.GrabInteractable.selectFilters.Remove(this);
        RestoreBallColor();
    }
    public bool Process(IXRSelectInteractor interactor, IXRSelectInteractable interactable) =>
        initialized && isActiveAndEnabled && !resetting && interactor == (IXRSelectInteractor)throwController.Interactor &&
        (Stage == ThrowTrialStage.WaitingForGrab || Stage == ThrowTrialStage.WaitingForRecording || Stage == ThrowTrialStage.RecordingHeld);

    [ContextMenu("Restart Experiment Session")]
    public void RestartSession()
    {
        if (!Application.isPlaying || !initialized || resetting || trialActive || ball.IsHeld) return;
        try
        {
            if (repetitionCount < 1 || !ValidDuration(nextTrialDelay, true) || !ValidDuration(maxFlightSeconds) || !ValidDuration(maxRecordingHeldSeconds)) throw new ArgumentException("Invalid session configuration.");
            Reference = LoadReference();
            referenceDisplay.Show(Reference);
            sessionId = $"{DateTime.Now:yyyyMMdd_HHmmss_fff}_{Guid.NewGuid():N}";
            CompletedTrials = 0;
            attemptIndex = 0;
            StartCoroutine(PrepareIteration());
            Debug.Log("[Trial Session] Reference fixed: " + Reference.Source + " | SHA256 " + Reference.Sha256, this);
        }
        catch (Exception error) { Fail(error); }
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
        RestoreBallColor();
        resetting = false;
        SetStage(ThrowTrialStage.WaitingForGrab, GrabInstruction, Color.white);
        throwController.SetExperimentInteractionEnabled(true);
    }
    private void OnRecordButton(InputAction.CallbackContext _) => TryArmRecording();
    public bool TryArmRecording()
    {
        if (Stage != ThrowTrialStage.WaitingForRecording || !ball.IsHeld || resetting) return false;
        try
        {
            currentTrialId = sessionId + $"_trial_{CurrentIteration:D3}_attempt_{++attemptIndex:D3}";
            currentOutputFolder = validationOutputRoot == null ? ThrowCsvStorage.TrialFolder(currentTrialId) : Path.Combine(validationOutputRoot, currentTrialId);
            Directory.CreateDirectory(currentOutputFolder);
            controllerRecorder.BeginTrial(currentTrialId, validationOutputRoot == null ? null : currentOutputFolder);
            ballRecorder.BeginTrial(currentTrialId, validationOutputRoot == null ? null : currentOutputFolder);
            trialActive = true;
            phaseStarted = Time.realtimeSinceStartupAsDouble;
            SetBallColor(recordingColor);
            SetStage(ThrowTrialStage.RecordingHeld, ThrowInstruction, recordingColor);
            return true;
        }
        catch (Exception error) { trialActive = controllerRecorder.IsRecording || ballRecorder.IsRecording; Fail(error); return false; }
    }
    private void OnGrabbed(SelectEnterEventArgs _)
    {
        if (resetting || Stage != ThrowTrialStage.WaitingForGrab) return;
        SetBallColor(heldColor);
        SetStage(ThrowTrialStage.WaitingForRecording, ArmInstruction, heldColor);
    }
    private void OnReleased(SelectExitEventArgs _)
    {
        if (resetting) return;
        if (Stage == ThrowTrialStage.WaitingForRecording) { BeginCooldown(UnarmedInstruction); return; }
        if (Stage != ThrowTrialStage.RecordingHeld) return;
        phaseStarted = Time.realtimeSinceStartupAsDouble;
        SetBallColor(flightColor);
        SetStage(ThrowTrialStage.InFlight, FlightInstruction, flightColor);
        throwController.SetExperimentInteractionEnabled(false);
    }
    public void NotifyBallImpact()
    {
        if (trialActive && Stage == ThrowTrialStage.InFlight) FinishAttempt("impact", true, "기록 저장 완료");
    }
    private void Update()
    {
        double now = Time.realtimeSinceStartupAsDouble;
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
            if (success) CompletedTrials++;
            SetBallColor(finishedColor);
            if (CompletedTrials >= repetitionCount)
            {
                throwController.SetExperimentInteractionEnabled(false);
                ball.Rigidbody.isKinematic = true;
                SetStage(ThrowTrialStage.Completed, CompleteInstruction, finishedColor);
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
        var metadata = new TrialMetadata { sessionId = sessionId, iteration = CurrentIteration, attempt = attemptIndex, referenceSource = Reference.Source, referenceSha256 = Reference.Sha256, throwMode = throwController.Mode.ToString(), outcome = outcome, timestampUtc = DateTime.UtcNow.ToString("O") };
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
    private string Progress() => $"시행 {Mathf.Min(CompletedTrials + 1, repetitionCount)} / {repetitionCount}\n\n";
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
    [Serializable] private class TrialMetadata { public string sessionId, referenceSource, referenceSha256, throwMode, outcome, timestampUtc; public int iteration, attempt; }
}
