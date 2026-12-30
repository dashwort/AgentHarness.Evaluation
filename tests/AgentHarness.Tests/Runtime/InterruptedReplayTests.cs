using AgentHarness.Protocol;
using System.Text.Json.Nodes;
using AgentHarness.Adapters.SkillCatalog;
using AgentHarness.Evaluation.Reporting;
using AgentHarness.Evaluation.Runs;
using Xunit;

namespace AgentHarness.Tests.Runtime;

public class InterruptedReplayTests : IDisposable
{
    readonly DirectoryInfo _root = Directory.CreateTempSubdirectory();
    Benchmark Suite => new(_root.FullName, new Skills([]));

    string Tape(Report report)
    {
        string returnValue = Path.Combine(_root.FullName, report.Name, report.RunId!, report.Rows.Single().Session, "turns.json");

        return returnValue;
    }

    [Theory]
    [InlineData(0, false, "ModelError")]
    [InlineData(1, false, "ModelError")]
    [InlineData(2, true, "Completed")]
    public async Task PreserveFailedAttemptsAndNeverPlayPartialCalls(int retries, bool passed, string stop)
    {
        var model = new InterruptedReplayScript(new HttpRequestException("private detail"), new IOException("private detail"));

        var original = await Suite.Run("navigation", 1, "first", model, "find-port",
            new(Turns: 2, Retries: retries), default);

        var text = File.ReadAllText(Tape(original));

        Assert.DoesNotContain("private detail", text);

        Assert.DoesNotContain("partial", text);

        var replay = await Suite.Replay("first", "second", default);

        var row = Assert.Single(replay.Rows);

        Assert.Equal(stop, row.Stop);

        Assert.Equal(passed, row.Passed);

        Assert.False(row.FirstPass);

        Assert.Equal(original.Rows[0].Metrics with
        {
            ExternalTicks = row.Metrics.ExternalTicks
        }, row.Metrics);

        Assert.Equal(passed ? 1 : 0, row.Metrics.Actions);

        Assert.Equal(text, File.ReadAllText(Tape(replay)));

        Assert.Contains("recorded", ReportRenderer.Html(replay), StringComparison.OrdinalIgnoreCase);

        Assert.Contains("recorded", Wire.Encode(replay.Summary()), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task GroupedReadsReplayAllActionsWithoutReasoning()
    {
        var first = await Suite.Run("navigation", 1, "first", new GroupedReplayScript(), "trace-owner", new(), default);

        Assert.True(first.Rows.Single().Passed);

        Assert.DoesNotContain("private detail", File.ReadAllText(Tape(first)));

        Assert.Contains("test-first-call", File.ReadAllText(Tape(first)));

        var replay = await Suite.Replay("first", "second", default);

        Assert.True(replay.Rows.Single().Passed);

        Assert.Equal(2, replay.Rows.Single().Metrics.Actions);
    }

    [Fact]
    public async Task ExplicitTextToolFallbackSurvivesReplay()
    {
        var first = await Suite.Run("navigation", 1, "first", new GroupedReplayScript(true), "find-port", new(), default);

        Assert.True(first.Rows.Single().Passed);

        var replay = await Suite.Replay("first", "second", default);

        Assert.True(replay.Rows.Single().Passed);
    }

    [Fact]
    public async Task ManagedTextToolFallbackReplaysAsASeparateAttempt()
    {
        var model = new GroupedReplayScript(textTools: true, fallback: true);

        var first = await Suite.Run("navigation", 1, "first", model, "find-port", new(Turns: 2, Retries: 0), default);

        Assert.True(first.Rows.Single().Passed);

        Assert.Equal(3, first.Rows.Single().Metrics.ModelCalls);

        var replay = await Suite.Replay("first", "second", default);

        Assert.True(replay.Rows.Single().Passed);

        Assert.Equal(File.ReadAllText(Tape(first)), File.ReadAllText(Tape(replay)));
    }

    [Fact]
    public async Task RejectPreviousTapeFormatLeavingItUntouched()
    {
        var first = await Suite.Run("navigation", 1, "first", new InterruptedReplayScript(), "find-port", new(), default);

        var path = Tape(first);

        var tape = JsonNode.Parse(File.ReadAllText(path))!.AsObject();

        tape["format"] = 2;

        var old = tape.ToJsonString();

        File.WriteAllText(path, old);

        await Assert.ThrowsAsync<InvalidDataException>(() => Suite.Replay("first", "second", default));

        Assert.Equal(old, File.ReadAllText(path));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RejectsUnversionedTape(bool scalarResponse)
    {
        var first = await Suite.Run("navigation", 1, "first", new InterruptedReplayScript(), "find-port", new(), default);

        var path = Tape(first);

        var tape = JsonNode.Parse(File.ReadAllText(path))!.AsObject();

        tape.Remove("format");

        if (scalarResponse)
        {
            var turn = tape["turns"]![0]!;

            turn["response"] = turn["response"]![0]!.DeepClone();
        }

        File.WriteAllText(path, tape.ToJsonString());

        await Assert.ThrowsAsync<InvalidDataException>(() => Suite.Replay("first", "second", default));
    }

    [Fact]
    public async Task FatalAndTimeoutErrorsHaveDistinctRetryBehavior()
    {
        var fatal = await Suite.Run("navigation", 1, "fatal", new InterruptedReplayScript(new InvalidDataException("bad")),
            "find-port", new(), default);

        Assert.Equal("ModelError", (await Suite.Replay("fatal", "failed", default)).Rows.Single().Stop);

        Assert.Equal(0, Assert.Single(fatal.Rows).Metrics.Retries);

        var slow = await Suite.Run("navigation", 1, "timeout", new InterruptedReplayScript(new TimeoutException()),
            "find-port", new(), default);

        var replay = await Suite.Replay("timeout", "retry", default);

        Assert.Equal(1, replay.Rows.Single().Metrics.Retries);

        Assert.Equal(slow.Rows.Single().Metrics.ModelErrors, replay.Rows.Single().Metrics.ModelErrors);
    }

    [Fact]
    public async Task PlaybackPreservesProviderCancellationAsTimeLimit()
    {
        var original = await Suite.Run("navigation", 1, "first", new InterruptedReplayScript(new TaskCanceledException()),
            "find-port", new(), default);

        Assert.Equal("TimeLimit", original.Rows.Single().Stop);

        var replay = await Suite.Replay("first", "second", default);

        Assert.Equal("TimeLimit", replay.Rows.Single().Stop);
    }

    [Fact]
    public async Task RejectMixedResponseAndFailureOrMissingAttempt()
    {
        var first = await Suite.Run("navigation", 1, "first", new InterruptedReplayScript(new IOException()),
            "find-port", new(), default);

        var path = Tape(first);

        var tape = JsonNode.Parse(File.ReadAllText(path))!;

        var turns = tape["turns"]!.AsArray();

        var failed = turns[0]!;

        failed["response"] = turns[^1]!["response"]!.DeepClone();

        File.WriteAllText(path, tape.ToJsonString());

        await Assert.ThrowsAsync<InvalidDataException>(() => Suite.Replay("first", "mixed", default));

        turns.RemoveAt(0);

        File.WriteAllText(path, tape.ToJsonString());

        await Assert.ThrowsAsync<InvalidDataException>(() => Suite.Replay("first", "missing", default));
    }

    public void Dispose()
    {
        _root.Delete(true);
    }
}
