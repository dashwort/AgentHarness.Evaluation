using System.Net;
using System.Text.Json;
using AgentHarness.Adapters.Models;
using AgentHarness.Core.Domain;
using AgentHarness.Core.Ports.Outbound;

namespace AgentHarness.Tests.Models;

internal sealed class RecordedResponses(IEnumerable<Delta> entries) : HttpMessageHandler
{
    private readonly Queue<Delta> _items = new(entries);

    internal static IModelProvider From(IEnumerable<Delta> entries)
    {
        var http = new HttpClient(new RecordedResponses(entries));

        var caps = new Capabilities("recorded", Structured: false, InputPerMillion: 0, OutputPerMillion: 0, Window: 8192);

        var transport = new HttpModel(http, caps, new Uri("http://localhost:11434"), true);

        return transport;
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var next = _items.Dequeue();

        var message = MessageBody(next);

        var json = JsonSerializer.Serialize(new
        {
            message,
            done = true,
            prompt_eval_count = next.InputTokens,
            eval_count = next.OutputTokens
        }, new JsonSerializerOptions
        {
            DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
        });

        var response = new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json)
        };

        var result = Task.FromResult(response);

        return result;
    }

    private static object MessageBody(Delta entry)
    {
        var body = new Dictionary<string, object>();

        if (entry.Call == null)
        {
            body["content"] = entry.Text;

            return body;
        }

        var function = new
        {
            name = entry.Call.Name,
            arguments = JsonSerializer.Deserialize<JsonElement>(entry.Call.Arguments)
        };

        body["tool_calls"] = new[]
        {
            new
            {
                function
            }
        };

        return body;
    }
}
