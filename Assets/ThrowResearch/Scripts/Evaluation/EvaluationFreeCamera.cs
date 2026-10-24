using UnityEngine;
using UnityEngine.InputSystem;

// Observation only: never moves the physics world or supplies algorithm inputs.
[DefaultExecutionOrder(100)]
[RequireComponent(typeof(Camera))]
public sealed class EvaluationFreeCamera : MonoBehaviour
{
    public float moveSpeed = 3;
    public float fastMultiplier = 3;
    public float mouseSensitivity = 0.12f;
    public bool HasNavigated { get; private set; }
    private EvaluationGameView ui;
    private Camera targetCamera;
    private bool navigating;
    private CursorLockMode previousLock;
    private bool previousVisible;

    public void Initialize(EvaluationGameView gameView) { ui = gameView; targetCamera = GetComponent<Camera>(); }
    public void RequestFraming() { HasNavigated = false; ReleaseCursor(); }
    private void LateUpdate()
    {
        var mouse = Mouse.current; var keyboard = Keyboard.current;
        if (mouse != null && mouse.rightButton.wasPressedThisFrame && ui != null && ui.PathFieldFocused
            && !ui.BlocksPointer(mouse.position.ReadValue())) ui.ReleasePathFocus();
        if (targetCamera == null || mouse == null || !Application.isFocused || keyboard?.escapeKey.wasPressedThisFrame == true
            || ui != null && ui.PathFieldFocused)
        { ReleaseCursor(); return; }
        if (!navigating && mouse.rightButton.wasPressedThisFrame && targetCamera.pixelRect.Contains(mouse.position.ReadValue())
            && (ui == null || !ui.BlocksPointer(mouse.position.ReadValue())))
        {
            navigating = true; previousLock = Cursor.lockState; previousVisible = Cursor.visible;
            Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false;
            // No jump from the initial framing; subsequent mouse changes use its heading.
        }
        if (!navigating) return;
        if (!mouse.rightButton.isPressed) { ReleaseCursor(); return; }
        Vector3 move = Vector3.zero;
        if (keyboard != null)
        {
            move.x = (keyboard.dKey.isPressed ? 1 : 0) - (keyboard.aKey.isPressed ? 1 : 0);
            move.z = (keyboard.wKey.isPressed ? 1 : 0) - (keyboard.sKey.isPressed ? 1 : 0);
            move.y = (keyboard.eKey.isPressed ? 1 : 0) - (keyboard.qKey.isPressed ? 1 : 0);
        }
        Navigate(mouse.delta.ReadValue(), move, keyboard?.leftShiftKey.isPressed == true || keyboard?.rightShiftKey.isPressed == true, Time.unscaledDeltaTime);
    }

    // Deterministic navigation seam also exercised by Editor checks.
    public void Navigate(Vector2 lookDelta, Vector3 localMove, bool fast, float deltaTime)
    {
        if (ui != null && ui.PathFieldFocused || !float.IsFinite(deltaTime) || deltaTime < 0) return;
        if (targetCamera == null) targetCamera = GetComponent<Camera>();
        HasNavigated = true;
        targetCamera.orthographic = false;
        Vector3 euler = transform.rotation.eulerAngles;
        float pitch = Mathf.DeltaAngle(0, euler.x);
        transform.rotation = Quaternion.Euler(Mathf.Clamp(pitch - lookDelta.y * mouseSensitivity, -89, 89), euler.y + lookDelta.x * mouseSensitivity, 0);
        Vector3 motion = transform.right * localMove.x + transform.forward * localMove.z + Vector3.up * localMove.y;
        transform.position += Vector3.ClampMagnitude(motion, 1) * moveSpeed * (fast ? fastMultiplier : 1) * deltaTime;
        targetCamera.farClipPlane = Mathf.Max(1000, targetCamera.farClipPlane);
    }
    private void ReleaseCursor()
    {
        if (!navigating) return;
        navigating = false; Cursor.lockState = previousLock; Cursor.visible = previousVisible;
    }
    private void OnApplicationFocus(bool focused) { if (!focused) ReleaseCursor(); }
    private void OnDisable() { ReleaseCursor(); }
}
