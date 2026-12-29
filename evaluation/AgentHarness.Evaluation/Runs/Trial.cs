using AgentHarness.Core.Domain;
using AgentHarness.Evaluation.Validation;

namespace AgentHarness.Evaluation.Runs;

/// <summary>Provides trial for the agent runtime.</summary>
public record Trial(string Id, string Group, int Repeat, string Session, bool Passed, bool FirstPass,
    double DurationMs, double OverheadMs, Metrics Metrics, int Breaches, int Prompts, string? Error,
    int InitialTokens, string? Stop, Checks? Checks = null, string? Area = null, string? Difficulty = null,
    int DiscoveryTurns = 0, int InvalidCalls = 0);
