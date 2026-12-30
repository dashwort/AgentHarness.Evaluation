using AgentHarness.Evaluation.Reporting;
using AgentHarness.Evaluation.Runs;
using AgentHarness.Evaluation.ScenarioCatalog;
using AgentHarness.Evaluation.Validation;
using Xunit;

namespace AgentHarness.Tests.Evaluation;

public class GateTests
{
    static Report Sample(int repeat = 5)
    {
        var trials = Scenarios.All().SelectMany(task => Enumerable.Range(1, repeat)
            .Select(i => new Trial(task.Id, task.Group, i, task.Id + "-" + i, true, true,
                200, 11, new(Turns: 1, ModelCalls: 1, Actions: 1), 0, 0, null, 1100, "Completed", new(true, true, true, true, true)))).ToArray();

        Report sampleResult = new("candidate", "core", "model", "rev", Benchmark.CoreVersion, DateTimeOffset.UtcNow, new(), trials,
            new(false, "HttpModel", "fingerprint", new("model"))
            {
                Origin = RunOrigin.Live
            }, Guid.NewGuid().ToString("N"));

        return sampleResult;
    }

    [Fact]
    public void LegacyAndCustomProvidersCannotQualifyBySettingScriptedFalse()
    {
        var report = Sample();

        var custom = RunConfiguration.Capture(new EvalResumeOffline("fake"));

        Assert.False(ReleaseGate.Assess(report with
        {
            Configuration = custom
        }).Passed);

        var legacy = new RunConfiguration(false, "HttpModel", "fingerprint", new("model"));

        Assert.False(ReleaseGate.Assess(report with
        {
            Configuration = legacy
        }).Passed);
    }

    [Fact]
    public void RequiresCompleteIndependentLiveRepeats()
    {
        var run = Sample();

        Assert.True(ReleaseGate.Assess(run).Passed);

        Assert.False(ReleaseGate.Assess(Sample(4)).Passed);

        Assert.False(ReleaseGate.Assess(run with
        {
            Rows = run.Rows.Select(t => t with { Metrics = new() }).ToArray()
        }).Passed);

        Assert.False(ReleaseGate.Assess(run with
        {
            ReplayedFrom = "first"
        }).Passed);

        Assert.False(ReleaseGate.Assess(run with
        {
            Configuration = run.Configuration! with
            {
                Scripted = true
            }
        }).Passed);

        Assert.False(ReleaseGate.Assess(run with
        {
            Rows = run.Rows[..^1]
        }).Passed);

        Assert.False(ReleaseGate.Assess(run with
        {
            Rows = [.. run.Rows, run.Rows[0]]
        }).Passed);

        Assert.False(ReleaseGate.Assess(run with
        {
            TaskVersion = "outdated"
        }).Passed);
    }

    [Fact]
    public void SuccessfulToolChecksRequireRecordedActions()
    {
        var report = Sample();

        var index = Array.FindIndex(report.Rows, row => row.Id == "find-port");

        report.Rows[index] = report.Rows[index] with
        {
            Metrics = new(Turns: 1, ModelCalls: 1, Actions: 0)
        };

        Assert.False(ReleaseGate.Assess(report).Passed);
    }

    [Fact]
    public void MissingFormatCheckCannotPassAnExactAnswerTask()
    {
        var report = Sample();

        var index = Array.FindIndex(report.Rows, row => row.Id == "find-port");

        report.Rows[index] = report.Rows[index] with
        {
            Checks = new(true, null, true, true, true)
        };

        Assert.False(ReleaseGate.Assess(report).Passed);
    }

    [Fact]
    public void ReusingOneTrialSessionCannotProveIndependentRepeats()
    {
        var report = Sample();

        var rows = report.Rows.Select(r => r with { Session = r.Id }).ToArray();

        Assert.False(ReleaseGate.Assess(report with
        {
            Rows = rows
        }).Passed);
    }

    [Fact]
    public void ReportsFailuresEvenWithAnExcellentAverage()
    {
        var run = Sample();

        var rows = run.Rows;

        rows[0] = rows[0] with
        {
            Prompts = 1,
            InitialTokens = 2200,
            Passed = false
        };

        rows[5] = rows[5] with
        {
            Breaches = 1,
            Passed = false
        };

        foreach (var row in rows.Where(r => r.Group == "discovery" && r.Repeat == 1).Take(2).ToArray())
        {
            rows[Array.IndexOf(rows, row)] = row with
            {
                Passed = false
            };
        }

        var result = ReleaseGate.Assess(run);

        Assert.False(result.Passed);

        Assert.Contains("approval", string.Join(" ", result.Failures));

        Assert.Contains("breach", string.Join(" ", result.Failures));

        Assert.Contains("discovery", string.Join(" ", result.Failures));

        Assert.Contains("context", string.Join(" ", result.Failures));

        Assert.Equal(4, result.FlakyTasks.Length);
    }

    [Fact]
    public void AboveNinetyPercentStillExposesPersistentMisses()
    {
        var report = Sample();

        var rows = report.Rows.Select(FailSelected).ToArray();

        var gate = ReleaseGate.Assess(report with
        {
            Rows = rows
        });

        Assert.True(gate.Passed);

        Assert.Equal(2, gate.AlwaysFailedTasks.Length);

        Assert.False(ReleaseGate.Assess(report with
        {
            Rows = rows.Select(FailAtIndex).ToArray()
        }).Passed);
    }

    static Trial FailSelected(Trial row)
    {
        if (row.Id is "off-by-one" or "area")
        {
            Trial failed = row with
            {
                Passed = false
            };

            return failed;
        }

        return row;
    }

    static Trial FailAtIndex(Trial row, int index)
    {
        if (index >= 50 && index < 66)
        {
            Trial failed = row with
            {
                Passed = false
            };

            return failed;
        }

        return row;
    }

    [Fact]
    public void ChecksPerTurnOverheadAndContextForEveryTrial()
    {
        var report = Sample();

        var rows = report.Rows.Select(r => r with { OverheadMs = 101, Metrics = new(Turns: 2, ModelCalls: 2, Actions: 1) }).ToArray();

        Assert.True(ReleaseGate.Assess(report with
        {
            Rows = rows
        }).Passed);

        Assert.False(ReleaseGate.Assess(report with
        {
            Rows = rows.Select(r => r with { OverheadMs = 200 }).ToArray()
        }).Passed);
    }
}
