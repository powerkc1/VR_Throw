using UnityEngine;
using UnityEngine.InputSystem;

[DefaultExecutionOrder(-1000)]
public class ThrowInputSource : MonoBehaviour
{
    [Header("Raw Input")]

    [SerializeField]
    private InputActionReference gripValueAction;

    [SerializeField]
    private InputActionReference triggerValueAction;


    public float GripValue { get; private set; }
    public float TriggerValue { get; private set; }


    private void Update() => RefreshValues();

    // Allows release-event sampling even if XRI runs before our Update this frame.
    public void RefreshValues()
    {
        GripValue =
            gripValueAction != null
                ? gripValueAction.action.ReadValue<float>()
                : 0f;

        TriggerValue =
            triggerValueAction != null
                ? triggerValueAction.action.ReadValue<float>()
                : 0f;
    }
}