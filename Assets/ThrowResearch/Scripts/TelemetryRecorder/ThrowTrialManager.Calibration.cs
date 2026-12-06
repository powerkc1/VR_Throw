using System;
using System.Collections;
using System.IO;
using UnityEngine;

public partial class ThrowTrialManager
{
    [Header("Session calibration and reference launch")]
    [SerializeField] private bool calibrateBeforeScenario = true;
    [Tooltip("Initial test-throw target in world coordinates. Replaced by the generated CSV impact point before the scenario.")]
    [SerializeField] private Vector3 calibrationTarget = new Vector3(-1.359f, 0f, -8.39984f);
    [Tooltip("Initial reference linear velocity in WORLD m/s, equivalent to the Generator velocity setting.")]
    [SerializeField] private Vector3 referenceLaunchVelocity = new Vector3(0f, 3f, -8f);
    [Tooltip("Initial reference angular velocity in WORLD rad/s.")]
    [SerializeField] private Vector3 referenceLaunchAngularVelocity;
    [SerializeField, Min(0.1f)] private float referenceFlightTimeout = 10f;
    private bool calibrationPending, referenceGenerating;
    private int calibrationAttemptIndex;
    private ThrowCalibrationSample calibrationSample;
    private string referenceFolder;
    private double referenceStarted;
    private Vector3 appliedReferenceVelocity, appliedReferenceAngularVelocity, sessionTarget;
    public bool IsCalibrating => calibrationPending;
    public ThrowCalibrationSample CalibrationSample => calibrationSample;
    public const string CalibrationGrabInstruction = "테스트 투척\n공을 잡고 A 버튼을 눌러주세요.\n타겟을 향해 머리 위로 던져주세요.";
    public const string CalibrationThrowInstruction = "테스트 녹화 중\n타겟을 향해 머리 위로 던져주세요.";
    public const string ReferenceInstruction = "테스트 투척 완료\n기준 궤적을 생성하고 있습니다.\n잠시 기다려주세요.";
    private const string AutoCalibrationGrabInstruction = "테스트 투척\n공을 잡아주세요.\n타겟을 향해 머리 위로 던져주세요.";
    private string CurrentGrabInstruction => calibrationPending
        ? (UsesSupportPushScenario ? AutoCalibrationGrabInstruction : CalibrationGrabInstruction)
        : GrabInstruction;

    private void ValidateCalibration()
    {
        if (!calibrationPending) return;
        if (throwController.BaselineAlgorithmBehaviour is not IThrowAlgorithm || controllerRecorder.ControllerTransform == null ||
            !FiniteCalibration(calibrationTarget) || !FiniteCalibration(referenceLaunchVelocity) ||
            !FiniteCalibration(referenceLaunchAngularVelocity) || !ValidDuration(referenceFlightTimeout))
            throw new ArgumentException("Invalid calibration algorithm, target, launch vector or timeout.");
        // Fix these conditions for this session, just like the ordered algorithm plan.
        appliedReferenceVelocity = referenceLaunchVelocity;
        appliedReferenceAngularVelocity = referenceLaunchAngularVelocity;
        sessionTarget = calibrationTarget;
    }

    private void EnsureSessionOutput()
    {
        if (sessionOutputFolder != null) return;
        sessionOutputFolder = ThrowCsvStorage.CreateSessionFolder(sessionStartedAt, validationOutputRoot, sessionUid);
        sessionId = Path.GetFileName(sessionOutputFolder);
        if (UsesExternalScenario) scenarioExperiment.Snapshot(sessionOutputFolder);
        ThrowCsvStorage.WriteNew(Path.Combine(sessionOutputFolder, "scenario.json"),
            JsonUtility.ToJson(new SessionScenario { manualAlgorithmSelection = IsManualSession, totalRepetitions = TotalRepetitions, blocks = sessionPlan }, true));
    }

    private void LateUpdate() => ObserveCalibrationController();

    private void ObserveCalibrationController()
    {
        if (calibrationPending && !resetting && ball != null && ball.IsHeld && calibrationSample != null)
            calibrationSample.Observe(controllerRecorder.ControllerTransform.position, Time.realtimeSinceStartupAsDouble);
    }

