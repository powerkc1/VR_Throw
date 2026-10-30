using System;
using UnityEngine;
using UnityEngine.InputSystem;

public class ThrowTrialManager : MonoBehaviour
{
    [Header("Recorders")]
    [SerializeField]
    private ThrowTelemetryRecorder controllerRecorder;

    [SerializeField]
    private BallTelemetryRecorder ballRecorder;


    [Header("Mode tagging (optional)")]
    [SerializeField] private ThrowController throwController;

    private InputAction recordAction;

    private bool trialActive;
    private int trialIndex;


    public bool TrialActive =>
        trialActive;


    private void Awake()
    {
        recordAction =
            new InputAction(
                "StartThrowTrial",
                InputActionType.Button,
                "<XRController>{RightHand}/primaryButton"
            );
    }


    private void OnEnable()
    {
        recordAction.performed +=
            OnRecordButton;

        recordAction.Enable();
    }


    private void OnDisable()
    {
        recordAction.performed -=
            OnRecordButton;

        recordAction.Disable();
    }


    private void OnRecordButton(
        InputAction.CallbackContext context)
    {
        if (!trialActive)
        {
            StartTrial();
        }
        else
        {
            // 두 번째 A 버튼은 수동 종료
            StopTrial();
        }
    }


    private void StartTrial()
    {
        trialIndex++;

        string trialId =
            $"{DateTime.Now:yyyyMMdd_HHmmss_fff}" +
            $"_trial_{trialIndex:D3}" +
            (throwController != null ? "_" + throwController.ConditionCode : "");


        trialActive = true;


        if (controllerRecorder != null)
        {
            controllerRecorder.BeginTrial(
                trialId
            );
        }


        if (ballRecorder != null)
        {
            ballRecorder.BeginTrial(
                trialId
            );
        }


        Debug.Log(
            $"[Trial] START | {trialId}"
        );
    }


    public void NotifyBallImpact()
    {
        if (!trialActive)
            return;

        Debug.Log(
            "[Trial] Ball Impact → Trial END"
        );

        StopTrial();
    }


    private void StopTrial()
    {
        if (!trialActive)
            return;

        trialActive = false;


        if (controllerRecorder != null)
        {
            controllerRecorder.EndTrial();
        }


        if (ballRecorder != null)
        {
            ballRecorder.EndTrial();
        }


        Debug.Log("[Trial] END");
    }
}