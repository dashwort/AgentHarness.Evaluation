using AgentHarness.Composition;
using AgentHarness.Domain;
using AgentHarness.Ports.Outbound;

namespace AgentHarness.Evaluation.Runs;

internal sealed class LiveTransport(ProviderConnection connection, HttpClient http, Capabilities capabilities, bool think)
    : IModelProvider
{
    private readonly IModelProvider _model = connection.Connect(http, capabilities, think);

    public string Identity => _model.Identity;

    public Capabilities Capabilities => _model.Capabilities;

    internal string Name => _model.GetType().Name;

    public IAsyncEnumerable<Delta> StreamAsync(ModelInput input, CancellationToken token)
    {
        var stream = _model.StreamAsync(input, token);

        return stream;
    }
}
