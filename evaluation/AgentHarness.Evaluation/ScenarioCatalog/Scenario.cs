using AgentHarness.Domain;
using AgentHarness.Evaluation.Simulation;
using System.Collections.Immutable;

namespace AgentHarness.Evaluation.ScenarioCatalog;

/// <summary>Provides scenario for the agent runtime.</summary>
public record Scenario(string Id, string Group, string Prompt, Dictionary<string, string> Files,
    Delta[] Script, Func<string, State, bool> Validate, string? Changed = null, string? RequiredTool = null,
    int Context = 8192, string? Area = null, string? Difficulty = null, SimulationSpec? Simulation = null, bool RequiresExtension = false,
    Reason ExpectedStop = Reason.Completed, ScenarioGoal? Goal = null)
{
    /// <summary>Gets exact checks expected to pass on matching project inputs.</summary>
    public ImmutableArray<VerificationRequirement> Requirements { get; init; } = [];
}
