using AgentHarness.Adapters.SkillCatalog;
using AgentHarness.EvalCli.Configuration;
using AgentHarness.Evaluation.Runs;
using Xunit;

namespace AgentHarness.Tests.Evaluation;

public class EvalResumeTests : IDisposable
{
    readonly DirectoryInfo _root = Directory.CreateTempSubdirectory();
    Benchmark Suite => new(_root.FullName, new Skills([]));
    readonly CancellationTokenSource _stop = new();

    [Theory]
    [InlineData("--profile", "Project")]
    [InlineData("--approvalMode", "ReadOnly")]
    [InlineData("--maxTurns", "3")]
    [InlineData("--filesystem", "workspace")]
    public void RejectsRetiredSettings(string option, string value)
    {
        Assert.Throws<ArgumentException>(() => Options.Parse(["run", option, value]));
    }

    async Task<DirectoryInfo> Interrupt()
    {
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Suite.Run("navigation", 5, "batch",
            new EvalResumeOffline("same", _stop), "find-port", new(), _stop.Token));

        var interruptResult = _root.GetDirectories("batch").Single().GetDirectories().Single();

        return interruptResult;
    }

    [Fact]
    public async Task BrokenLatestIndexCanResumePublicationWithoutRepeatingTrials()
    {
        var target = Directory.CreateDirectory(Path.Combine(_root.FullName, "saved", "report.json"));

        var error = await Record.ExceptionAsync(() => Suite.Run("navigation", 1, "saved", new EvalResumeOffline("same"),
            "find-port", new(), default));

        Assert.True(error is IOException or UnauthorizedAccessException);

        var run = target.Parent!.GetDirectories().Single(x => Guid.TryParseExact(x.Name, "N", out _));

        target.Delete();

        var provider = new EvalResumeOffline("same");

        var report = await Suite.Resume("saved", run.Name, provider, default);

        Assert.Equal(0, provider.Calls);

        Assert.False(Assert.Single(report.Rows).Passed);

        Assert.Equal(report.RunId, Suite.Load("saved").RunId);

        Assert.Equal(File.ReadAllText(Path.Combine(run.FullName, "report.json")), File.ReadAllText(target.FullName));
    }

    [Fact]
    public async Task PreserveFailedTrialAndRecreateInterruptedWorkspace()
    {
        var run = await Interrupt();

        var first = Path.Combine(run.FullName, "find-port-1", "turns.json");

        var original = File.ReadAllText(first);

        var interrupted = Path.Combine(run.FullName, "find-port-2", "workspace", "leftover");

        File.WriteAllText(interrupted, "must survive");

        var model = new EvalResumeOffline("same");

        var report = await Suite.Resume("batch", run.Name, model, default);

        Assert.Equal(4, model.Calls);

        Assert.Equal(run.Name, report.RunId);

        Assert.Equal(5, report.Rows.Length);

        Assert.All(report.Rows, t => Assert.False(t.Passed));

        Assert.Equal(original, File.ReadAllText(first));

        Assert.False(File.Exists(interrupted));

        Assert.Single(run.GetFiles("leftover", SearchOption.AllDirectories));

        Assert.Equal(5, File.ReadAllLines(Path.Combine(run.FullName, "trials.jsonl")).Length);

        Assert.Equal(5, (await Suite.Replay("batch", "copy", default)).Rows.Length);

        await Assert.ThrowsAsync<InvalidOperationException>(() => Suite.Resume("batch", run.Name, model, default));
    }

    [Fact]
    public async Task UnversionedRunCannotMixNewAndOldTapes()
    {
        var run = await Interrupt();

        var path = Path.Combine(run.FullName, "manifest.json");

        var manifest = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(path))!;

        manifest["plan"]!.AsObject().Remove("tapeFormat");

        File.WriteAllText(path, manifest.ToJsonString());

        var provider = new EvalResumeOffline("same");

        await Assert.ThrowsAsync<InvalidDataException>(() => Suite.Resume("batch", run.Name, provider, default));

        Assert.Equal(0, provider.Calls);
    }

    [Fact]
    public async Task RejectConflictsBeforeCallingModel()
    {
        var run = await Interrupt();

        var model = new EvalResumeOffline("same");

        await Assert.ThrowsAsync<ArgumentException>(() => Suite.Resume("batch", "../", model, default));

        await Assert.ThrowsAsync<InvalidDataException>(() => Suite.Resume("batch", run.Name, new EvalResumeOffline("other"), default));

        using (File.Open(Path.Combine(run.FullName, "writer.lock"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            await Assert.ThrowsAsync<IOException>(() => Suite.Resume("batch", run.Name, model, default));
        }

        var path = Path.Combine(run.FullName, "find-port-1", "turns.json");

        File.AppendAllText(path, " ");

        await Assert.ThrowsAsync<InvalidDataException>(() => Suite.Resume("batch", run.Name, model, default));

        File.Delete(path);

        await Assert.ThrowsAsync<InvalidDataException>(() => Suite.Resume("batch", run.Name, model, default));

        Assert.Equal(0, model.Calls);
    }

    [Fact]
    public async Task RejectChangedPlanAndInterruptedReplay()
    {
        var run = await Interrupt();

        var manifest = Path.Combine(run.FullName, "manifest.json");

        var model = new EvalResumeOffline("same");

        var original = File.ReadAllText(manifest);

        foreach (var key in new[] { "revision", "version", "replayedFrom", "task" })
        {
            var data = System.Text.Json.Nodes.JsonNode.Parse(original)!;

            data["plan"]![key] = "changed";

            File.WriteAllText(manifest, data.ToJsonString());

            await Assert.ThrowsAsync<InvalidDataException>(() => Suite.Resume("batch", run.Name, model, default));
        }

        Assert.Equal(0, model.Calls);
    }

    [Fact]
    public void RequireExplicitResumeAndRejectNewRunOptions()
    {
        string[] args = ["resume", "--provider", "ollama", "--name", "demo", "--run-id", Guid.NewGuid().ToString("N")];

        Options.Parse(args);

        Assert.Throws<ArgumentException>(() => Options.Parse(args[..^2]));

        Assert.Throws<ArgumentException>(() => Options.Parse(["run", "--run-id", args[^1]]));

        foreach (var key in new[] { "repeat", "suite", "turns", "task", "workspace", "execution", "mcp" })
        {
            Assert.Throws<ArgumentException>(() => Options.Parse([.. args, "--" + key, "2"]));
        }
    }

    public void Dispose()
    {
        _stop.Dispose();

        _root.Delete(true);
    }
}
