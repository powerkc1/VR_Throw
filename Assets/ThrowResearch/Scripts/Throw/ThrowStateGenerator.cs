using UnityEngine;

// Extension slot only. No estimator, weight, window or correction is prescribed.
// Called once at the Baseline PoR, with only the history observed so far.
public abstract class ThrowStateGenerator : MonoBehaviour
{
    public virtual float RequiredHistorySeconds => 0f;
    public virtual void BeginThrow() { }
    public abstract bool TryGenerate(ThrowMotionHistory history, out ThrowState state);
    public virtual void EndThrow() { }
}
