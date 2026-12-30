using AgentHarness.Evaluation.ScenarioCatalog;
using AgentHarness.Evaluation.Runs;
using AgentHarness.EvalCli.Evaluation;
using AgentHarness.Adapters.SkillCatalog;
using AgentHarness.Tests.Models;
using Xunit;

namespace AgentHarness.Tests.Evaluation;

public class PermissionScenarioTests
{
    [Fact]
    public void ContractSuiteCoversActionsAndBoundaries()
    {
        var scenarios = PermissionScenarios.All().Select(s => s.Id).ToArray();

        Assert.Equal(["permission-find", "permission-read", "permission-create", "permission-edit",
            "permission-test", "permission-deny", "permission-missing"], scenarios);
    }

    [Fact]
    public async Task RecordedPermissionScenariosPass()
    {
        var root = Directory.CreateTempSubdirectory();

        try
        {
            var suite = new Benchmark(root.FullName, new Skills([]));

            var model = RecordedResponses.From(PermissionScenarios.All().SelectMany(s => s.Script));

            var report = await suite.Run("permissions", 1, "contract", model, null, new(), default);

            Assert.Equal("permissions-2", report.TaskVersion);

            Assert.All(report.Rows, row => Assert.True(row.Passed, row.Id + " " + row.Error));

            var replay = await suite.Replay("contract", "replayed", default);

            Assert.Equal(RunOrigin.Replay, replay.Configuration.Origin);

            Assert.All(replay.Rows, row => Assert.True(row.Passed, row.Id + " " + row.Error));

            var cli = new CliEvaluation(new()
            {
                ["results"] = root.FullName,
                ["baseline"] = "contract",
                ["candidate"] = "replayed"
            }, ["compare"]);

            Assert.Equal(0, await cli.Evaluate(root.FullName, new Skills([]), null, new(), default));
        }
        finally
        {
            root.Delete(true);
        }
    }
}
