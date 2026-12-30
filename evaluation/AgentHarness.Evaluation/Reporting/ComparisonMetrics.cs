using AgentHarness.Evaluation.Runs;

namespace AgentHarness.Evaluation.Reporting;

/// <summary>Summarizes matched trial results by area and difficulty.</summary>
public static class ComparisonMetrics
{
    /// <summary>Checks whether the reports describe equivalent provider and budget settings.</summary>
    public static bool SameSettings(Report baseline, Report candidate)
    {
        var settings = baseline.Configuration;

        if (!ComparableTiming(baseline, candidate))
        {
            settings = settings with
            {
                Origin = candidate.Configuration.Origin
            };
        }

        bool same = settings == candidate.Configuration && baseline.Limits == candidate.Limits && baseline.Model == candidate.Model;

        return same;
    }

    internal static bool ComparableTiming(Report baseline, Report candidate)
    {
        bool comparable = (baseline.ReplayedFrom == null) == (candidate.ReplayedFrom == null);

        return comparable;
    }

    /// <summary>Returns overall and grouped measurements for matching reports.</summary>
    public static ComparisonGroup[] Groups(Report baseline, Report candidate)
    {
        if (!SameSettings(baseline, candidate))
        {
            throw new InvalidOperationException("Match provider settings, model and limits before comparing performance.");
        }

        _ = Benchmark.Compare(baseline, candidate);

        var after = candidate.Rows.ToDictionary(r => (r.Id, r.Repeat));

        var pairs = baseline.Rows.Select(r => (Before: r, After: after[(r.Id, r.Repeat)])).ToArray();

        var groups = new List<ComparisonGroup> { Summarize("all", pairs) };

        foreach (var group in pairs.GroupBy(p => p.Before.Group))
        {
            groups.Add(Summarize("group:" + group.Key, group.ToArray()));
        }

        foreach (var group in pairs.Where(p => p.Before.Area != null).GroupBy(p => p.Before.Area))
        {
            groups.Add(Summarize("area:" + group.Key, group.ToArray()));
        }

        foreach (var group in pairs.Where(p => p.Before.Difficulty != null).GroupBy(p => p.Before.Difficulty))
        {
            groups.Add(Summarize("difficulty:" + group.Key, group.ToArray()));
        }

        ComparisonGroup[] result = [.. groups];

        if (!ComparableTiming(baseline, candidate))
        {
            result = [.. groups.Select(WithoutTiming)];
        }

        return result;
    }

    private static ComparisonGroup WithoutTiming(ComparisonGroup group)
    {
        var results = group with
        {
            BaselineMedianMs = null,
            CandidateMedianMs = null,
            SharedBaselineMedianMs = null,
            SharedCandidateMedianMs = null,
            SharedMedianDeltaMs = null
        };

        return results;
    }

    private static ComparisonGroup Summarize(string name, (Trial Before, Trial After)[] pairs)
    {
        var shared = pairs.Where(p => p.Before.Passed && p.After.Passed).ToArray();

        var result = new ComparisonGroup(name, pairs.Length, pairs.Count(p => p.Before.Passed),
            pairs.Count(p => p.After.Passed), shared.Length, Median(pairs.Select(p => p.Before.DurationMs)),
            Median(pairs.Select(p => p.After.DurationMs)), Median(shared.Select(p => p.Before.DurationMs)),
            Median(shared.Select(p => p.After.DurationMs)), pairs.Sum(p => p.Before.Metrics.ModelCalls),
            pairs.Sum(p => p.After.Metrics.ModelCalls),
            Median(shared.Select(p => p.After.DurationMs - p.Before.DurationMs)),
            pairs.Count(p => p.Before.Passed && !p.After.Passed), pairs.Count(p => !p.Before.Passed && p.After.Passed),
            pairs.Sum(p => p.Before.Metrics.Actions), pairs.Sum(p => p.After.Metrics.Actions));

        return result;
    }

    private static double? Median(IEnumerable<double> values)
    {
        double[] sorted = values.Order().ToArray();

        if (sorted.Length == 0)
        {
            return null;
        }

        int middle = sorted.Length / 2;

        double median = sorted[middle];

        if (sorted.Length % 2 == 0)
        {
            median = (sorted[middle - 1] + sorted[middle]) / 2;
        }

        return median;
    }
}