    private void SaveCalibrationMetadata(string outcome)
    {
        ThrowCsvStorage.WriteNew(Path.Combine(currentOutputFolder, "calibration_metadata.json"),
            JsonUtility.ToJson(new CalibrationMetadata { outcome = outcome, sample = calibrationSample, target = sessionTarget, initialCalibrationTarget = sessionTarget,
                launchVelocity = appliedReferenceVelocity, launchAngularVelocity = appliedReferenceAngularVelocity }, true));
    }

    private IEnumerator GenerateSessionReference()
    {
        referenceGenerating = true;
        resetting = true;
        SetStage(ThrowTrialStage.GeneratingReference, ReferenceInstruction, Color.white);
        throwController.SetExperimentInteractionEnabled(false);
        throwController.ResetManagedThrow();
        yield return null;
        if (UsesExternalScenario)
        {
            // Calibration still captures the user's peak/release start anchor.
            // The external block owns its GT-derived reference instead of the
            // legacy single reference launch.
            referenceGenerating = false;
            calibrationPending = false;
            resetting = false;
            BeginCooldown("기준 궤적 생성 완료");
            yield break;
        }
        try
        {
            if (calibrationSample == null || !calibrationSample.released)
                throw new InvalidOperationException("Calibration requires a controller release sample.");
            ball.UnlockWaitingBall();
            var rb = ball.Rigidbody;
            rb.isKinematic = false;
            rb.useGravity = true;
            rb.position = calibrationSample.referenceStartPosition;
            rb.rotation = Quaternion.identity;
            ball.transform.SetPositionAndRotation(rb.position, rb.rotation);
            rb.linearVelocity = appliedReferenceVelocity;
            rb.angularVelocity = appliedReferenceAngularVelocity;
            Physics.SyncTransforms();
            rb.WakeUp();
            referenceFolder = Path.Combine(sessionOutputFolder, "Reference");
            string id = sessionId + "_generated_reference";
            ballRecorder.BeginReferenceTrial(id, referenceFolder);
            ballRecorder.RecordExternalRelease();
            referenceStarted = Time.realtimeSinceStartupAsDouble;
            resetting = false;
        }
        catch (Exception error)
        {
            if (ballRecorder.IsRecording) ballRecorder.EndTrial();
            referenceGenerating = false; resetting = false; ball.Rigidbody.isKinematic = true; Fail(error);
        }
    }

    private void UpdateReferenceGeneration()
    {
        if (resetting) return;
        try
        {
            if (ballRecorder.IsRecording)
            {
                if (Time.realtimeSinceStartupAsDouble - referenceStarted < referenceFlightTimeout) return;
                ballRecorder.EndTrial();
                throw new InvalidOperationException("Generated reference timed out without a Floor impact. Partial CSV preserved; check launch vector.");
            }
            string path = ballRecorder.LastSavedPath;
            Reference = CaptureReferenceTrajectory.Parse(File.ReadAllText(path), path);
            ThrowCsvStorage.WriteNew(Path.Combine(referenceFolder, "reference_metadata.json"),
                JsonUtility.ToJson(new CalibrationMetadata { outcome = "impact", sample = calibrationSample, target = Reference.ImpactPosition, initialCalibrationTarget = sessionTarget,
                    launchVelocity = appliedReferenceVelocity, launchAngularVelocity = appliedReferenceAngularVelocity }, true));
            referenceDisplay.Show(Reference);
            referenceGenerating = false;
            calibrationPending = false;
            BeginCooldown("기준 궤적 생성 완료");
        }
        catch (Exception error)
        {
            referenceGenerating = false;
            ball.Rigidbody.isKinematic = true;
            Fail(error);
        }
    }

    private static bool FiniteCalibration(Vector3 value) => float.IsFinite(value.x) && float.IsFinite(value.y) && float.IsFinite(value.z);
    [Serializable] private class CalibrationMetadata
    {
        public string outcome;
        public ThrowCalibrationSample sample;
        public Vector3 target, initialCalibrationTarget, launchVelocity, launchAngularVelocity;
    }
}
