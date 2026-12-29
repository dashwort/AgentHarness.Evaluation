using AgentHarness.EvalCli.Configuration;
using Xunit;

namespace AgentHarness.Tests.Cli;

public class CommandLineTests
{
    [Theory]
    [InlineData("execution")]
    [InlineData("workspace")]
    [InlineData("trust-project")]
    [InlineData("mcp")]
    [InlineData("json")]
    [InlineData("network")]
    [InlineData("access")]
    [InlineData("id")]
    public void RejectsUnsupportedRuntimeSettingsDuringParsing(string key)
    {
        Assert.Throws<ArgumentException>(() => Options.Parse(["run", "--" + key, "true"]));
    }

    [Fact]
    public void RejectsIncompleteAndConflictingReplayOptions()
    {
        Assert.Throws<ArgumentException>(() => Options.Parse([]));

        Assert.Throws<ArgumentException>(() => Options.Parse(["replay", "extra"]));

        foreach (var setting in new[] { "repeat", "task", "suite", "mode", "provider", "network",
            "no-filesystem", "execution", "workspace", "mcp", "turns", "retries", "cost", "json" })
        {
            Assert.Throws<ArgumentException>(() => Options.Parse(["replay", "--" + setting, "true"]));
        }

        Assert.Throws<ArgumentException>(() => Options.Parse(["replay", "--config", "missing.json"]));

        var (values, _) = Options.Parse(["replay", "--name", "source", "--candidate", "new", "--results", "trials"]);

        Assert.Equal("new", values["candidate"]);
    }

    [Theory]
    [InlineData("input-price", "-1")]
    [InlineData("output-price", "-2")]
    [InlineData("cost", "-0.10")]
    [InlineData("repeats", "0")]
    [InlineData("repeats", "-1")]
    public void RejectInvalidBudgetsBeforeStartingTrials(string key, string value)
    {
        Assert.Throws<ArgumentException>(() => Options.Parse(["run", "--provider", "ollama", "--" + key, value]));
    }

}
