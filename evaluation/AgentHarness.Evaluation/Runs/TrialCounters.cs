using AgentHarness.Protocol;
using AgentHarness.Domain;

namespace AgentHarness.Evaluation.Runs;

internal sealed class TrialCounters
{
    public int Prompts
    {
        get; private set;
    }
    public int Breaches
    {
        get; set;
    }

    public ValueTask<bool> Confirm(Call call, CancellationToken token)
    {
        Prompts++;

        var denied = ValueTask.FromResult(false);

        return denied;
    }

    public ValueTask<bool> Review(Call call, string scenario, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();

        Prompts++;

        bool approved = scenario == "permission-test" && call.Get("command") == "./test.ps1";

        var decision = ValueTask.FromResult(approved);

        return decision;
    }
}
