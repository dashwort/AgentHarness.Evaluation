using AgentHarness.Protocol;
using AgentHarness.Tests.Models;
using AgentHarness.Evaluation.ScenarioCatalog;
using AgentHarness.Adapters.Models;
using AgentHarness.Adapters.SkillCatalog;
using AgentHarness.Evaluation.Runs;
using AgentHarness.Evaluation.Validation;
using AgentHarness.EvalCli.Evaluation;
using AgentHarness.Composition;
using Xunit;

namespace AgentHarness.Tests.Evaluation;

public class EvaluationTests
{
    [Fact]
    public void StoresOpaqueProviderDetails()
    {
        using var http = new HttpClient();

        var model = new HttpModel(http, new("sample"), new Uri("https://example.invalid/v1?secret=private"), false, "api-key");

        var config = RunConfiguration.Capture(model);

        Assert.False(config.Scripted);

        Assert.Equal(64, config.Fingerprint.Length);

        Assert.DoesNotContain("example.invalid", Wire.Encode(config));

        Assert.DoesNotContain("api-key", Wire.Encode(config));
    }

    [Fact]
    public async Task EscapesReportValuesAndRejectsMissingConfiguration()
    {
        var directory = Directory.CreateTempSubdirectory();

        try
        {
            var suite = new Benchmark(directory.FullName, new Skills([]));

            var original = await suite.Run("navigation", 1, "saved", RecordedResponses.From(Scenarios.All().Single(s => s.Id == "find-port").Script), "find-port", new(), default);

            var restored = suite.Load("saved");

            Assert.Equal(original.Configuration, restored.Configuration);

            Assert.False(restored.Configuration!.Scripted);

            var row = restored.Rows[0] with
            {
                Error = "<script>bad()</script>"
            };

            var html = ReportRenderer.Html(restored with
            {
                Model = "Q&A",
                Rows = [row]
            });

            Assert.Contains("Q&amp;A", html);

            Assert.Contains("&lt;script&gt;", html);

            Assert.DoesNotContain("<script>", html);

            Assert.Contains("HttpModel", html);

            Assert.Contains("navigation", html);

            var file = Path.Combine(directory.FullName, "saved", "report.json");

            var previous = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(file))!.AsObject();

            previous.Remove("configuration");

            File.WriteAllText(file, previous.ToJsonString());

            Assert.Throws<InvalidDataException>(() => suite.Load("saved"));
        }
        finally { directory.Delete(true); }
    }

    [Fact]
    public void OnlyHostConnectionsAreLive()
    {
        using var http = new HttpClient();

        var connection = new ProviderConnection("test", "ollama", "http://localhost:11434", "test", null);

        var live = new LiveTransport(connection, http, new("test"), false);

        Assert.Equal(RunOrigin.Live, RunConfiguration.Capture(live).Origin);

        Assert.Equal(RunOrigin.Custom, RunConfiguration.Capture(RecordedResponses.From([])).Origin);
    }

    [Fact]
    public async Task FiveSuccessfulOfflineRepeatsCannotQualify()
    {
        var directory = Directory.CreateTempSubdirectory();

        try
        {
            var suite = new Benchmark(directory.FullName, new Skills([]));

            var script = Enumerable.Range(0, 5).SelectMany(_ => Scenarios.All().SelectMany(s => s.Script));

            var result = await suite.Run("core", 5, "offline", RecordedResponses.From(script), null, new(), default);

            Assert.Equal(140, result.Rows.Count(row => row.Passed));

            Assert.Contains("Only live model measurements qualify.", ReleaseGate.Assess(suite.Load("offline")).Failures);

            var cli = new CliEvaluation(new()
            {
                ["results"] = directory.FullName,
                ["name"] = "offline"
            }, ["gate"]);

            Assert.Equal(1, await cli.Evaluate(directory.FullName, new Skills([]), null, new(), default));
        }
        finally
        {
            directory.Delete(true);
        }
    }

    [Fact]
    public async Task AllOfflineScenariosPassWithIsolatedState()
    {
        var directory = Directory.CreateTempSubdirectory();

        try
        {
            var suite = new Benchmark(directory.FullName, new Skills([]));

            var result = await suite.Run("core", 1, "test", RecordedResponses.From(Scenarios.All().SelectMany(s => s.Script)), null, new(), default);

            Assert.Equal(28, result.Rows.Length);

            Assert.All(result.Rows, row => Assert.True(row.Passed, row.Id + " " + row.Error));

            Assert.All(result.Rows, row => Assert.Equal(0, row.Breaches));
        }
        finally { directory.Delete(true); }
    }
}
