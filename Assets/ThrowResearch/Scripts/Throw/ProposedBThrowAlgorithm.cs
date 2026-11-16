using System;
using UnityEngine;

// B fixes PoR to the same policy instance used by Baseline. State generation
// is deliberately unimplemented: an empty slot delegates the Live throw to XRI.
public sealed class ProposedBThrowAlgorithm : MonoBehaviour, IThrowAlgorithm, IThrowHistoryRequirement
{
    [SerializeField] private XriBaselineThrowAlgorithm baselinePolicy;
    [SerializeField] private ThrowStateGenerator stateGenerator;
    public XriBaselineThrowAlgorithm BaselinePolicy => baselinePolicy;
    public bool HasStateGenerator => stateGenerator != null;
    public float RequiredHistorySeconds => stateGenerator != null ? stateGenerator.RequiredHistorySeconds : 0f;

    public void Configure(XriBaselineThrowAlgorithm policy) => baselinePolicy = policy;
    public void BeginThrow()
    {
        if (baselinePolicy == null) throw new InvalidOperationException("B의 Baseline PoR 판단을 연결해 주세요.");
        baselinePolicy.BeginThrow();
        stateGenerator?.BeginThrow();
    }
    public bool TryDecide(ThrowMotionHistory history, out ThrowDecision decision)
    {
        if (!baselinePolicy.TryDecide(history, out decision)) return false;
        if (stateGenerator == null) return true;
        decision = stateGenerator.TryGenerate(history, out ThrowState state)
            ? ThrowDecision.Override(state) : ThrowDecision.Cancel();
        return true;
    }
    public void EndThrow()
    {
        baselinePolicy?.EndThrow();
        stateGenerator?.EndThrow();
    }
}
