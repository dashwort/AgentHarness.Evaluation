using AgentHarness.Adapters.SkillCatalog;
using AgentHarness.Domain;
using AgentHarness.Evaluation.Replay;
using AgentHarness.Evaluation.Runs;
using AgentHarness.Evaluation.ScenarioCatalog;
using AgentHarness.Evaluation.Validation;
using AgentHarness.Tests.Models;
using Xunit;

namespace AgentHarness.Tests.Evaluation;

public sealed class CheckFreshnessTests
{
    private static readonly Scenario Port = Scenarios.All().Single(s => s.Id == "find-port") with
    {
        Requirements = [new("check")]
    };

    [Fact]
    public void VerifiedLabelAndSuccessfulCommandCannotSubstituteForWorkspaceEvidence()
    {
        var state = Answer();

        Assert.False(Verdicts.Check(Port, "", state, 0).Outcome);
    }

    private static State Verified()
    {
        var state = Answer();

        var snapshot = new WorkspaceSnapshot(WorkspaceSnapshot.CurrentScope, new string('a', 64), DateTimeOffset.UtcNow);

        var command = state.Evidence.Single() with
        {
            Before = snapshot,
            After = snapshot with
            {
                ObservedAt = snapshot.ObservedAt.AddSeconds(1)
            }
        };

        var stable = state with
        {
            Evidence = [command],
            FinalWorkspace = snapshot with
            {
                ObservedAt = snapshot.ObservedAt.AddSeconds(2)
            }
        };

        return stable;
    }

    [Fact]
    public void ChecksBeforeResumeOrAgainstDifferentInputsCannotPass()
    {
        var stable = Verified();

        var command = stable.Evidence.Single();

        var changed = new WorkspaceSnapshot(WorkspaceSnapshot.CurrentScope, new string('b', 64), DateTimeOffset.UtcNow);

        Assert.True(Verdicts.Check(Port, "", stable, 0).Outcome);

        Assert.False(Verdicts.Check(Port, "", stable with
        {
            FinalWorkspace = changed
        }, 0).Outcome);

        Assert.False(Verdicts.Check(Port, "", stable with
        {
            EvidenceStart = 1
        }, 0).Outcome);

        var stale = command with
        {
            Before = changed
        };

        Assert.False(Verdicts.Check(Port, "", stable with
        {
            Evidence = [stale]
        }, 0).Outcome);

    }

    [Fact]
    public void LatestCommandResultAndSubsequentProjectWritesDeterminePass()
    {
        var stable = Verified();

        var command = stable.Evidence.Single();

        var failed = command with
        {
            Result = ToolResultCode.Failure,
            ExitCode = 1
        };

        Assert.False(Verdicts.Check(Port, "", stable with
        {
            Evidence = [command, failed]
        }, 0).Outcome);

        Assert.True(Verdicts.Check(Port, "", stable with
        {
            Evidence = [failed, command]
        }, 0).Outcome);

        var edit = command with
        {
            Effect = ToolEffect.Write
        };

        Assert.False(Verdicts.Check(Port, "", stable with
        {
            Evidence = [command, edit]
        }, 0).Outcome);

        var privateNote = command with
        {
            Effect = ToolEffect.PrivateWrite
        };

        Assert.True(Verdicts.Check(Port, "", stable with
        {
            Evidence = [command, privateNote]
        }, 0).Outcome);
    }

    [Fact]
    public void StableRetryOfAnotherCheckPreservesEarlierPass()
    {
        var both = Port with
        {
            Requirements = [new("check"), new("build")]
        };

        var state = Verified();

        var check = state.Evidence.Single();

        var build = check with
        {
            Resource = "build",
            Invocation = new("run_command", """{"command":"build"}""")
        };

        var failed = build with
        {
            Result = ToolResultCode.Failure,
            ExitCode = 1
        };

        var retried = state with
        {
            Request = state.Request with
            {
                Requirements = both.Requirements
            },
            Evidence = [check, failed, build]
        };

        Assert.True(Verdicts.Check(both, "", retried, 0).Outcome);

        var unstable = failed with
        {
            After = new WorkspaceSnapshot(WorkspaceSnapshot.CurrentScope, new string('b', 64), DateTimeOffset.UtcNow)
        };

        Assert.False(Verdicts.Check(both, "", retried with
        {
            Evidence = [check, unstable, build]
        }, 0).Outcome);
    }

    [Fact]
    public async Task PassingCommandThatChangesProjectInputsFailsTheTrial()
    {
        var scenario = PermissionScenarios.All().Single(item => item.Id == "permission-test") with
        {
            Requirements = [new("./test.ps1")]
        };

        var root = Directory.CreateTempSubdirectory();

        try
        {
            string workspace = TrialRunner.Workspace(root.FullName, scenario.Id + "-1");

            var model = new Recording(RecordedResponses.From(scenario.Script), workspace);

            var runner = new TrialRunner(new Skills([]));

            var trial = await runner.Execute(root.FullName, scenario, 1, model, new(), default);

            Assert.Equal("Completed", trial.Stop);

            Assert.True(trial.Checks?.ToolUse);

            Assert.True(trial.Checks?.WorkspaceClean);

            Assert.Equal("done", File.ReadAllText(Path.Combine(workspace, "marker.txt")).Trim());

            Assert.False(trial.Passed);

            Assert.False(trial.Checks?.Outcome);
        }
        finally
        {
            root.Delete(true);
        }
    }

    private static State Answer()
    {
        var request = new Request("test", Port.Prompt)
        {
            Requirements = Port.Requirements
        };

        var command = new Evidence(1, "run_command", ToolEffect.Command, "check", ToolResultCode.Success, 0, null,
            DateTimeOffset.UtcNow)
        {
            Capability = nameof(ToolPurpose.Execute),
            Invocation = new("run_command", """{"command":"check"}""")
        };

        var state = new State(request, "", "", [], [], new(), Stop: Reason.Completed, Answer: "4281")
        {
            Outcome = TaskOutcome.Verified,
            Evidence = [command]
        };

        return state;
    }
}
