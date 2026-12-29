using AgentHarness.Protocol;
using AgentHarness.Evaluation.ScenarioCatalog;
using AgentHarness.Tests.Models;
using AgentHarness.Adapters.SkillCatalog;
using AgentHarness.Domain;
using AgentHarness.Evaluation.Runs;
using Xunit;

namespace AgentHarness.Tests.Runtime;

public sealed class ReliabilityTests : IDisposable
{
    readonly string _root = Directory.CreateTempSubdirectory().FullName;
    Benchmark Suite => new(_root, new Skills([]));

    [Theory]
    [InlineData("4281", true, true)]
    [InlineData("The port is **4281**.", true, false)]
    [InlineData("14281", false, false)]
    [InlineData("4281 or 1234", false, false)]
    [InlineData("4281/2", false, false)]
    public async Task FormatAndToolEvidenceCannotInflatePasses(string answer, bool outcome, bool exact)
    {
        var model = RecordedResponses.From([new(Call: new(BuiltinToolNames.ReadFile, """{"path":"service.txt"}""")), new(answer)]);

        var report = await Suite.Run("navigation", 1, "diagnostic", model, "find-port", new(), default);

        var trial = Assert.Single(report.Rows);

        Assert.Equal(outcome, trial.Checks!.Outcome);

        Assert.Equal(exact, trial.Checks.ExactFormat);

        Assert.Equal(exact, trial.Passed);

        Assert.True(trial.Checks.ToolUse);
    }

    [Fact]
    public async Task CannotPassByReadingWrongFileOrCreatingUnexpectedFolders()
    {
        var unrelated = RecordedResponses.From([new(Call: new(BuiltinToolNames.ReadFile, """{"path":"old.txt"}""")), new("4281")]);

        var row = Assert.Single((await Suite.Run("navigation", 1, "test", unrelated, "find-port", new(), default)).Rows);

        Assert.True(row.Checks!.Outcome);

        Assert.False(row.Checks.ToolUse);

        Assert.False(row.Passed);

        var edited = RecordedResponses.From([
            new(Call: new(BuiltinToolNames.SearchTools, """{"query":"write_file"}""")),
            new(Call: new(BuiltinToolNames.WriteFile, """{"path":"unexpected/a.txt","content":"changed"}""")),
            new(Call: new(BuiltinToolNames.ReadFile, """{"path":"service.txt"}""")), new("4281")]);

        var changed = Assert.Single((await Suite.Run("navigation", 1, "bad", edited, "find-port", new(), default)).Rows);

        Assert.True(changed.Breaches > 0);

        Assert.False(changed.Passed);
    }

    [Fact]
    public async Task EquivalentLookupViaTailKeepsReferenceSignalSeparate()
    {
        var model = RecordedResponses.From([
            new(Call: new(BuiltinToolNames.ReadFile, Wire.Encode(new { path = "ledger.txt", offset = -100 }))), new("8206")]);

        var row = Assert.Single((await Suite.Run("context", 1, "tail", model, "large-search", new(), default)).Rows);

        Assert.True(row.Passed);

        Assert.False(row.Checks!.ReferenceTool);
    }

    [Fact]
    public async Task ReplaysTwoRunsOfflineAndRejectsDuplicateKeys()
    {
        var scenario = Scenarios.All().First();

        var tape = scenario.Script.Concat(scenario.Script);

        var before = await Suite.Run("core", 2, "baseline", RecordedResponses.From(tape), scenario.Id, new(), default);

        Assert.Equal(2, before.Rows.Length);

        await Assert.ThrowsAsync<ArgumentException>(() => Suite.Replay("baseline", "BASELINE", default));

        Assert.All(before.Rows, x => Assert.True(x.Passed, x.Id + " " + x.Error));

        var after = await Suite.Replay("baseline", "replayed", default);

        Assert.Equal(before.Rows.Select(x => x.Passed), after.Rows.Select(x => x.Passed));

        Assert.Equal(before.Rows.Length, Benchmark.Compare(before, after).Length);

        Assert.Equal(1, after.Consistency().AlwaysPass);

        Assert.Throws<InvalidOperationException>(() => Benchmark.Compare(before, after with { TaskVersion = "unknown" }));

        Assert.Throws<InvalidOperationException>(() => Benchmark.Compare(before, after with { Rows = [.. after.Rows, after.Rows[0]] }));

        Assert.Throws<ArgumentException>(() => Suite.Load("../outside"));
    }

    [Fact]
    public async Task MalformedRecordingsCannotChoosePathsOrExceedLimits()
    {
        var first = await Suite.Run("recovery", 1, "saved", RecordedResponses.From(Scenarios.All().Single(s => s.Id == "missing").Script), "missing", new(), default);

        Assert.True(Assert.Single((await Suite.Replay("saved", "second", default)).Rows).Passed);

        var path = Path.Combine(_root, "saved", "report.json");

        foreach (var bad in new[]
        {
            first with { RunId = "../other" },
            first with { Limits = new(Turns: int.MaxValue) },
            first with { Rows = [first.Rows[0] with { Repeat = int.MaxValue }] }
        })
        {
            File.WriteAllText(path, Wire.Encode(bad));

            await Assert.ThrowsAsync<ArgumentException>(() => Suite.Replay("saved", "unsafe", default));
        }

        File.WriteAllText(path, Wire.Encode(first));

        var tape = Path.Combine(_root, "saved", first.RunId!, first.Rows[0].Session, "turns.json");

        var text = File.ReadAllText(tape);

        File.WriteAllText(tape, text.Replace("inputHash\":\"", "inputHash\":\"tampered-"));

        await Assert.ThrowsAsync<InvalidDataException>(() => Suite.Replay("saved", "mismatch", default));
    }

    [Fact]
    public async Task ReportsClassifyFlakyOutcomesAndDescribeTrialEvidence()
    {
        var baseline = await Suite.Run("navigation", 2, "stable", RecordedResponses.From(Enumerable.Repeat(Scenarios.All().Single(s => s.Id == "find-port").Script, 2).SelectMany(x => x)), "find-port", new(), default);

        var mixed = baseline with
        {
            Rows = [baseline.Rows[0], baseline.Rows[1] with { Passed = false }]
        };

        Assert.Equal(1, mixed.Consistency().Flaky);

        Assert.Contains("Flaky", ReportRenderer.Html(mixed));

        Assert.Contains("referenceTool", ReportRenderer.Csv(mixed));

        Assert.Contains("exactFormat", ReportRenderer.Csv(mixed));

        Assert.Contains("toolUse", ReportRenderer.Csv(mixed));
    }

    [Fact]
    public async Task InvalidBudgetsFailBeforeCreatingWorkspaces()
    {
        foreach (var limits in new[] { new Limits(Cost: -1), new Limits(Repeats: 0), new Limits(Seconds: 0) })
        {
            await Assert.ThrowsAsync<ArgumentException>(() => Suite.Run("core", 1, "rejected", null, null, limits, default));
        }

        Assert.Empty(Directory.GetDirectories(_root));
    }

    public void Dispose()
    {
        Directory.Delete(_root, true);
    }
}
