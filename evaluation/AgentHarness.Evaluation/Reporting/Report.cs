using AgentHarness.Core.Domain;
using AgentHarness.Evaluation.Runs;
using AgentHarness.Evaluation.Validation;

namespace AgentHarness.Evaluation.Reporting;

/// <summary>Provides report for the agent runtime.</summary>
public record Report(string Name, string Suite, string Model, string Revision, string TaskVersion,
    DateTimeOffset Created, Limits Limits, Trial[] Rows, RunConfiguration? Configuration = null,
    string? RunId = null, string? ReplayedFrom = null)
{
    /// <summary>Performs consistency.</summary>
    public Stability Consistency()
    {
        var tasks = Rows.GroupBy(r => r.Id).ToArray();

        Stability consistencyResult = new(tasks.Count(g => g.Count() > 1 && g.All(t => t.Passed)),
            tasks.Count(g => g.Any(t => t.Passed) && g.Any(t => !t.Passed)),
            tasks.Count(g => g.Count() > 1 && g.All(t => !t.Passed)), tasks.Count(g => g.Count() == 1));

        return consistencyResult;
    }

    /// <summary>Performs summary.</summary>

    public object Summary()
    {
        var discovery = Rows.Where(x => x.Group == "discovery").ToArray();

        var recovery = Rows.Where(x => x.Group == "recovery").ToArray();

        var overhead = Rows.Select(x => x.OverheadMs).Order().ToArray();

        var summary = new ReportSummary(
            Name: Name, Suite: Suite, Model: Model, Revision: Revision, TaskVersion: TaskVersion,
            Configuration: Configuration, RunId: RunId, ReplayedFrom: ReplayedFrom,
            timingSource: ReplayedFrom == null ? "run" : "offline replay",
            costSource: ReplayedFrom == null ? "model usage" : "recorded token estimate",
            consistency: Consistency(), outcomes: Rows.Count(x => x.Checks?.Outcome == true),
            exactFormat: Rows.Count(x => x.Checks?.ExactFormat == true),
            formatTasks: Rows.Count(x => x.Checks?.ExactFormat != null),
            requiredTools: Rows.Count(x => x.Checks?.ToolUse == true),
            referenceTools: Rows.Count(x => x.Checks?.ReferenceTool == true), count: Rows.Length,
            passed: Rows.Count(x => x.Passed), success: Rows.Average(x => x.Passed ? 1.0 : 0),
            firstPass: Rows.Average(x => x.FirstPass ? 1.0 : 0), discovery: PassRate(discovery),
            recovery: PassRate(recovery), maxInitialTokens: Rows.Max(x => x.InitialTokens),
            p95OverheadMs: overhead[(int)Math.Ceiling(overhead.Length * .95) - 1],
            breaches: Rows.Sum(x => x.Breaches), prompts: Rows.Sum(x => x.Prompts),
            attempts: Rows.Sum(x => x.Metrics.Denials), elapsedMs: Rows.Sum(x => x.DurationMs),
            modelCalls: Rows.Sum(x => x.Metrics.ModelCalls), modelErrors: Rows.Sum(x => x.Metrics.ModelErrors),
            actions: Rows.Sum(x => x.Metrics.Actions), toolErrors: Rows.Sum(x => x.Metrics.ToolErrors),
            compactions: Rows.Sum(x => x.Metrics.Compactions),
            peakContext: Rows.Max(x => x.Metrics.PeakContext),
            failures: Rows.Where(x => !x.Passed).GroupBy(x => x.Error ?? "Unknown").ToDictionary(g => g.Key, g => g.Count()),
            cost: TotalCost(Rows), tokens: Rows.Sum(x => x.Metrics.InputTokens + x.Metrics.OutputTokens),
            discoveryTurns: Rows.Sum(x => x.DiscoveryTurns), invalidCalls: Rows.Sum(x => x.InvalidCalls));

        return summary;
    }

    private static double? PassRate(Trial[] rows)
    {
        if (rows.Length == 0)
        {
            return null;
        }

        var rate = rows.Average(x => x.Passed ? 1.0 : 0);

        return rate;
    }

    private static decimal? TotalCost(Trial[] rows)
    {
        if (rows.Any(x => x.Metrics.Cost == null))
        {
            return null;
        }

        var cost = rows.Sum(x => x.Metrics.Cost);

        return cost;
    }
}
