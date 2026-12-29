using AgentHarness.Core.Domain;
using AgentHarness.Evaluation.Runs;

namespace AgentHarness.Evaluation.Replay;

internal record Tape(string Task, int Repeat, string Version, Turn[] Turns)
{
    // A turn may contain several failed attempts followed by one complete reply.
    /// <summary>Performs validate.</summary>
    public void Validate(Limits limits, Trial original)
    {
        // Cancellation exits the runner before it commits the current call to metrics.
        var interrupted = Turns is [.., { Failure: "interrupted" }];

        var expected = original.Metrics.ModelCalls + (interrupted ? 1 : 0);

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
