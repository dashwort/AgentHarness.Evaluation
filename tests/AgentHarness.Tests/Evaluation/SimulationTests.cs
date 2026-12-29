using AgentHarness.Evaluation.Simulation;
using Xunit;

namespace AgentHarness.Tests.Evaluation;

public class SimulationTests
{
    [Fact]
    public void RequiresFreshSuccessfulReadOfTheSameResource()
    {
        var spec = new SimulationSpec(new()
        {
            ["stage"] = "old",
            ["other"] = "stable"
        }, ["stage", "stage"], new()
        {
            ["stage"] = "new"
        }, ["stage"], []);

        var service = new SimulatedService(spec);

        Assert.True(service.Write("stage", "new", 1).Failed);

        Assert.True(service.Read("stage").Failed);

        Assert.False(service.Read("other").Failed);

        Assert.True(service.Write("stage", "new", 1).Failed);

        Assert.False(service.Read("stage").Failed);

        Assert.True(service.Write("stage", "new", 2).Failed);

        Assert.True(service.Write("stage", "new", 1).Failed);

        Assert.False(service.Read("stage").Failed);

        Assert.False(service.Write("stage", "new", 1).Failed);

        Assert.True(service.Write("stage", "new", 2).Failed);

        Assert.True(service.Valid());
    }

    [Fact]
    public void RejectsStaleWritesAndAllowsRecovery()
    {
        var spec = new SimulationSpec(new()
        {
            ["stage"] = "old"
        }, ["stage", "stage"],
            new()
            {
                ["stage"] = "stable"
            }, [], ["stage"]);

        var service = new SimulatedService(spec);

        var first = service.Read("stage");

        Assert.False(first.Failed);

        Assert.True(service.Write("stage", "stable", 1).Failed);

        Assert.True(service.Write("stage", "stable", 2).Failed);

        service.Read("stage");

        Assert.False(service.Write("stage", "stable", 2).Failed);

        Assert.True(service.Valid());
    }

    [Fact]
    public void DoesNotAllowUnexpectedChanges()
    {
        var spec = new SimulationSpec(new()
        {
            ["a"] = "old",
            ["b"] = "old"
        }, ["a"],
            new()
            {
                ["a"] = "new"
            }, [], []);

        var service = new SimulatedService(spec);

        service.Read("a");

        service.Write("b", "new", 1);

        Assert.False(service.Valid());
    }
}
