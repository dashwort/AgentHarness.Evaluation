using System.Text.Json.Serialization;
using AgentHarness.Core.Domain;

namespace AgentHarness.Evaluation.Replay;

internal record Turn(string InputHash, Delta? Response,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Failure = null);
