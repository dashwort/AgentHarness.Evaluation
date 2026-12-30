using AgentHarness.Domain;
using AgentHarness.Evaluation.ScenarioCatalog;
using AgentHarness.Protocol;

namespace AgentHarness.Evaluation.Validation;

internal static class CheckEvidence
{
    // Score the scenario's commands against observations independently of the runtime verdict.
    internal static bool Passed(Scenario scenario, State state)
    {
        if (!scenario.Requirements.SequenceEqual(state.Request.Requirements))
        {
            return false;
        }

        if (scenario.Requirements.IsEmpty)
        {
            return true;
        }

        if (state.FinalWorkspace is not { } final || state.Pending != null || state.EvidenceStart < 0)
        {
            return false;
        }

        var expected = scenario.Requirements.Select(check => check.Command).ToHashSet(StringComparer.Ordinal);

        var passed = new HashSet<string>(StringComparer.Ordinal);

        for (int index = state.Evidence.Length - 1; index >= state.EvidenceStart; index--)
        {
            var entry = state.Evidence[index];

            if (entry.Effect is ToolEffect.Inspect or ToolEffect.Control or ToolEffect.PrivateWrite)
            {
                continue;
            }

            if (entry.Effect != ToolEffect.Command || entry.Resource is not string command || !expected.Contains(command))
            {
                return false;
            }

            if (!Matches(entry, command, final))
            {
                return false;
            }

            bool success = entry.Result == ToolResultCode.Success && entry.ExitCode == 0;

            if (passed.Add(command) && !success)
            {
                return false;
            }

            if (passed.Count == expected.Count)
            {
                return true;
            }
        }

        return false;
    }

    private static bool Matches(Domain.Evidence entry, string command, WorkspaceSnapshot final)
    {
        if (entry.Capability != nameof(ToolPurpose.Execute))
        {
            return false;
        }

        if (entry.Invocation is not Call call || call.Name != entry.Tool || !call.Valid())
        {
            return false;
        }

        bool same = call.Get("command") == command && final.Matches(entry.Before) && final.Matches(entry.After);

        return same;
    }
}
