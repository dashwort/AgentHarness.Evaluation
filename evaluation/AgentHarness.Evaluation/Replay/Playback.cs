using System.Runtime.CompilerServices;
using AgentHarness.Domain;
using AgentHarness.Ports.Outbound;

namespace AgentHarness.Evaluation.Replay;

internal sealed class Playback(Tape tape, Capabilities capabilities, string workspace) : IModelProvider
{
    int _position;
    /// <summary>Gets capabilities.</summary>
    public Capabilities Capabilities => capabilities;
    /// <summary>Gets diverged.</summary>
    public bool Diverged
    {
        get; private set;
    }
    /// <summary>Gets complete.</summary>
    public bool Complete => !Diverged && _position == tape.Turns.Length;

    /// <summary>Performs stream asynchronously.</summary>

    public async IAsyncEnumerable<Delta> StreamAsync(ModelInput input, [EnumeratorCancellation] CancellationToken token)
    {
        token.ThrowIfCancellationRequested();

        await Task.CompletedTask;

        if (_position >= tape.Turns.Length || Recording.Hash(input, workspace) != tape.Turns[_position].InputHash)
        {
            Diverged = true;

            throw new InvalidOperationException("Replay input diverged.");
        }

        var attempt = tape.Turns[_position++];

        if (attempt.Response != null)
        {
            foreach (var delta in attempt.Response)
            {
                token.ThrowIfCancellationRequested();

                yield return delta;
            }
        }
        else
        {
            if (attempt.Usage != null)
            {
                yield return new Delta(InputTokens: attempt.Usage.Input, OutputTokens: attempt.Usage.Output);
            }

            throw attempt.Failure switch
            {
                "http" => new HttpRequestException(),
                "io" => new IOException(),
                "timeout" => new TimeoutException(),
                "interrupted" => new OperationCanceledException(),
                _ => new InvalidDataException()
            };
        }
    }
}
