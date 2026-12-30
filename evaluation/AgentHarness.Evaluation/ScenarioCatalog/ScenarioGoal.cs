using AgentHarness.Domain;

namespace AgentHarness.Evaluation.ScenarioCatalog;

/// <summary>Expected facts and required input order, independent of the example model script.</summary>
public sealed record ScenarioGoal(string Answer, string[] Inputs, string ReferenceTool = BuiltinToolNames.ReadFile,
    int? Offset = null, int? Limit = null, string? MissingPath = null, string? StaleOld = null, string? StaleNew = null);
