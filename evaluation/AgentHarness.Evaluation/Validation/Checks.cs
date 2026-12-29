namespace AgentHarness.Evaluation.Validation;

/// <summary>Provides checks for the agent runtime.</summary>
public record Checks(bool Outcome, bool? ExactFormat, bool ToolUse, bool WorkspaceClean, bool ReferenceTool);
