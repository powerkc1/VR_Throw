using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;

// Outcome-only calculations. Never supplies data to the replay adapter or physics.
public sealed class TrajectoryScore
{
    public double? Rmse, ImpactError, FlightSeconds;
    public int RmseCount, ImpactCount, FlightCount;
    public string Status = "계산 불가";
}

public sealed class TrajectoryEvaluationResult
{
    public readonly TrajectoryScore Baseline = new(), Proposed = new();
    public double? ReferenceFlightSeconds, CommonEnd, GridEnd;
    public int SampleCount;
    public string Status, Window;
    public bool IsGroupMean, RmseMeansComparable, ImpactMeansComparable;
    public string AggregationDetails;
    public const double Step = 0.02;
    public const string Coordinates = "원본 월드 좌표 직접 비교 · 실행 간 원점/방향 동일성 미확정";
}

public static class TrajectoryEvaluation
{
    public static TrajectoryEvaluationResult Evaluate(BallTrajectoryData reference, BallTrajectoryData baseline,
        BallTrajectoryData proposed, bool verified)
    {
        var result = new TrajectoryEvaluationResult();
        if (!verified || reference == null || (baseline == null && proposed == null))
        {
            result.Status = !verified ? "계산 불가: Reference·Attempt 해시 대응 미확인/불일치" : "계산 불가: 데이터 누락";
            result.Window = "비교 구간 없음";
            return result;
        }
        var r = Completed(reference, out string referenceIssue);
        if (r == null) { result.Status = "계산 불가: Reference " + referenceIssue; result.Window = "비교 구간 없음"; return result; }
        result.ReferenceFlightSeconds = Duration(r);
        var b = Completed(baseline, out string bIssue);
        var p = Completed(proposed, out string pIssue);
        SetImpact(result.Baseline, b, r, bIssue);
        SetImpact(result.Proposed, p, r, pIssue);
        if (b == null && p == null) { result.Status = "계산 불가: 정상 완료 비행 없음"; result.Window = "비교 구간 없음"; return result; }
        double end = Duration(r);
        if (b != null) end = Math.Min(end, Duration(b));
        if (p != null) end = Math.Min(end, Duration(p));
        result.CommonEnd = end;
        // Uniform grid includes t=0. No irregular final sample or extrapolation.
        int intervals = (int)Math.Floor(end / TrajectoryEvaluationResult.Step + 1e-9);
        if (intervals < 2)
        {
            result.Status = "RMSE 계산 불가: 공통 비행 0.04초 미만";
            result.Window = "비교 구간이 너무 짧음 (최소 3표본)";
            return result;
        }
        result.SampleCount = intervals + 1;
        result.GridEnd = intervals * TrajectoryEvaluationResult.Step;
        if (b != null) result.Baseline.Rmse = Rmse(r, b, result.SampleCount);
        if (p != null) result.Proposed.Rmse = Rmse(r, p, result.SampleCount);
        bool both = b != null && p != null;
        result.Status = both ? "정상 완료 · 동일 공통 구간 비교" : "개별 평가 · 미완료/계산 불가 결과와 순위 비교 불가";
        result.Window = $"{(both ? "3개 궤적 공통" : "Reference·정상 결과 개별")} 0–{result.GridEnd:F3}s · {result.SampleCount}표본 · Δt=0.020s"
            + $"\n공통 비행 끝 {end:F6}s" + (end < Duration(r) - 1e-9 ? " · 짧은 비행으로 구간 축소" : "")
            + (end - result.GridEnd > 1e-9 ? " · 마지막 잔여 구간 제외" : "");
        return result;
    }

