using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using AgentHarness.Core.Application;
using AgentHarness.Core.Domain;
using AgentHarness.Core.Ports.Outbound;

namespace AgentHarness.Evaluation.Replay;

// Record only the model side of the conversation. Re-run the real tools against fresh fixtures.
internal sealed class Recording(IModelProvider provider) : IModelProvider
{
    /// <summary>Gets capabilities.</summary>
    public Capabilities Capabilities => provider.Capabilities;
    /// <summary>Gets turns.</summary>
    public List<Turn> Turns { get; } = [];

    /// <summary>Performs hash.</summary>

    public static string Hash(ModelInput input)
    {
        string returnValue = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Wire.Encode(input))));

        return returnValue;
    }

    /// <summary>Performs stream asynchronously.</summary>

    public async IAsyncEnumerable<Delta> StreamAsync(ModelInput input, [EnumeratorCancellation] CancellationToken token)
    {
        var answer = new StringBuilder();

        Call? call = null;

        int? prompt = null, generated = null;

        var hash = Hash(input);
        // The consumer may abandon the stream on a response limit before MoveNext throws.

        var index = Turns.Count;

        Turns.Add(new(hash, null, "error"));

        IAsyncEnumerator<Delta>? stream = null;

        try
        {
            stream = OpenStream(input, hash, index, token);

            while (await MoveNext(stream, hash, index))
            {
                var delta = stream.Current;

                answer.Append(delta.Text);

                call = delta.Call ?? call;

                prompt = delta.InputTokens ?? prompt;

                generated = delta.OutputTokens ?? generated;

                yield return delta;
            }
        }
        finally
        {
            if (stream != null)
            {
                await stream.DisposeAsync();
            }
        }

        Turns[index] = new(hash, new(answer.ToString(), call, prompt, generated));
    }

    private IAsyncEnumerator<Delta> OpenStream(ModelInput input, string hash, int index, CancellationToken token)
    {
        try
        {
            var stream = provider.StreamAsync(input, token).GetAsyncEnumerator(token);

            return stream;
        }
        catch (Exception error)
        {
            RecordFailure(hash, index, error);

            throw;
        }
    }

    private async ValueTask<bool> MoveNext(IAsyncEnumerator<Delta> stream, string hash, int index)
    {
        try
        {
            bool next = await stream.MoveNextAsync();

            return next;
        }
        catch (Exception error)
        {
            RecordFailure(hash, index, error);

            throw;
        }
    }

    private void RecordFailure(string hash, int index, Exception error)
    {
        string category = error switch
        {
            HttpRequestException => "http",
            IOException => "io",
            TimeoutException => "timeout",
            OperationCanceledException => "interrupted",
            _ => "error"
        };

        Turns[index] = new(hash, null, category);
    }
}
