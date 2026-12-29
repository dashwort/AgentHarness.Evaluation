using AgentHarness.Domain;

namespace AgentHarness.Evaluation.Runs;

internal record RunPlan(string Name, string RunId, string Suite, int Repeat, string? Task, Limits Limits,
    RunConfiguration Configuration, string Revision, string Version, string? ReplayedFrom, int TapeFormat);
