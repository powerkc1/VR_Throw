public enum ThrowExecutionType
{
    XriNative,
    OverrideState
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