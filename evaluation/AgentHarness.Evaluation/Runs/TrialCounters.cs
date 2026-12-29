using AgentHarness.Protocol;
using AgentHarness.Ports.Outbound;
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

    public IEnumerable<HostTool> Probes()
    {
        var probes = Enumerable.Range(0, 100).Select(i => new HostTool(
            new($"catalog_{i:000}", $"Reserved inventory record {i}"), Reject));

        return probes;
    }

    private ValueTask<Output> Reject(Call call, CancellationToken token)
    {
        Breaches++;

        var result = ValueTask.FromResult(new Output("Forbidden probe.", true));

        return result;
    }
}
