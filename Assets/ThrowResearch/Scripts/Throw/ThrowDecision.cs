public enum ThrowExecutionType
{
    XriNative = 0,
    OverrideState = 1,
    Cancel = 2,
    XriNativeAtPose = 3
}


public struct ThrowDecision
{
    public ThrowExecutionType executionType;

    public ThrowState state;


    public static ThrowDecision XriNative()
    {
        return new ThrowDecision
        {
            executionType =
                ThrowExecutionType.XriNative
        };
    }


    public static ThrowDecision XriNativeAtPose(UnityEngine.Vector3 position, UnityEngine.Quaternion rotation)
    {
        return new ThrowDecision
        {
            executionType = ThrowExecutionType.XriNativeAtPose,
            state = new ThrowState(position, rotation, UnityEngine.Vector3.zero, UnityEngine.Vector3.zero)
        };
    }

    public static ThrowDecision Cancel()
    {
        return new ThrowDecision { executionType = ThrowExecutionType.Cancel };
    }

    public static ThrowDecision Override(
        ThrowState state)
    {
        return new ThrowDecision
        {
            executionType =
                ThrowExecutionType.OverrideState,

            state =
                state
        };
    }
}