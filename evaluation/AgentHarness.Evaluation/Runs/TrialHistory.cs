using AgentHarness.Domain;

namespace AgentHarness.Evaluation.Runs;

internal static class TrialHistory
{
    internal static (int Discovery, int Invalid) Count(State state)
    {
        int discovery = 0;

        int invalid = 0;

        foreach (var receipt in state.Evidence)
        {
            if (receipt.Tool == BuiltinToolNames.SearchTools)
            {
                discovery++;
            }

            if (receipt.Result == ToolResultCode.InvalidArguments)
            {
                invalid++;
            }
        }

        var counts = (discovery, invalid);

        return counts;
    }
}
