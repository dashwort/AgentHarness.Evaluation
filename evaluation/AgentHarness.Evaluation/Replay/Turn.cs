using AgentHarness.Domain;

namespace AgentHarness.Evaluation.Replay;

internal sealed record Turn(string InputHash, Delta[]? Response, string? Failure = null, FailedUsage? Usage = null);
