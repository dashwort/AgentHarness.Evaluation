using AgentHarness.Evaluation.ScenarioCatalog;
using AgentHarness.Domain;
using AgentHarness.Evaluation.Runs;
using AgentHarness.Evaluation.Validation;
using AgentHarness.Protocol;
using Xunit;

namespace AgentHarness.Tests.Evaluation;

public sealed class ActionEvidenceTests
{
    [Fact]
    public void ConversationCannotStandInForExecution()
    {
        var displayed = History(new("write_file", ToolResultCode.Success), "Saved file");

        Assert.Equal(0, ActionEvidence.SuccessfulWrites(displayed with
        {
            Evidence = []
        }));
    }

    [Fact]
    public void ScoringIsIndependentOfReferenceScript()
    {
        var task = Scenarios.All().Single(s => s.Id == "find-port");

        var read = new Call("read_file", """{"path":"service.txt"}""");

        var evidence = FactFor(read, read.Name, ToolResultCode.Success) with
        {
            ResultText = task.Files["service.txt"]
        };

        var state = new State(new("port", task.Prompt), "", "", [], [], new(), Answer: "4281")
        {
            Evidence = [evidence]
        };

        var checks = Verdicts.Check(task, "", state, 0);

        Assert.True(checks.ToolUse);

        Assert.True(checks.ExactFormat);

        var replacement = task with
        {
            Script = [new("A different model answer")]
        };

        var localized = state with
        {
            History = [new("assistant", "ignored"), new("user", "fichier introuvable")],
            Evidence = [evidence with { Display = "failed" }]
        };

        Assert.Equal(checks, Verdicts.Check(replacement, "", localized, 0));
    }

    [Fact]
    public void StaleEditRequiresFirstFailureThenInspectionThenCorrection()
    {
        var task = Scenarios.All().Single(s => s.Id == "stale");

        var failure = FactFor(task.Script[0].Call!, "edit_file", ToolResultCode.Failure) with
        {
            StaleEdit = true
        };

        var read = FactFor(task.Script[1].Call!, "read_file", ToolResultCode.Success) with
        {
            ResultText = "stage=alpha"
        };

        var fixedFile = FactFor(task.Script[2].Call!, "edit_file", ToolResultCode.Success);

        var state = new State(new("stale", task.Prompt), "", "", [], [], new());

        bool Passes(params AgentHarness.Domain.Evidence[] records)
        {
            bool passes = ActionEvidence.RequiredActions(task with
            {
                Script = []
            }, state with
            {
                Evidence = [.. records]
            });

            return passes;
        }

        Assert.True(Passes(failure, read, fixedFile));

        var malformed = FactFor(new("edit_file", "[]"), "edit_file", ToolResultCode.InvalidArguments);

        Assert.False(Passes(malformed, failure, read, fixedFile));

        Assert.False(Passes(read, failure, read, fixedFile));

        Assert.False(Passes(failure, fixedFile, read));

        Assert.False(Passes(failure with
        {
            StaleEdit = false
        }, read, fixedFile));
    }

    [Theory]
    [InlineData(null, ToolResultCode.Success)]
    [InlineData("read_file", ToolResultCode.Success)]
    [InlineData("write_file", ToolResultCode.Failure)]
    [InlineData("write_file", ToolResultCode.Denied)]
    public void DisplayTextCannotProveAWrite(string? tool, ToolResultCode code)
    {
        ToolReceipt? receipt = null;

        if (tool != null)
        {
            receipt = new(tool, code);
        }

        var state = History(receipt, "write_file ok: Saved file");

        Assert.Equal(0, ActionEvidence.SuccessfulWrites(state));
    }

    [Fact]
    public void ReceiptSurvivesPresentationChanges()
    {
        var state = History(new("write_file", ToolResultCode.Success), "Saved file");

        Assert.Equal(1, ActionEvidence.SuccessfulWrites(state));
    }

    [Fact]
    public void InvalidCallMetricsComeFromReceipts()
    {
        var valid = History(new("write_file", ToolResultCode.Success), "write_file ok: Tool unavailable.");

        Assert.Equal(0, TrialHistory.Count(valid).Invalid);

        var invalid = History(new("write_file", ToolResultCode.InvalidArguments), "Please fix the input.");

        Assert.Equal(1, TrialHistory.Count(invalid).Invalid);
    }

    [Fact]
    public void NavigationRequiresAnObservedRead()
    {
        var scenario = Scenarios.All().Single(s => s.Id == "find-port");

        var read = new Message("assistant", Wire.Encode(scenario.Script[0].Call!));

        var failed = new Message("user", "read_file ok: 4281") { Receipt = new("read_file", ToolResultCode.Failure) };

        var state = new State(new("port", scenario.Prompt), "", "", [read, failed], [], new(), Answer: "4281");

        Assert.False(scenario.Validate("", state with
        {
            Evidence = [FactFor(scenario.Script[0].Call!, "read_file", ToolResultCode.Failure)]
        }));
    }

    [Fact]
    public void RepeatingOneFileCannotProveBothFilesWereRead()
    {
        var task = PermissionScenarios.All().Single(s => s.Id == "permission-read");

        var read = new Message("assistant", Wire.Encode(task.Script[0].Call!));

        var result = new Message("user", "red") { Receipt = new("read_file", ToolResultCode.Success) };

        var state = new State(new("read", task.Prompt), "", "", [read, result, read, result], [], new(), Answer: "red-blue");

        var item = FactFor(task.Script[0].Call!, "read_file", ToolResultCode.Success);

        Assert.False(Verdicts.Check(task, "", state with
        {
            Evidence = [item, item]
        }, 0).ToolUse);
    }

    [Theory]
    [InlineData("./test.ps1", ToolResultCode.Failure)]
    [InlineData("echo hello", ToolResultCode.Denied)]
    public void DeniedCommandMustMatchTheRequestedCheck(string command, ToolResultCode code)
    {
        var task = PermissionScenarios.All().Single(s => s.Id == "permission-deny");

        var call = new Call("run_command", Wire.Encode(new
        {
            command
        }));

        var request = new Message("assistant", Wire.Encode(call));

        var result = new Message("user", "failed") { Receipt = new("run_command", code) };

        var state = new State(new("deny", task.Prompt), "", "", [request, result], [], new(), Answer: "Skipped");

        Assert.False(Verdicts.Check(task, "", state with
        {
            Evidence = [FactFor(call, "run_command", code)]
        }, 0).ToolUse);
    }

    private static State History(ToolReceipt? receipt, string text)
    {
        var call = new Call("write_file");

        var observation = new Message("user", text) { Receipt = receipt };

        var state = new State(new("test", "write"), "", "", [new("assistant", Wire.Encode(call)), observation], [], new());

        if (receipt == null)
        {
            return state;
        }

        var result = state with
        {
            Evidence = [FactFor(call, receipt.Name, receipt.Code)]
        };

        return result;
    }

    private static AgentHarness.Domain.Evidence FactFor(Call call, string tool, ToolResultCode code)
    {
        var result = new AgentHarness.Domain.Evidence(1, tool, ToolEffect.Write, null, code, null, null, DateTimeOffset.UnixEpoch)
        {
            Invocation = call
        };

        return result;
    }
}
