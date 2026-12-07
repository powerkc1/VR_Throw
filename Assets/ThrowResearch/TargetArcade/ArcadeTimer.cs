using UnityEngine;
using UnityEngine.Events;

[DisallowMultipleComponent]
public sealed class ArcadeTimer : MonoBehaviour
{
    [SerializeField, Min(0f)] private float durationSeconds = 2f;
    [SerializeField] private UnityEvent onElapsed = new UnityEvent();

    private double deadline;
    public bool IsRunning { get; private set; }

    public void StartTimer()
    {
        if (!isActiveAndEnabled || IsRunning) return;

        deadline = Time.unscaledTimeAsDouble + Mathf.Max(0f, durationSeconds);
        IsRunning = true;
    }

    public void CancelTimer()
    {
        IsRunning = false;
    }

    private void Update()
    {
        if (!IsRunning || Time.unscaledTimeAsDouble < deadline) return;

        IsRunning = false;
        onElapsed.Invoke();
    }

    private void OnDisable() => CancelTimer();
}
