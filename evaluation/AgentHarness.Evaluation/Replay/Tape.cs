using AgentHarness.Protocol;
using System.Text.Json;
using AgentHarness.Domain;
using AgentHarness.Evaluation.Runs;

namespace AgentHarness.Evaluation.Replay;

internal record Tape(string Task, int Repeat, string Version, Turn[] Turns, int Format)
{
    internal const int CurrentFormat = 2;

    internal static Tape Read(string json)
    {
        try
        {
            var tape = JsonSerializer.Deserialize<Tape>(json, Wire.Json)
                ?? throw new InvalidDataException("Missing recording.");

            return tape;
        }
        catch (JsonException error)
        {
            throw new InvalidDataException("Invalid recording format.", error);
        }
    }

    // A turn may contain several failed attempts followed by one complete reply.
    /// <summary>Performs validate.</summary>
    public void Validate(Limits limits, Trial original)
    {
        if (Format != CurrentFormat)
        {
            throw new InvalidDataException("Unsupported recording format.");
        }

        var interrupted = Turns is [.., { Failure: "interrupted" }];

        var expected = original.Metrics.ModelCalls;

        if (Turns == null || Turns.Length != expected || Turns.Length > limits.Turns * (limits.Retries + 1))
        {
            throw new InvalidDataException("Invalid number of recorded attempts.");
        }

        if (interrupted && original.Stop != nameof(Reason.TimeLimit))
        {
            throw new InvalidDataException("Invalid number of recorded attempts.");
        }

        int turns = 0, retries = 0;

        for (int i = 0; i < Turns.Length; i++)
        {
            var attempt = Turns[i];

            if (attempt == null || (attempt.Response == null) == (attempt.Failure == null))
            {
                throw new InvalidDataException("Expected one response or failure per attempt.");
            }

            ValidatePayload(attempt);

            if (retries == 0 && ++turns > limits.Turns)
            {
                throw new InvalidDataException("Turn limit exceeded.");
            }

            if (attempt.Failure == null)
            {
                retries = 0;

                continue;
            }

            retries = ValidateFailure(attempt.Failure, retries, i, Turns.Length, limits.Retries);
        }
    }

    private static void ValidatePayload(Turn attempt)
    {
        if (attempt.Response != null)
        {
            if (attempt.Usage != null || attempt.Response.Any(delta => delta == null))
            {
                throw new InvalidDataException("Invalid recorded response.");
            }
        }

        if (attempt.Usage is { Input: < 0 } or { Output: < 0 })
        {
            throw new InvalidDataException("Invalid token counts for interrupted model attempt.");
        }
    }

    private static int ValidateFailure(string failure, int retries, int index, int count, int limit)
    {
        if (failure is "http" or "io" or "timeout")
        {
            retries++;

            if (retries > limit && index != count - 1)
            {
                throw new InvalidDataException("Retry limit exceeded.");
            }

            return retries;
        }

        if (failure is not ("error" or "interrupted") || index != count - 1)
        {
            throw new InvalidDataException("Invalid recorded failure.");
        }

        return retries;
    }
}
