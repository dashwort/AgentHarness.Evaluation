using AgentHarness.Domain;
using AgentHarness.Protocol;
using System.Collections.Immutable;

namespace AgentHarness.Evaluation.Evidence;

internal sealed record ObservedAction(Call Call, ToolResultCode Code, string Result)
{
    internal int Position
    {
        get; init;
    }

    internal bool Success => Code == ToolResultCode.Success;

    internal bool StaleEdit
    {
        get; init;
    }

    internal ImmutableArray<SearchMatch> Matches
    {
        get; init;
    } = [];

    internal ImmutableArray<string> Discoveries
    {
        get; init;
    } = [];

    internal static IEnumerable<ObservedAction> Read(State state)
    {
        for (int index = 0; index < state.Evidence.Length; index++)
        {
            var item = state.Evidence[index];

            if (item.Invocation is not Call call || item.Tool != call.Name || !call.Valid())
            {
                continue;
            }

            yield return new(call, item.Result, item.ResultText)
            {
                Position = index,
                StaleEdit = item.StaleEdit,
                Matches = item.Matches,
                Discoveries = item.Discoveries
            };
        }
    }
}
