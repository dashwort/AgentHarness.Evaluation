using System.Runtime.CompilerServices;
using AgentHarness.Core.Domain;
using AgentHarness.Core.Ports.Outbound;

namespace AgentHarness.Tests.Evaluation;

sealed class EvalResumeOffline(string identity, CancellationTokenSource? interrupt = null) : IModelProvider
{
    public Capabilities Capabilities => new("offline");
    public string Identity => identity;
    public int Calls;

    public async IAsyncEnumerable<Delta> StreamAsync(ModelInput input, [EnumeratorCancellation] CancellationToken token)
    {
        await Task.Yield();

        if (++Calls == 2)
        {
            interrupt?.Cancel();
        }

        token.ThrowIfCancellationRequested();

        yield return new("unknown");
    }
}
