namespace AgentHarness.Evaluation.Reporting;

/// <summary>Reports paired performance and success for a group of trials.</summary>
public record ComparisonGroup(string Name, int Total, int BaselinePassed, int CandidatePassed, int SharedPasses,
    double? BaselineMedianMs, double? CandidateMedianMs, double? SharedBaselineMedianMs, double? SharedCandidateMedianMs,
    int BaselineCalls, int CandidateCalls, double? SharedMedianDeltaMs = null, int Regressions = 0,
    int Gains = 0, int BaselineActions = 0, int CandidateActions = 0);
