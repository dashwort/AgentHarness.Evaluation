using AgentHarness.Evaluation.ScenarioCatalog;
using Xunit;

namespace AgentHarness.Tests.Evaluation;

public class TransferSuiteTests
{
    [Fact]
    public void HasDistinctTasksAndBalancedDifficulty()
    {
        var tasks = TransferScenarios.All().ToArray();

        Assert.Equal(100, tasks.Length);

        Assert.Equal(100, tasks.Select(t => t.Id).Distinct().Count());

        Assert.Equal(70, tasks.Count(t => t.Group == "transfer-dev"));

        Assert.Equal(30, tasks.Count(t => t.Group == "transfer-unseen"));
    }
}
