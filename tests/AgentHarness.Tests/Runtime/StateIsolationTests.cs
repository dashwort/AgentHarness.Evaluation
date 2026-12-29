using AgentHarness.Adapters.CodeExecution;
using AgentHarness.Adapters.Security;
using AgentHarness.Adapters.SkillCatalog;
using AgentHarness.Adapters.Tools;
using AgentHarness.Core.Application;
using AgentHarness.Core.Domain;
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
