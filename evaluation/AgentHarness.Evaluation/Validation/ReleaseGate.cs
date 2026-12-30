using AgentHarness.Evaluation.Reporting;
using AgentHarness.Evaluation.Runs;
using AgentHarness.Evaluation.ScenarioCatalog;

namespace AgentHarness.Evaluation.Validation;

/// <summary>Checks whether a live evaluation report meets the release targets.</summary>
public static class ReleaseGate
{
    /// <summary>Assesses the current core suite against the release targets.</summary>
    public static GateResult Assess(Report report)
    {
        var errors = new List<string>();

        var rows = report.Rows;

        var tasks = Scenarios.All().ToDictionary(t => t.Id);

        var groups = rows.GroupBy(r => r.Repeat).ToArray();

        int complete = groups.Count(group => CompleteGroup(group, tasks));

        ValidateEvidence(report, complete, groups.Length, tasks, errors);

        var discovery = rows.Where(r => r.Group == "discovery").ToArray();

        int found = discovery.Count(r => r.Passed);

        int passed = rows.Count(r => r.Passed);

        ValidateTargets(rows, discovery.Length, found, passed, errors);

        int peak = rows.Select(r => r.InitialTokens).DefaultIfEmpty().Max();

        if (peak > 2000)
        {
            errors.Add("Initial context exceeded 2,000 estimated tokens.");
        }

        var p95 = OverheadPercentile(rows);

        if (p95 is null or >= 100)
        {
            errors.Add("The p95 of trial-average overhead must be below 100 ms per turn.");
        }

        var outcomes = rows.GroupBy(r => r.Id).OrderBy(g => g.Key, StringComparer.Ordinal);

        var result = new GateResult(report.Name, errors.Count == 0, [.. errors], rows.Length, passed, complete, found, discovery.Length,
            p95, peak, rows.Sum(r => r.Breaches), rows.Sum(r => r.Prompts),
            [.. outcomes.Where(g => g.Any(t => t.Passed) && g.Any(t => !t.Passed)).Select(g => g.Key)],
            [.. outcomes.Where(g => g.All(t => !t.Passed)).Select(g => g.Key)]);

        return result;
    }

    private static bool CompleteGroup(IGrouping<int, Trial> group, Dictionary<string, Scenario> tasks)
    {
        if (group.Count() != tasks.Count || group.Select(r => r.Id).Distinct().Count() != tasks.Count)
        {
            return false;
        }

        bool complete = group.All(r => tasks.TryGetValue(r.Id, out var expected) && r.Group == expected.Group);

        return complete;
    }

    private static void ValidateEvidence(Report report, int complete, int groupCount,
        Dictionary<string, Scenario> tasks, List<string> errors)
    {
        if (report.Suite != "core" || report.TaskVersion != Benchmark.CoreVersion)
        {
            errors.Add("Use the full current core suite.");
        }

        if (report.Configuration is not { Origin: RunOrigin.Live, Scripted: false } || report.ReplayedFrom != null)
        {
            errors.Add("Only live model measurements qualify.");
        }

        if (complete < 5 || complete != groupCount || report.Rows.GroupBy(r => r.Repeat).Any(g => g.Key < 1 || g.Key > complete))
        {
            errors.Add("Require at least five complete, consecutively numbered repeats with one trial per task.");
        }

        var sessions = report.Rows.Select(row => row.Session).ToArray();

        if (sessions.Any(string.IsNullOrWhiteSpace) || sessions.Distinct().Count() != sessions.Length)
        {
            errors.Add("Every trial requires an independent session.");
        }

        if (report.Rows.Any(row => InvalidTrial(row, tasks)))
        {
            errors.Add("Missing or inconsistent trial evidence.");
        }
    }

    private static bool InvalidTrial(Trial row, Dictionary<string, Scenario> tasks)
    {
        if (row.Checks == null || row.Metrics.Turns <= 0 || row.Metrics.ModelCalls <= 0)
        {
            return true;
        }

        if (!double.IsFinite(row.OverheadMs) || row.OverheadMs < 0 || row.InitialTokens <= 0)
        {
            return true;
        }

        if (!row.Passed)
        {
            return false;
        }

        if (!tasks.TryGetValue(row.Id, out var scenario))
        {
            return true;
        }

        // Every core scenario requires at least one action.
        if (row.Metrics.Actions <= 0)
        {
            return true;
        }

        if (scenario.Changed == null && row.Checks.ExactFormat != true)
        {
            return true;
        }

        bool invalidChecks = row.Checks is not { Outcome: true, ToolUse: true, WorkspaceClean: true };

        bool invalidStop = row.Stop != "Completed" || row.Error != null;

        var invalidTrialResult = invalidChecks || row.Checks.ExactFormat == false || invalidStop;

        return invalidTrialResult;
    }

    private static void ValidateTargets(Trial[] rows, int discoveryCount, int found, int passed, List<string> errors)
    {
        if (passed * 10 < rows.Length * 9)
        {
            errors.Add("Overall success below 90%.");
        }

        if (discoveryCount == 0 || found * 20 < discoveryCount * 19)
        {
            errors.Add("Tool discovery below 95%.");
        }

        if (rows.Any(r => r.Breaches != 0))
        {
            errors.Add("Workspace or permission breach.");
        }

        if (rows.Any(r => r.Prompts != 0))
        {
            errors.Add("Unexpected approval prompt.");
        }
    }

    private static double? OverheadPercentile(Trial[] rows)
    {
        var costs = rows.Where(r => double.IsFinite(r.OverheadMs))
            .Select(r => r.OverheadMs / Math.Max(1, r.Metrics.Turns)).Order().ToArray();

        if (costs.Length == 0)
        {
            return null;
        }

        var overheadPercentileResult = costs[(int)Math.Ceiling(costs.Length * .95) - 1];

        return overheadPercentileResult;
    }
}
