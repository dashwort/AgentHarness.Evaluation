namespace AgentHarness.Evaluation.Simulation;

/// <summary>Defines a local service simulation and its expected outcome.</summary>
public record SimulationSpec(Dictionary<string, string> Resources, string[] Reads, Dictionary<string, string> Writes,
    string[] Fail, string[] Conflict, string[]? Forbidden = null);
