using TMPro;
using UnityEngine;

public class TelemetryDebugText : MonoBehaviour
{
    [SerializeField]
    private ThrowTelemetryRecorder recorder;

    [SerializeField]
    private TMP_Text debugText;

    [SerializeField]
    private float refreshRate = 10f;

    private float timer;

    private void Awake()
    {
        if (debugText == null)
            debugText = GetComponent<TMP_Text>();
    }

    private void Update()
    {
        if (recorder == null || debugText == null)
            return;

        timer += Time.unscaledDeltaTime;

        if (timer < 1f / refreshRate)
            return;

        timer = 0f;

        UpdateText();
    }

    private void UpdateText()
    {
        if (!recorder.IsRecording)
        {
            debugText.text =
                "<color=#AAAAAA>TELEMETRY</color>\n" +
                "NOT RECORDING";

            return;
        }

        Vector3 p = recorder.CurrentPosition;
        Vector3 v = recorder.CurrentVelocity;
        Vector3 av = recorder.CurrentAngularVelocity;

        debugText.text =
            "<color=#FF5555><b>● REC</b></color>\n" +
            $"Samples : {recorder.SampleCount}\n" +
            $"Tracked : {recorder.CurrentTracked}\n" +
            "\n" +
            $"POS\n" +
            $"{p.x:F3}, {p.y:F3}, {p.z:F3}\n" +
            "\n" +
            $"VEL : {v.magnitude:F2} m/s\n" +
            $"{v.x:F2}, {v.y:F2}, {v.z:F2}\n" +
            "\n" +
            $"ANG VEL : {av.magnitude:F2}\n" +
            "\n" +
            $"Grip    : {recorder.CurrentGrip:F2}\n" +
            $"Trigger : {recorder.CurrentTrigger:F2}\n" +
            $"Grab    : {recorder.CurrentGrabPressed}";
    }
}