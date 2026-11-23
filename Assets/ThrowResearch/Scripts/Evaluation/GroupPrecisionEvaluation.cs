using System;
using System.Collections.Generic;
using System.Linq;

public sealed class ImpactDispersion
{
    public double? RmsRadius;
    public double MeanX, MeanZ;
    public int Total;
    public readonly List<string> Included = new(), Excluded = new();
    public int Count => Included.Count;
    public string Status;
}

public sealed class GroupPrecisionResult
{
    public ImpactDispersion Baseline, Proposed;
    public bool Comparable => Baseline.RmsRadius.HasValue && Proposed.RmsRadius.HasValue
        && new HashSet<string>(Baseline.Included).SetEquals(Proposed.Included);
    public const string Definition = "Precision: 평균 착지점 기준 XZ 거리 RMS · 분모 N · 작을수록 일관됨";
}

// Descriptive dispersion of this supplied group, not a test of statistical
// superiority or proof that experimental repeatability conditions were controlled.
public static class GroupPrecisionEvaluation
{
    public const string DisabledReason = "Precision 계산 중지 · Attempt별 Reference 조건이 다름";
    public static GroupPrecisionResult Disabled() => new GroupPrecisionResult {
        Baseline = new ImpactDispersion { Status = DisabledReason },
        Proposed = new ImpactDispersion { Status = DisabledReason }
    };

    public static GroupPrecisionResult Calculate(IReadOnlyList<EvaluationGroupAttempt> attempts,string referenceHash,bool ready)
        => new GroupPrecisionResult { Baseline=Calculate(attempts,referenceHash,ready,false), Proposed=Calculate(attempts,referenceHash,ready,true) };

    private static ImpactDispersion Calculate(IReadOnlyList<EvaluationGroupAttempt> attempts,string hash,bool ready,bool proposed)
    {
        var result=new ImpactDispersion { Total=attempts.Count };
        var points=new List<(double x,double z)>();
        foreach(var attempt in attempts)
        {
            string reason=null;
            if(!ready || string.IsNullOrWhiteSpace(hash)) reason="Reference 미검증";
            else if(!string.Equals(hash,attempt.ReferenceHash?.Trim(),StringComparison.OrdinalIgnoreCase)) reason="Reference 해시 미확인/불일치";
            BallFlightSegment flight=null;
            if(reason==null) flight=TrajectoryEvaluation.Completed(proposed?attempt.Proposed:attempt.Baseline,out reason);
            if(flight==null) { result.Excluded.Add(attempt.Label+": "+reason); continue; }
            var p=flight.Impact.Value.impactPosition;
            points.Add((p.x,p.z)); result.Included.Add(attempt.Folder);
        }
        if(points.Count<2) { result.Status="N/A · 유효 Impact 최소 2개 필요"; return result; }
        result.MeanX=points.Average(p=>p.x); result.MeanZ=points.Average(p=>p.z);
        double squared=0;
        foreach(var p in points)
        { double dx=p.x-result.MeanX,dz=p.z-result.MeanZ; squared+=dx*dx+dz*dz; }
        result.RmsRadius=Math.Sqrt(squared/points.Count);
        result.Status=$"묶음 기술통계 · 유효 {result.Count}/{result.Total}, 제외 {result.Excluded.Count}";
        return result;
    }
}
