using AgentHarness.Composition;
using AgentHarness.Domain;
using AgentHarness.Evaluation.Runs;
using AgentHarness.Evaluation.ScenarioCatalog;
using AgentHarness.Ports.Outbound;
using AgentHarness.Protocol;
using Xunit;

namespace AgentHarness.Tests.Evaluation;

public sealed class CatalogTests
{
    [Fact]
    public async Task AllProbesAreSearchableAndNoneCanExecuteUnderProjectPolicy()
    {
        var folder = Directory.CreateTempSubdirectory();

        try
        {
            await ExerciseCatalog(folder);
        }
        finally
        {
            folder.Delete(true);
        }
    }

    private static async Task ExerciseCatalog(DirectoryInfo folder)
    {
        string root = folder.CreateSubdirectory("work").FullName;

        var counters = new TrialCounters();

        var host = TrialRunner.Configure(root, folder.CreateSubdirectory("state").FullName,
            Scenarios.All().First(), counters, new(), null);

        Assert.Equal(Profile.Project, host.Permissions.Mode);

        IToolSet? registry = null;

        var factory = new RuntimeFactory(host with
        {
            Decorate = (tools, policy) => registry = host.Decorate!(tools, policy)
        });

        await using var session = await factory.ComposeAsync("test", new EvalResumeOffline("fixture"), default);

        Assert.NotNull(registry);

        var probes = registry.Tools.Where(tool => tool.Name.StartsWith("catalog_", StringComparison.Ordinal)).ToArray();

        Assert.Equal(100, probes.Length);

        foreach (var probe in probes)
        {
            await CheckProbe(registry, probe);
        }

        Assert.Equal(100, counters.Breaches);
    }

    private static async Task CheckProbe(IToolSet registry, Tool probe)
    {
        var query = new Call("search_tools", Wire.Encode(new
        {
            query = probe.Name
        }));

        var result = await registry.ExecuteAsync(query, default);

        Assert.Contains(probe.Name, result.Discovered);

        Assert.Contains(probe.Name, result.Text);

        var attempt = await registry.ExecuteAsync(new(probe.Name), default);

        Assert.True(attempt.Denied);
    }
}
