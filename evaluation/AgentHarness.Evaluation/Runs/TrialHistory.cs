using System.Text.Json;
using AgentHarness.Core.Application;
using AgentHarness.Core.Domain;

namespace AgentHarness.Evaluation.Runs;

internal static class TrialHistory
{
    internal static (int Discovery, int Invalid) Count(State state)
    {
        int discovery = 0;

        int invalid = 0;

        for (int index = 0; index + 1 < state.History.Length; index += 2)
        {
            var call = JsonSerializer.Deserialize<Call>(state.History[index].Text, Wire.Json);

            if (call == null)
            {
                continue;
            }

            if (call.Name == BuiltinToolNames.SearchTools)
            {
                discovery++;
            }

            string result = state.History[index + 1].Text;

            if (Invalid(result))
            {
                invalid++;
            }
        }

        var counts = (discovery, invalid);

        return counts;
    }

    private static bool Invalid(string result)
    {
        string[] errors = ["Tool unavailable.", "Tool is unavailable or disabled.", "Malformed arguments.", "Expected JSON object arguments."];

        bool invalid = errors.Any(error => result.Contains(error, StringComparison.Ordinal));

        return invalid;
    }
}
