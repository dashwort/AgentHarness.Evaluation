using AgentHarness.Domain;
using AgentHarness.Ports.Outbound;
using AgentHarness.Evaluation.Reporting;
using AgentHarness.Evaluation.ScenarioCatalog;

namespace AgentHarness.Evaluation.Runs;

internal static class ScenarioSelection
{
    internal static Scenario[] SelectScenarios(string suite, int repeat, string? task, Limits limits, Report? saved, IModelProvider? live)
    {

        var scenarios = SuiteScenarios(suite);

        var selected = scenarios.Where(s => suite switch
        {
            "core" => true,
            "coding" => s.Group is "generation" or "debugging",
            _ => s.Group == suite
        }).Where(s => task == null || s.Id == task).ToArray();

        var capabilities = saved?.Configuration.Capabilities;

        if (capabilities == null)
        {
            capabilities = live?.Capabilities;
        }

        ValidateLimits(selected, repeat, limits, capabilities);

        ValidateSaved(saved, selected, repeat);

        return selected;
    }

    private static IEnumerable<Scenario> SuiteScenarios(string suite)
    {
        if (suite == "permissions")
        {
            var permissions = PermissionScenarios.All();

            return permissions;
        }

        if (suite is "transfer-dev" or "transfer-unseen")
        {
            var transfer = TransferScenarios.All();

            return transfer;
        }

        var all = Scenarios.All();

        return all;
    }

    private static bool Outside(int value, int minimum, int maximum)
    {
        bool invalid = value < minimum || value > maximum;

        return invalid;
    }

    private static void ValidateLimits(Scenario[] selected, int repeat, Limits limits, Capabilities? capabilities)
    {
        bool invalidSelection = selected.Length == 0 || Outside(repeat, 1, 100);

        bool invalidSteps = Outside(limits.Turns, 1, 256) || Outside(limits.Actions, 1, 256);

        bool invalidTime = Outside(limits.Seconds, 1, 3600) || Outside(limits.Retries, 0, 10);

        bool invalidCost = limits.Repeats <= 0 || limits.Cost < 0 || capabilities?.InputPerMillion < 0;

        bool invalidBudget = capabilities?.OutputPerMillion < 0 || Outside(limits.Tokens, 1, 10_000_000);

        if (invalidSelection || invalidSteps || invalidTime)
        {
            throw new ArgumentException("Invalid task, suite, repeat or evaluation limits.");
        }

        if (invalidCost || invalidBudget || Outside(limits.Context, 1, 262144))
        {
            throw new ArgumentException("Invalid task, suite, repeat or evaluation limits.");
        }
    }

    private static void ValidateSaved(Report? saved, Scenario[] selected, int repeat)
    {
        if (saved == null)
        {
            return;
        }

        if (saved.Rows.Length != selected.Length * repeat)
        {
            throw new InvalidDataException("Invalid recording manifest.");
        }

        var actual = saved.Rows.Select(row => (row.Id, row.Repeat)).ToHashSet();

        var expected = selected.SelectMany(s => Enumerable.Range(1, repeat).Select(r => (s.Id, r)));

        if (!actual.SetEquals(expected))
        {
            throw new InvalidDataException("Invalid recording manifest.");
        }
    }
}
