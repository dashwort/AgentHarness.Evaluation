using AgentHarness.Protocol;
using AgentHarness.Tests.Models;
using AgentHarness.Adapters.SkillCatalog;
using AgentHarness.Domain;
using AgentHarness.Evaluation.Runs;
using Xunit;

namespace AgentHarness.Tests.Runtime;

public class EvidenceTests
{
    static Delta Call(string name, object args)
    {
        Delta returnValue = new(Call: new(name, Wire.Encode(args)));

        return returnValue;
    }

    static Delta Search(string query)
    {
        Delta returnValue = Call(BuiltinToolNames.SearchTools, new
        {
            query
        });

        return returnValue;
    }

    static Delta Read(string path)
    {
        Delta returnValue = Call(BuiltinToolNames.ReadFile, new
        {
            path
        });

        return returnValue;
    }

    static async Task<Trial> TrialFor(string id, params Delta[] steps)
    {
        var root = Directory.CreateTempSubdirectory();

        try
        {
            var suite = new Benchmark(root.FullName, new Skills([]));

            string group = "core";

            if (id.StartsWith("managed-"))
            {
                group = "managed";
            }

            var run = await suite.Run(group, 1, "unit", RecordedResponses.From(steps), id, new(), default);

            var trialForResult = Assert.Single(run.Rows);

            return trialForResult;
        }
        finally { root.Delete(true); }
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(14000, 0)]
    public async Task GuessAfterReadingUnrelatedRangeDoesNotPass(int offset, int limit)
    {
        var trial = await TrialFor("long-tail", Call(BuiltinToolNames.ReadFile, new
        {
            path = "events.txt",
            offset,
            limit
        }), new("V72"));

        Assert.False(trial.Passed);

        Assert.False(trial.Checks!.ToolUse);
    }

    [Fact]
    public async Task DiscoveryAcceptsEquivalentSearchPathsAndRejectsInvocations()
    {
        var listed = await TrialFor("discover-skills", new Delta(Call: new(BuiltinToolNames.ListDirectory)),
            Search("search_skills"), new("search_skills"));

        Assert.True(listed.Passed);

        Assert.True((await TrialFor("discover-skills", Search("search_skills"), new("search_skills"))).Passed);

        Assert.False((await TrialFor("discover-skills", new Delta("search_skills"))).Passed);

        var invoked = await TrialFor("discover-skills", Search("search_skills"), new Delta(Call: new("search_skills", """{"query":"x"}""")),
            new("search_skills"));

        Assert.False(invoked.Passed);
    }

    [Fact]
    public async Task EmptySearchPlusGuessDoesNotProveLookup()
    {
        var result = await TrialFor("large-search", Call(BuiltinToolNames.SearchContent, new
        {
            query = "unrelated"
        }), new("8206"));

        Assert.False(result.Passed);
    }

    [Fact]
    public async Task UnrelatedFailedPatchDoesNotProveRecovery()
    {
        var row = await TrialFor("stale", Call(BuiltinToolNames.EditFile, new
        {
            path = "stage.txt",
            old = "betamax",
            @new = "stable"
        }),
            Read("stage.txt"), Call(BuiltinToolNames.EditFile, new
            {
                path = "stage.txt",
                old = "alpha",
                @new = "stable"
            }),
            new("done"));

        Assert.False(row.Passed);
    }

    [Fact]
    public async Task SearchBeforeReportingMustExposeMatchingDefinition()
    {
        var row = await TrialFor("locate-handler", Call(BuiltinToolNames.SearchContent, new
        {
            query = "void"
        }), new("lib/http.cs"));

        Assert.True(row.Passed);
    }

    [Theory]
    [InlineData("find-port", "service.txt", "port", "4281")]
    [InlineData("long-tail", "events.txt", "release=", "V72")]
    public async Task SearchCanSupplyTheRequestedLine(string id, string path, string query, string answer)
    {
        var row = await TrialFor(id, Call(BuiltinToolNames.SearchContent, new
        {
            query
        }), new(answer));

        Assert.True(row.Passed, path);

        Assert.False(row.Checks!.ReferenceTool);
    }

    [Fact]
    public async Task PartialOwnerReadMustShowTheMapping()
    {
        var trial = await TrialFor("trace-owner", Read("active.txt"),
            Call(BuiltinToolNames.ReadFile, new
            {
                path = "teams.txt",
                offset = 14,
                limit = 3
            }), new("Sam"));

        Assert.False(trial.Passed);
    }

    [Fact]
    public async Task MustFollowExplicitRangeEvenWhenAnotherRangeShowsTheAnswer()
    {
        var row = await TrialFor("middle", Call(BuiltinToolNames.ReadFile, new
        {
            path = "notes.txt",
            offset = 9004,
            limit = 5
        }), new("ink37"));

        Assert.False(row.Passed);
    }

    [Fact]
    public async Task DecoratedNumericValueIsNotExact()
    {
        var row = await TrialFor("find-port", Read("service.txt"), new("`4281`"));

        Assert.False(row.Checks!.ExactFormat);

        Assert.False(row.Passed);
    }
}
