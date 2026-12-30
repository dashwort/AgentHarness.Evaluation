using AgentHarness.Evaluation.Reporting;
using AgentHarness.Evaluation.Runs;
using Xunit;

namespace AgentHarness.Tests.Evaluation;

public class ComparisonMetricsTests
{
    [Fact]
    public void SeparatesSharedSuccessTimeFromEarlyFailures()
    {
        var before = Report([Row("a", true, 100), Row("b", false, 1)]);

        var after = Report([Row("a", true, 80), Row("b", true, 200)]);

        var all = ComparisonMetrics.Groups(before, after).Single(g => g.Name == "all");

        Assert.Equal(1, all.SharedPasses);

        Assert.Equal(100, all.SharedBaselineMedianMs);

        Assert.Equal(80, all.SharedCandidateMedianMs);
    }

    [Fact]
    public void ReportsMedianWithinPairChangeAndSeparatesRecovery()
    {
        var before = Report([Row("a", true, 10), Row("b", true, 50), Row("c", true, 55), Recovery(false)]);

        var after = Report([Row("a", true, 45), Row("b", true, 52), Row("c", true, 53), Recovery(true)]);

        var groups = ComparisonMetrics.Groups(before, after);

        var shared = groups.Single(g => g.Name == "all");

        Assert.Equal(2, shared.SharedMedianDeltaMs);

        Assert.Equal(1, groups.Single(g => g.Name == "group:recovery").CandidatePassed);

        Assert.Throws<InvalidOperationException>(() => ComparisonMetrics.Groups(before, after with
        {
            Limits = new(Tokens: 163840)
        }));
    }

    [Fact]
    public void OnlyOutcomesAreComparableAcrossPlaybackAndOriginal()
    {
        var original = Report([Row("a", true, 100)]) with
        {
            Configuration = new(false, "provider", "identity", new("recorded"))
        };

        var replay = original with
        {
            ReplayedFrom = "recording"
        };

        var all = ComparisonMetrics.Groups(original, replay).Single(group => group.Name == "all");

        Assert.Equal(1, all.SharedPasses);

        Assert.Null(all.BaselineMedianMs);

        Assert.Null(all.CandidateMedianMs);

        Assert.Null(all.SharedMedianDeltaMs);

        Assert.Null(Assert.Single(Benchmark.Compare(original, replay)).Ms);
    }

    [Fact]
    public void CsvKeepsMultilineFailuresInOneCell()
    {
        var row = Row("a", false, 100) with
        {
            Error = "missing, \"argument\"\nsecond line"
        };

        var csv = ReportRenderer.Csv(Report([row]));

        Assert.Contains("\"missing, \"\"argument\"\"\nsecond line\"", csv);
    }

    private static Trial Recovery(bool passed)
    {
        var trial = Row("fallback", passed, 60) with
        {
            Group = "recovery",
            Area = null
        };

        return trial;
    }

    private static Trial Row(string id, bool passed, double ms)
    {
        var row = new Trial(id, "transfer-dev", 1, id, passed, passed, ms, 0, new(), 0, 0, null, 0, "Completed",
            Area: "coding", Difficulty: "easy");

        return row;
    }

    private static Report Report(Trial[] rows)
    {
        var report = new Report("test", "transfer-dev", "recorded", "test", "1", DateTimeOffset.UtcNow, new(), rows,
            new(true, "scripted", "test", new("recorded")));

        return report;
    }
}
