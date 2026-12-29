using AgentHarness.Domain;

namespace AgentHarness.Evaluation.Runs;

internal static class TrialHistory
{
    internal static (int Discovery, int Invalid) Count(State state)
    {
        int discovery = 0;

        int invalid = 0;

        foreach (var message in state.History)
        {
            if (message.Role != "user" || message.Receipt is not { } receipt)
            {
                continue;
            }

            if (receipt.Name == BuiltinToolNames.SearchTools)
            {
                discovery++;
            }

            if (receipt.Code == ToolResultCode.InvalidArguments)
            {
                invalid++;
            }
        }

        var counts = (discovery, invalid);

        return counts;
    }
}
