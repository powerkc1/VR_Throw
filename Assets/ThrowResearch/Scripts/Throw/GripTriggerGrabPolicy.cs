using UnityEngine;

public class GripTriggerGrabPolicy :
    MonoBehaviour,
    IGrabPolicy
{
    [Header("Grab")]

    [Range(0f, 1f)]
    [SerializeField]
    private float gripGrabThreshold = 0.6f;

    [Range(0f, 1f)]
    [SerializeField]
    private float triggerGrabThreshold = 0.6f;


    [Header("Re-arm")]

    [Range(0f, 1f)]
    [SerializeField]
    private float gripResetThreshold = 0.2f;

    [Range(0f, 1f)]
    [SerializeField]
    private float triggerResetThreshold = 0.2f;


    private bool waitingForReset;


    public bool ShouldGrab(ThrowInputSource input)
    {
        if (input == null)
            return false;


        // 한 번 던진 뒤 손을 충분히 펴야
        // 다시 Grab 가능
        if (waitingForReset)
        {
            if (input.GripValue <= gripResetThreshold &&
                input.TriggerValue <= triggerResetThreshold)
            {
                waitingForReset = false;
            }

            return false;
        }


        return
            input.GripValue >= gripGrabThreshold &&
            input.TriggerValue >= triggerGrabThreshold;
    }


    public void NotifyGrabStarted()
    {
        // 잡은 상태에서는 따로 할 것 없음
    }


    public void NotifyGrabEnded()
    {
        // 던진 직후 바로 재Grab되는 것 방지
        waitingForReset = true;
    }
}