    // Macro-average: every eligible Attempt contributes one score, irrespective
    // of flight duration or sample count. Never pool positions across attempts.
    public static TrajectoryEvaluationResult EvaluateGroup(IReadOnlyList<EvaluationGroupAttempt> attempts,
        BallTrajectoryData reference,string referenceHash)
    {
        var rows=attempts.Select(a=>(attempt:a,score:Evaluate(reference,a.Baseline,a.Proposed,
            reference!=null && !string.IsNullOrWhiteSpace(referenceHash)
            && string.Equals(referenceHash,a.ReferenceHash?.Trim(),StringComparison.OrdinalIgnoreCase)))).ToArray();
        var result=new TrajectoryEvaluationResult { IsGroupMean=true,
            Status="전체 보기 · Attempt별 오차의 산술평균 (동일 가중치)",
            Window="각 Attempt의 기존 Release 정렬·공통 구간 유지 · Δt=0.020s" };
        double? Average(IEnumerable<double?> values)
        {
            var valid=values.Where(v=>v.HasValue).Select(v=>v.Value).ToArray();
            return valid.Length>0?valid.Average():(double?)null;
        }
        void Set(TrajectoryScore target,bool proposed)
        {
            var scores=rows.Select(r=>proposed?r.score.Proposed:r.score.Baseline).ToArray();
            target.Rmse=Average(scores.Select(s=>s.Rmse)); target.RmseCount=scores.Count(s=>s.Rmse.HasValue);
            target.ImpactError=Average(scores.Select(s=>s.ImpactError)); target.ImpactCount=scores.Count(s=>s.ImpactError.HasValue);
            target.FlightSeconds=Average(scores.Select(s=>s.FlightSeconds)); target.FlightCount=scores.Count(s=>s.FlightSeconds.HasValue);
            target.Status=$"RMSE {target.RmseCount}/{attempts.Count}, Impact {target.ImpactCount}/{attempts.Count}";
        }
        Set(result.Baseline,false); Set(result.Proposed,true);
        result.ReferenceFlightSeconds=rows.Select(r=>r.score.ReferenceFlightSeconds).FirstOrDefault(v=>v.HasValue);
        bool SameSet(bool impact) => rows.Where(r=>(impact?r.score.Baseline.ImpactError:r.score.Baseline.Rmse).HasValue).Select(r=>r.attempt.Folder)
            .SequenceEqual(rows.Where(r=>(impact?r.score.Proposed.ImpactError:r.score.Proposed.Rmse).HasValue).Select(r=>r.attempt.Folder));
        result.RmseMeansComparable=result.Baseline.RmseCount>0 && SameSet(false);
        result.ImpactMeansComparable=result.Baseline.ImpactCount>0 && SameSet(true);
        var detail=new StringBuilder("평균 RMSE = Σ(Attempt RMSE)/유효 Attempt 수 · 전체 점을 합친 RMSE가 아님");
        detail.Append($"\nRMSE 제외 B {attempts.Count-result.Baseline.RmseCount}, P {attempts.Count-result.Proposed.RmseCount}");
        detail.Append($"\nImpact 제외 B {attempts.Count-result.Baseline.ImpactCount}, P {attempts.Count-result.Proposed.ImpactCount}");
        if(!result.RmseMeansComparable || !result.ImpactMeansComparable)
            detail.Append("\n유효 집합 다름/계산 불가 · 해당 평균의 우열 강조 안 함");
        detail.Append("\nAttempt별 구간 길이는 다를 수 있음 · 일부 짧은 비행에만 유리한 해석 주의");
        foreach(var row in rows)
            detail.Append("\n").Append(row.attempt.Label).Append(": ").Append(row.score.Window?.Replace("\n"," · "))
                .Append(" / B ").Append(row.score.Baseline.Status).Append(" / P ").Append(row.score.Proposed.Status);
        result.AggregationDetails=detail.ToString();
        return result;
    }

    private static double Duration(BallFlightSegment flight) => flight.Impact.Value.time - flight.Release.time;

