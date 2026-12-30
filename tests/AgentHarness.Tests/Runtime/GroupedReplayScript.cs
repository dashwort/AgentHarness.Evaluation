using System.Runtime.CompilerServices;
using AgentHarness.Domain;
using AgentHarness.Ports.Outbound;

namespace AgentHarness.Tests.Runtime;

internal sealed class GroupedReplayScript(bool textTools = false, bool fallback = false) : IModelProvider
{
    private int _attempt;

    public Capabilities Capabilities { get; } = new("grouped");

    public async IAsyncEnumerable<Delta> StreamAsync(ModelInput input, [EnumeratorCancellation] CancellationToken token)
    {
        await Task.Yield();

        token.ThrowIfCancellationRequested();

        _attempt++;

        if (fallback && _attempt == 1)
        {
            yield return new(InputTokens: 100, OutputTokens: 2)
            {
                Finish = ModelFinish.TextFallback
            };

            yield break;
        }

        if (_attempt == (fallback ? 2 : 1))
        {
            if (textTools)
            {
                yield return new("""{"name":"read_file","arguments":{"path":"service.txt"}}""")
                {
                    TextTools = !fallback
                };

                yield break;
            }

            yield return new(Call: new("read_file", """{"path":"active.txt"}""")
            {
                ProviderCallId = "test-first-call"
            }, ReasoningSummary: "private detail");

            yield return new(Call: new("read_file", """{"path":"teams.txt"}"""));

            yield break;
        }

        yield return new(textTools ? "4281" : "Sam");
    }
}
