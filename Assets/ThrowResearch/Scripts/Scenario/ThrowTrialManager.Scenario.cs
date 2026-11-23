using System;
using UnityEngine;
using UnityEngine.InputSystem;

// Optional external scenario integration. Existing Inspector-only sessions keep
// the original lifecycle when this component reference is unassigned.
public partial class ThrowTrialManager
{
    [Header("External scenario")]
    [SerializeField] private ScenarioExperiment scenarioExperiment;
    private bool UsesExternalScenario => scenarioExperiment != null && scenarioExperiment.isActiveAndEnabled;
    internal bool IsFixedStudy => UsesExternalScenario && scenarioExperiment.UsesFixedStudy;
    private InputAction studyContinueAction;
    private const string StudyPauseInstruction = "기록을 작성해 주세요.\n담당자가 다음 투척을 시작합니다.";
    private const string StudyCompletedInstruction = "모든 투척이 완료되었습니다.\n기록을 작성해 주세요.";
    private string CurrentFlightInstruction => UsesExternalScenario && !calibrationPending &&
        scenarioExperiment.Config.blocks[CurrentBlockIndex].task == "wall"
            ? IsFixedStudy ? "공이 닿기를 기다리는 중입니다." : "Waiting for target or floor impact." : FlightInstruction;

    private void PrepareScenarioReference()
    {
        if (!UsesExternalScenario || calibrationPending) return;
        EnsureSessionOutput();
        Vector3 forward = Vector3.ProjectOnPlane(referenceLaunchVelocity, Vector3.up).normalized;
        Vector3 start = calibrationSample != null && calibrationSample.released
            ? calibrationSample.referenceStartPosition : initialBallPose.position;
        Reference = scenarioExperiment.Prepare(CurrentBlockIndex, areaCenterPosition, forward, start,
            ball, referenceDisplay, sessionOutputFolder, Reference);
    }

    private string ScenarioLabel()
    {
        if (!UsesExternalScenario || calibrationPending || scenarioExperiment.Config?.blocks == null ||
            CurrentBlockIndex >= scenarioExperiment.Config.blocks.Length) return "";
        var b = scenarioExperiment.Config.blocks[CurrentBlockIndex];
        if (b.IsStudy)
        {
            int totalConditions = scenarioExperiment.Config.blocks[^1].conditionIndex;
            string phase = b.phase == "practice" ? "테스트 투척" : "실험";
            return $"투척 {b.conditionIndex} / {totalConditions}\n{phase}\n";
        }
        return $"{b.distanceM:0}m {b.task.ToUpperInvariant()} | {b.algorithmId}\n";
    }

    private bool PauseBetweenStudyConditions()
    {
        if (!IsFixedStudy || CompletedInBlock < CurrentBlockRepetitions || CurrentBlockIndex + 1 >= BlockCount)
            return false;
        var blocks = scenarioExperiment.Config.blocks;
        if (blocks[CurrentBlockIndex].conditionIndex == blocks[CurrentBlockIndex + 1].conditionIndex) return false;

        throwController.SetExperimentInteractionEnabled(false);
        ball.Rigidbody.isKinematic = true;
        scenarioExperiment.HideTarget();
        referenceDisplay.Hide();
        SetStage(ThrowTrialStage.WaitingForStudyContinuation, StudyPauseInstruction, Color.white);
        return true;
    }

    private void OnStudyContinue(InputAction.CallbackContext _) => ResumeStudyCondition();

    [ContextMenu("Resume Study After Survey")]
    public void ResumeStudyCondition()
    {
        if (Stage != ThrowTrialStage.WaitingForStudyContinuation || resetting || trialActive) return;
        StartCoroutine(PrepareIteration());
    }
}
