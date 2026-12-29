using System.Text.Json;
using AgentHarness.Domain;
using AgentHarness.Protocol;

namespace AgentHarness.Evaluation.Evidence;

internal sealed record ObservedAction(Call Call, ToolResultCode Code, string Result)
{
    internal bool Success => Code == ToolResultCode.Success;

    internal static IEnumerable<ObservedAction> Read(State state)
    {
        for (int i = 0; i + 1 < state.History.Length; i += 2)
        {
            var request = state.History[i];

            var observation = state.History[i + 1];

            if (request.Role != "assistant" || observation.Role != "user" || observation.Receipt == null)
            {
                continue;
            }

            var call = JsonSerializer.Deserialize<Call>(request.Text, Wire.Json);

            if (call == null || !call.Valid() || observation.Receipt.Name != call.Name)
            {
                continue;
            }

            bool success = observation.Receipt.Code == ToolResultCode.Success;

            string result = observation.Text;

            string prefix = call.Name + " ok: ";

            if (success && result.StartsWith(prefix, StringComparison.Ordinal))
            {
                result = result[prefix.Length..];
            }

            yield return new(call, observation.Receipt.Code, result);
        }
    }

}
