namespace AgentHarness.Evaluation.Reporting;

/// <summary>Provides difference for the agent runtime.</summary>
public record Difference(string Id, int Repeat, bool Was, bool Now, double? Ms, string? Failure);