    internal static BallFlightSegment Completed(BallTrajectoryData data, out string issue)
    {
        issue = "데이터 누락";
        if (data == null || data.Samples.Count == 0) return null;
        // Reject malformed event ordering, even for programmatically supplied data.
        double previous = double.NegativeInfinity;
        foreach (var s in data.Samples)
        {
            if (!Finite(s.time) || s.time < previous || !Finite(s.position) || !Finite(s.impactPosition)
                || (s.isHeld && (s.releaseEvent || s.impactEvent)))
            { issue = "잘못된 시간/좌표/이벤트"; return null; }
            previous = s.time;
        }
        BallFlightSegment selected = null;
        int releases = 0, impacts = 0, segmentImpacts = 0;
        foreach (var s in data.Samples) { if (s.releaseEvent) releases++; if (s.impactEvent) impacts++; }
        foreach (var flight in data.Segments)
        {
            if (!flight.Release.releaseEvent) { issue = "release_event 없는 비행"; return null; }
            if (flight.Impact.HasValue) segmentImpacts++;
            if (flight.EndedByRegrab) continue;
            if (!flight.Impact.HasValue) { issue = "미완료: 실제 Impact 없음"; continue; }
            if (selected != null) { issue = "완료 비행 여러 개: 평가 대상 선택 필요"; return null; }
            selected = flight;
        }
        if (releases != data.Segments.Count || impacts != segmentImpacts)
        { issue = "짝이 맞지 않는 Release/Impact 이벤트"; return null; }
        if (selected == null) return null;
        if (Duration(selected) <= 0) { issue = "유효 비행 시간 없음"; return null; }
        // Equal-time identical positions (e.g. collision event rows) are allowed.
        for (int i = 1; i < selected.Samples.Count; i++)
            if (selected.Samples[i].time == selected.Samples[i-1].time && selected.Samples[i].position != selected.Samples[i-1].position)
            { issue = "동일 시각의 상충 위치"; return null; }
        issue = "정상 완료";
        return selected;
    }

    private static void SetImpact(TrajectoryScore score, BallFlightSegment actual, BallFlightSegment reference, string issue)
    {
        score.Status = issue;
        if (actual == null) return;
        score.FlightSeconds = Duration(actual);
        var a = actual.Impact.Value.impactPosition; var r = reference.Impact.Value.impactPosition;
        double dx = (double)a.x - r.x, dz = (double)a.z - r.z;
        score.ImpactError = Math.Sqrt(dx * dx + dz * dz);
    }

    private static double Rmse(BallFlightSegment reference, BallFlightSegment actual, int count)
    {
        double sum = 0; int ri = 0, ai = 0;
        for (int i = 0; i < count; i++)
        {
            double t = i * TrajectoryEvaluationResult.Step;
            var r = Interpolate(reference, t, ref ri); var a = Interpolate(actual, t, ref ai);
            double dx = a.x-r.x, dy = a.y-r.y, dz = a.z-r.z;
            sum += dx*dx + dy*dy + dz*dz;
        }
        return Math.Sqrt(sum / count);
    }

    // Double precision arithmetic over the original float-valued Unity positions.
    private static (double x, double y, double z) Interpolate(BallFlightSegment flight, double elapsed, ref int index)
    {
        var samples = flight.Samples;
        while (index + 1 < samples.Count && samples[index+1].time - flight.Release.time <= elapsed) index++;
        var a = samples[index];
        if (index + 1 == samples.Count) return (a.position.x, a.position.y, a.position.z);
        var b = samples[index+1];
        double u = (elapsed - (a.time - flight.Release.time)) / (b.time - a.time);
        return (a.position.x + ((double)b.position.x-a.position.x)*u,
            a.position.y + ((double)b.position.y-a.position.y)*u, a.position.z + ((double)b.position.z-a.position.z)*u);
    }
    private static bool Finite(double n) => !double.IsNaN(n) && !double.IsInfinity(n);
    private static bool Finite(Vector3 v) => Finite(v.x) && Finite(v.y) && Finite(v.z);
}
