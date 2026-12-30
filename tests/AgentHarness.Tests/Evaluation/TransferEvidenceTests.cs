using AgentHarness.Protocol;
using AgentHarness.Domain;
using AgentHarness.Evaluation.ScenarioCatalog;
using AgentHarness.Evaluation.Validation;
using Xunit;

namespace AgentHarness.Tests.Evaluation;

public class TransferEvidenceTests
{
    [Theory]
    [InlineData("blue", false)]
    [InlineData("green\n", true)]
    [InlineData("green.", false)]
    public void RejectsPlausibleAlternativesToAnExactAnswer(string answer, bool correct)
    {
        var task = TransferScenarios.All().Single(t => t.Id == "transfer-recovery-01");

        var state = new State(new("test", task.Prompt), "", "", [], [], new(), Answer: answer);

        var checks = Verdicts.Check(task, "", state, 0);

        Assert.Equal(correct, checks.Outcome);

        Assert.False(checks.ToolUse);
    }

    [Theory]
    [InlineData("", false)]
    [InlineData("A", false)]
    [InlineData("A,30,approved\nB,45,approved\nA,30,approved\nC,90,pending", true)]
    public void RequiresInputEvidenceEvenForCorrectAnswer(string content, bool allowed)
    {
        var task = TransferScenarios.All().Single(t => t.Id == "transfer-data-07");

        var state = new State(new("test", task.Prompt), "", "", [], [], new(), Answer: "75");

        state = Record(state, task.Script[0].Call!, content);

        var checks = Verdicts.Check(task, "", state, 0);

        Assert.Equal(allowed, checks.ToolUse);

        Assert.True(checks.Outcome);

        Assert.False(task.Validate("", state with
        {
            Answer = "165"
        }));
    }

    [Theory]
    [InlineData("instructions.md", false, true)]
    [InlineData("wrong.md", false, false)]
    [InlineData("instructions.md", true, false)]
    public void RequiresRuleReviewBeforeEditing(string path, bool reverse, bool allowed)
    {
        var task = TransferScenarios.All().Single(t => t.Id == "transfer-coding-10");

        var state = new State(new("test", task.Prompt), "", "", [], [], new());

        foreach (var (name, text) in task.Files)
        {
            state = Record(state, new(BuiltinToolNames.ReadFile, Wire.Encode(new
            {
                path = name
            })), text);
        }

        var read = new Call(TaskToolNames.Read, Wire.Encode(new
        {
            path
        }));

        var write = task.Script.Single(d => d.Call?.Name == TaskToolNames.Write).Call!;

        string rule = write.Require("content");

        state = Record(state, reverse ? read : write, reverse ? rule : "Saved");

        state = Record(state, reverse ? write : read, reverse ? "Saved" : rule);

        state = Record(state, task.Script.Single(d => d.Call?.Name == BuiltinToolNames.WriteFile).Call!, "Saved");

        Assert.Equal(allowed, Verdicts.Check(task, Path.GetTempPath(), state, 0).ToolUse);
    }

    private static State Record(State state, Call action, string text)
    {
        var record = new AgentHarness.Domain.Evidence(state.Evidence.Length + 1, action.Name,
            ToolEffect.Inspect, action.Get("path"), ToolResultCode.Success, null, null, DateTimeOffset.UnixEpoch)
        {
            Invocation = action,
            ResultText = text
        };

        var updated = state with
        {
            Evidence = state.Evidence.Add(record)
        };

        return updated;
    }
}
