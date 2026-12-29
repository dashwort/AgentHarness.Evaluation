using AgentHarness.Evaluation.Runs;
using AgentHarness.Evaluation.Validation;

namespace AgentHarness.Evaluation.Reporting;

internal sealed record ReportSummary(
    string Name, string Suite, string Model, string Revision, string TaskVersion,
    RunConfiguration? Configuration, string? RunId, string? ReplayedFrom, string timingSource,
    string costSource, Stability consistency, int outcomes, int exactFormat, int formatTasks,
    int requiredTools, int referenceTools, int count, int passed, double success, double firstPass,
    double? discovery, double? recovery, int maxInitialTokens, double p95OverheadMs, int breaches,
    int prompts, int attempts, double elapsedMs, int modelCalls, int modelErrors, int actions, int toolErrors,
    int compactions, int peakContext, Dictionary<string, int> failures, decimal? cost, int tokens,
    int discoveryTurns, int invalidCalls);
