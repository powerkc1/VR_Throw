// Optional, algorithm-neutral failure details for runners and UI.
public interface IThrowAlgorithmDiagnostics
{
    string LastFailureReason { get; }
}
