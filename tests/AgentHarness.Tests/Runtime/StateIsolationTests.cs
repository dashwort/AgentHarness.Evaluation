using AgentHarness.Adapters.Security;
using AgentHarness.Domain;
using Xunit;

namespace AgentHarness.Tests.Runtime;

public class StateIsolationTests
{
    [Fact]
    public async Task ProtectsTheSourceCheckoutThatBuiltTheRunningApplication()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "AgentHarness.Evaluation.slnx")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);

        var policy = new Policy(directory.FullName, new(Profile.Project));

        var framework = new Call(BuiltinToolNames.WriteFile, """{"path":"src/AgentHarness.EvalCli/Example.cs"}""");

        Assert.False(await policy.AllowAsync(framework, default));

        var unrelated = new Policy(Path.GetTempPath(), new(Profile.Project));

        Assert.True(await unrelated.AllowAsync(framework, default));
    }
}
