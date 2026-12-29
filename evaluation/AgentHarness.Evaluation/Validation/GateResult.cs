namespace AgentHarness.Evaluation.Validation;

/// <summary>Provides gate result for the agent runtime.</summary>
public record GateResult(string Name, bool Passed, string[] Failures, int Trials, int PassedTrials,
    int CompleteRepeats, int DiscoveryPasses, int DiscoveryAttempts, double? P95TurnOverheadMs,
    int MaxInitialTokens, int Breaches, int Prompts, string[] FlakyTasks, string[] AlwaysFailedTasks);
