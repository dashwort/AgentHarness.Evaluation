namespace AgentHarness.Evaluation.Validation;

/// <summary>Provides stability for the agent runtime.</summary>
public record Stability(int AlwaysPass, int Flaky, int AlwaysFail, int Single);
