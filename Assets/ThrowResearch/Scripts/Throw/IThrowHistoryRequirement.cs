/// <summary>Optional minimum history buffer duration requested by the active algorithm.</summary>
public interface IThrowHistoryRequirement
{
    float RequiredHistorySeconds { get; }
}
