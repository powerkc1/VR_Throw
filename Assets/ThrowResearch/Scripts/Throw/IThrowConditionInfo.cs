/// <summary>Optional runtime research metadata for a selectable 2x2 throw.</summary>
public interface IThrowConditionInfo
{
    string ConditionName { get; }
    bool FollowThroughEnabled { get; }
    bool PostCorrectionConfiguredForCondition { get; }
    string LastVelocityInfo { get; }
}
