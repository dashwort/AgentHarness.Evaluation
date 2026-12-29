using System.Runtime.CompilerServices;
using AgentHarness.Core.Domain;
using AgentHarness.Core.Ports.Outbound;

namespace AgentHarness.Tests.Runtime;

sealed class InterruptedReplayScript(params Exception[] errors) : IModelProvider
{
    int _position;
    public Capabilities Capabilities => new("offline", InputPerMillion: 1, OutputPerMillion: 2);

    public async IAsyncEnumerable<Delta> StreamAsync(ModelInput input, [EnumeratorCancellation] CancellationToken token)
    {
        await Task.Yield();

        var attempt = _position++;

        if (attempt < errors.Length)
        {
            if (attempt > 0)
            {
                yield return new("unfinished", new(BuiltinToolNames.WriteFile, """{"path":"lost","content":"partial"}"""));
            }

            throw errors[attempt];
        }

        if (attempt == errors.Length)
        {
            yield return new(Call: new(BuiltinToolNames.ReadFile, """{"path":"service.txt"}"""));

            yield break;
        }

        yield return new("4281");
    }
}
