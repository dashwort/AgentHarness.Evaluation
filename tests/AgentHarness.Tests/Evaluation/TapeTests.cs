using AgentHarness.Domain;
using AgentHarness.Evaluation.Replay;
using AgentHarness.Evaluation.Runs;
using Xunit;

namespace AgentHarness.Tests.Evaluation;

public sealed class TapeTests
{
    private static readonly Turn Fallback = new("1", [new Delta(InputTokens: 100, OutputTokens: 4)
    {
        Finish = ModelFinish.TextFallback
    }]);

    private static readonly Turn Answer = new("2", [new("answer")]);

    [Fact]
    public void RejectsOldInputHashesBeforeAttemptingReplay()
    {
        var tape = new Tape("sample", 1, "1", [Answer], 3);

        var trial = new Trial("sample", "core", 1, "sample-1", true, false, 10, 5,
            new(Turns: 1, ModelCalls: 1), 0, 0, null, 100, "Completed");

        Assert.Throws<InvalidDataException>(() => tape.Validate(new(), trial));
    }

    [Fact]
    public void OneFallbackAndOneRetryFitInOneTurn()
    {
        var retry = new Turn("1", null, "http");

        Check([retry, Fallback, Answer], 1);

        Check([Fallback, retry, Answer], 1);

        Check([Fallback, Answer], 0);
    }

    [Fact]
    public void FallbackCannotResetRetryOrTurnLimits()
    {
        var retry = new Turn("1", null, "http");

        Assert.Throws<InvalidDataException>(() => Check([retry, Fallback, retry, Answer], 1));

        Assert.Throws<InvalidDataException>(() => Check([Fallback, Fallback, Answer], 2));

        Assert.Throws<InvalidDataException>(() => Check([Answer, Answer], 2));
    }

    [Fact]
    public async Task PreserveMissingUsageWithoutPromotingAnEstimateToAReportedCount()
    {
        var recording = new Recording(new Runtime.InterruptedReplayScript(), "root");

        recording.Turns.Add(new("1", null, "http"));

        await recording.ObserveAsync(new("id", "usage")
        {
            Metrics = new(InputTokens: 500, OutputTokens: 5),
            ReportedOutput = 5
        }, default);

        Assert.Equal(5, recording.Turns[0].Usage!.Output);

        int? input = recording.Turns[0].Usage!.Input;

        Assert.Null(input);
    }

    [Fact]
    public void OnlyGeneratedWorkspaceInCommandHelpIsPortable()
    {
        var a = Input("first");

        var b = Input("second");

        Assert.Equal(Recording.Hash(a, "first"), Recording.Hash(b, "second"));

        var different = b with
        {
            Messages = [new("user", "Read second")]
        };

        Assert.NotEqual(Recording.Hash(a, "first"), Recording.Hash(different, "second"));
    }

    [Fact]
    public async Task PlaybackRejectsChangedPromptsBeforeEmittingResponses()
    {
        string hash = Recording.Hash(Input("first"), "first");

        var tape = new Tape("sample", 1, "1", [new(hash, [new("answer")])], Tape.CurrentFormat);

        var replay = new Playback(tape, new("test"), "second");

        var changed = Input("second") with
        {
            Messages = [new("user", "Different instruction")]
        };

        await using var stream = replay.StreamAsync(changed, default).GetAsyncEnumerator();

        await Assert.ThrowsAsync<InvalidOperationException>(() => stream.MoveNextAsync().AsTask());

        Assert.True(replay.Diverged);
    }

    private static ModelInput Input(string path)
    {
        Tool tool = new(BuiltinToolNames.RunCommand, $"Run shell in {path} with host rights.");

        ModelInput request = new([new("user", "Read first")], [tool], 128);

        return request;
    }

    private static void Check(Turn[] turns, int retries)
    {
        var tape = new Tape("sample", 1, "1", turns, Tape.CurrentFormat);

        var trial = new Trial("sample", "core", 1, "sample-1", true, false, 10, 5,
            new(Turns: 1, ModelCalls: turns.Length), 0, 0, null, 100, "Completed");

        tape.Validate(new(Turns: 1, Retries: retries), trial);
    }
}
