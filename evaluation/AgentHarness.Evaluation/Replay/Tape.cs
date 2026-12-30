using AgentHarness.Protocol;
using System.Text.Json;
using AgentHarness.Domain;
using AgentHarness.Evaluation.Runs;

namespace AgentHarness.Evaluation.Replay;

internal record Tape(string Task, int Repeat, string Version, Turn[] Turns, int Format)
{
    internal const int CurrentFormat = 3;

    // Conversation encoding omits provider call IDs. A replay needs those IDs for the next tool result.
    private static readonly JsonSerializerOptions Options = new(Wire.Json)
    {
        TypeInfoResolver = new System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver()
    };

    internal string Encode()
    {
        var json = JsonSerializer.Serialize(this, Options);

        return json;
    }

    internal static Tape Read(string json)
    {
        try
        {
            var tape = JsonSerializer.Deserialize<Tape>(json, Options)
                ?? throw new InvalidDataException("Missing recording.");

            return tape;
        }
        catch (JsonException error)
        {
            throw new InvalidDataException("Invalid recording format.", error);
        }
    }

    /// <summary>Verifies attempt counts and turn boundaries against the original execution.</summary>
    public void Validate(Limits limits, Trial original)
    {
        if (Format != CurrentFormat)
        {
            throw new InvalidDataException("Unsupported recording format.");
        }

        var interrupted = Turns is [.., { Failure: "interrupted" }];

        var expected = original.Metrics.ModelCalls;

        if (Turns == null || Turns.Length != expected || Turns.Length > limits.Turns * (limits.Retries + 2L))
        {
            throw new InvalidDataException("Invalid number of recorded attempts.");
        }

        if (interrupted && original.Stop != nameof(Reason.TimeLimit))
        {
            throw new InvalidDataException("Invalid number of recorded attempts.");
        }

        ValidateAttempts(limits);
    }

    private void ValidateAttempts(Limits limits)
    {
        int turns = 0, retries = 0;

        bool fallback = false;

        for (int i = 0; i < Turns.Length; i++)
        {
            var attempt = Turns[i];

            if (attempt == null || (attempt.Response == null) == (attempt.Failure == null))
            {
                throw new InvalidDataException("Expected one response or failure per attempt.");
            }

            ValidatePayload(attempt);

            if (!fallback && retries == 0 && ++turns > limits.Turns)
            {
                throw new InvalidDataException("Turn limit exceeded.");
            }

            if (attempt.Failure != null)
            {
                retries = ValidateFailure(attempt.Failure, retries, i, Turns.Length, limits.Retries);
            }
            else if (attempt.Response is [.., { Finish: ModelFinish.TextFallback }])
            {
                if (fallback)
                {
                    throw new InvalidDataException("Repeated text fallback in one turn.");
                }

                fallback = true;
            }
            else
            {
                retries = 0;

                fallback = false;
            }
        }
    }

    private static void ValidatePayload(Turn attempt)
    {
        if (attempt.Response != null)
        {
            if (attempt.Usage != null || attempt.Response.Any(InvalidDelta))
            {
                throw new InvalidDataException("Invalid recorded response.");
            }

            if (attempt.Response.SkipLast(1).Any(delta => delta.Finish == ModelFinish.TextFallback))
            {
                throw new InvalidDataException("Unexpected data after a text fallback.");
            }
        }

        if (attempt.Usage is { Input: < 0 } or { Output: < 0 })
        {
            throw new InvalidDataException("Invalid token counts for interrupted model attempt.");
        }
    }

    private static bool InvalidDelta(Delta? delta)
    {
        bool invalid = delta is null or { InputTokens: < 0 } or { OutputTokens: < 0 };

        return invalid;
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
