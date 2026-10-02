public interface IGrabPolicy
{
    bool ShouldGrab(ThrowInputSource input);

    void NotifyGrabStarted();

    void NotifyGrabEnded();
}