using Xunit;

namespace AgentHarness.Enforcement.Tests.Boundaries;

public sealed class CompositionTests
{
    [Fact]
    public void DetectorFindsAdapterConstruction()
    {
        var source = "using AgentHarness.Adapters.Security; class Host { Policy Create() => new Policy(null!, null!); }";

        Assert.NotEmpty(CompositionBoundary.FindConstructions([("fixture", source)]));
    }

    [Fact]
    public void OnlyWiringFilesConstructPortAdapters()
    {
        var root = SolutionRoot.FindRoot();

        var hosts = new[] { "AgentHarness.EvalCli" };

        var wiringFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "AgentHarness.EvalCli/Hosting/CliApplication.cs"
        };

        var sources = hosts.SelectMany(host =>
            Directory.EnumerateFiles(Path.Combine(root, "src", host), "*.cs", SearchOption.AllDirectories)
                .Where(file => !file.Split(Path.DirectorySeparatorChar).Any(part => part is "obj" or "bin"))
                .Select(file => (File: Path.GetRelativePath(Path.Combine(root, "src"), file).Replace('\\', '/'),
                    Text: File.ReadAllText(file))))
            .Where(source => !wiringFiles.Contains(source.File));

        Assert.Empty(CompositionBoundary.FindConstructions(sources));
    }
}