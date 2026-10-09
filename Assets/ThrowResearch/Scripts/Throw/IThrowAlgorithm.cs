public interface IThrowAlgorithm
{
    void BeginThrow();


    /// <summary>
    /// false:
    /// 아직 공을 놓지 않는다.
    ///
    /// true:
    /// 지금 실제 투척을 실행한다.
    /// </summary>
    bool TryDecide(
        ThrowMotionHistory history,
        out ThrowDecision decision);


    void EndThrow();
}