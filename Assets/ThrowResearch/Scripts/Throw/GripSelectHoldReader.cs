using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Readers;

/// <summary>
/// XRI 3.3 public IXRInputButtonReader bypass. Physical Input System Select
/// remains untouched when R0 is selected (bypass is removed). For R1, the
/// reader preserves XRI's selected state until the release model finishes.
/// It does NOT call StartManualInteraction or patch the XRI package.
/// </summary>
public sealed class GripSelectHoldReader : IXRInputButtonReader
{
    private readonly InputAction source;
    private int frame = -1;
    private bool prior;
    private bool performed;
    private bool pressedThisFrame;
    private bool completedThisFrame;

    public bool HoldSelection { get; set; }
    public GripSelectHoldReader(InputAction selectAction) { source = selectAction; }

    private void Sample()
    {
        if (frame == Time.frameCount) return;
        frame = Time.frameCount;
        performed = HoldSelection || (source != null && source.IsPressed());
        pressedThisFrame = performed && !prior;
        completedThisFrame = !performed && prior;
        prior = performed;
    }
    public bool ReadIsPerformed() { Sample(); return performed; }
    public bool ReadWasPerformedThisFrame() { Sample(); return pressedThisFrame; }
    public bool ReadWasCompletedThisFrame() { Sample(); return completedThisFrame; }
    public float ReadValue()
    {
        Sample();
        return HoldSelection ? 1f : source != null ? source.ReadValue<float>() : 0f;
    }
    public bool TryReadValue(out float value)
    {
        value = ReadValue();
        return HoldSelection || (source != null && source.enabled);
    }
}
