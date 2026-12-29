namespace AgentHarness.Enforcement.Tests.Boundaries;

public sealed class SolutionRoot
{
    internal static string FindRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "AgentHarness.Evaluation.slnx")))
        {
            directory = directory.Parent;
        }

        var root = directory?.FullName ?? throw new DirectoryNotFoundException("Solution root not found.");

        return root;
    }
}
