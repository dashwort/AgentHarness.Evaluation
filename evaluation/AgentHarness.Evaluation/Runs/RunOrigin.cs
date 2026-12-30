namespace AgentHarness.Evaluation.Runs;

/// <summary>Describes how model responses were obtained.</summary>
public enum RunOrigin
{
    /// <summary>Legacy report without an explicit origin.</summary>
    Unknown,
    /// <summary>Caller-supplied model or HTTP transport.</summary>
    Custom,
    /// <summary>Declared reference script.</summary>
    Script,
    /// <summary>Previously recorded responses.</summary>
    Replay,
    /// <summary>Recognised connection constructed by the evaluation host.</summary>
    Live
}
