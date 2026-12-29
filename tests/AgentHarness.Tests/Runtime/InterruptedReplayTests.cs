using System.Text.Json.Nodes;
using AgentHarness.Adapters.SkillCatalog;
using AgentHarness.Core.Application;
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

        Assert.Contains("recorded", Benchmark.Html(replay), StringComparison.OrdinalIgnoreCase);

        Assert.Contains("recorded", Wire.Encode(replay.Summary()), StringComparison.OrdinalIgnoreCase);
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
