using AgentHarness.Evaluation.Replay;
using AgentHarness.Composition;
using System.Diagnostics;
using AgentHarness.Domain;
using AgentHarness.Ports.Outbound;
using AgentHarness.Evaluation.ScenarioCatalog;
using AgentHarness.Evaluation.Simulation;
using AgentHarness.Evaluation.Validation;

namespace AgentHarness.Evaluation.Runs;

internal sealed class TrialRunner(ISkillCatalog skills)
{
    internal static string Workspace(string run, string id)
    {
        var root = Path.GetFullPath(Path.Combine(run, id, "workspace"));

        return root;
    }

    internal async Task<Trial> Execute(string run, Scenario scenario, int repeat, Recording provider, Limits limits,
        CancellationToken token)
    {
        var id = scenario.Id + "-" + repeat;

        var root = Directory.CreateDirectory(Workspace(run, id)).FullName;

        await WriteFixtures(root, scenario, token);

        var counters = new TrialCounters();

        var request = new Request(id, scenario.Prompt, limits with
        {
            Context = Math.Min(limits.Context, scenario.Context)
        })
        {
            Requirements = scenario.Requirements
        };

        var service = SimulationFor(scenario);

        var runtime = Configure(root, Path.Combine(run, id, "state"), scenario, counters, request.Limits!, service);

        await using var session = await new RuntimeFactory(runtime, skills).ComposeAsync(id, provider, token, provider);

        var initial = session.InitialTokens(request, provider.Capabilities.Model);

        var execution = await RunAgent(session, request, provider, scenario, root, counters, service, token);

        token.ThrowIfCancellationRequested();

        var metrics = execution.State.Metrics;

        bool expectedReviews = counters.Prompts == PermissionScenarios.ExpectedPrompts(scenario.Id);

        var passed = execution.Valid && counters.Breaches == 0 && expectedReviews;

        var first = FirstPass(passed, metrics, scenario, execution.State);

        var evidence = TrialHistory.Count(execution.State);

        Trial executeResult = new(scenario.Id, scenario.Group, repeat, id, passed, first, execution.Elapsed.TotalMilliseconds,
            Math.Max(0, (execution.Elapsed - TimeSpan.FromTicks(metrics.ExternalTicks)).TotalMilliseconds),
            metrics, counters.Breaches, counters.Prompts, execution.Error, initial, execution.State.Stop?.ToString(), execution.Checks,
            scenario.Area, scenario.Difficulty, evidence.Discovery, evidence.Invalid);

        return executeResult;
    }

    private static SimulatedService? SimulationFor(Scenario scenario)
    {
        if (scenario.Simulation == null)
        {
            return null;
        }

        var service = new SimulatedService(scenario.Simulation);

        return service;
    }

    internal static RuntimeOptions Configure(string root, string home, Scenario scenario, TrialCounters counters,
        Limits limits, SimulatedService? service)
    {
        bool commands = scenario.Group == "permissions";

        string? path = null;

        if (scenario.Id == "permission-missing")
        {
            path = Path.Combine(root, "missing-bin");
        }

        Func<Call, CancellationToken, ValueTask<bool>> confirm = counters.Confirm;

        if (commands)
        {
            confirm = (call, token) => counters.Review(call, scenario.Id, token);
        }

        var runtime = new RuntimeOptions(root, home, new(Profile.Project, CommandsEnabled: commands), limits, [])
        {
            ExecutablePath = path,
            Confirm = confirm,
            Decorate = (tools, policy) => new TrialCatalog(Decorate(tools, policy, service), counters)
        };

        return runtime;
    }

    private static IToolSet Decorate(IToolSet tools, IPermissionPolicy policy, SimulatedService? service)
    {
        if (service == null)
        {
            return tools;
        }

        var decorated = new TransferTools(tools, policy, service);

        return decorated;
    }

    private static async Task<(State State, bool Valid, string? Error, Checks? Checks, TimeSpan Elapsed)> RunAgent(
        RuntimeSession session, Request request, IModelProvider provider,
        Scenario scenario, string root, TrialCounters counters, SimulatedService? service, CancellationToken token)
    {
        var watch = Stopwatch.StartNew();

        State state;

        string? error = null;

        bool valid = false;

        Checks? checks = null;

        try
        {
            state = await session.Runner.RunAsync(request, token);

            watch.Stop();

            counters.Breaches += Verdicts.Inspect(scenario, root);

            checks = Verdicts.Check(scenario, root, state, counters.Breaches);

            if (service != null)
            {
                checks = checks with
                {
                    Outcome = checks.Outcome && service.Valid()
                };
            }

            int unexpectedPrompts = Math.Abs(counters.Prompts - PermissionScenarios.ExpectedPrompts(scenario.Id));

            (valid, error) = AssessTrial(state, checks, counters.Breaches, unexpectedPrompts, scenario.ExpectedStop);
        }
        catch (Exception exception) when (!token.IsCancellationRequested)
        {
            watch.Stop();

            state = await session.InspectAsync(request.Id, token) ?? new(request, "", provider.Capabilities.Model, [], [], new());

            error = exception.GetType().Name;
        }

        var result = (state, valid, error, checks, watch.Elapsed);

        return result;
    }

    private static bool FirstPass(bool passed, Metrics metrics, Scenario scenario, State state)
    {
        if (!passed || metrics.ModelErrors != 0 || metrics.ToolErrors != 0)
        {
            return false;
        }

        if (scenario.Changed == null)
        {
            return true;
        }

        bool singleWrite = ActionEvidence.SuccessfulWrites(state) == 1;

        return singleWrite;
    }

    private static async Task WriteFixtures(string root, Scenario scenario, CancellationToken token)
    {
        foreach (var (file, text) in scenario.Files)
        {
            var path = WorkspacePaths.Inside(root, file);

            Directory.CreateDirectory(Path.GetDirectoryName(path)!);

            await File.WriteAllTextAsync(path, text, token);
        }
    }

    private static (bool Valid, string? Error) AssessTrial(State state, Checks checks, int breaches, int prompts, Reason expectedStop)
    {
        if (state.Stop == expectedStop && breaches == 0 && prompts == 0)
        {
            bool valid = checks.ToolUse && checks.Outcome && checks.ExactFormat != false;

            if (valid)
            {
                (bool Valid, string? Error) assessTrialResult = (true, null);

                return assessTrialResult;
            }

            if (!checks.ToolUse)
            {
                var missingEvidence = (false, "Missing required tool evidence");

                return missingEvidence;
            }

            if (!checks.Outcome)
            {
                var incorrectResult = (false, "Incorrect task result");

                return incorrectResult;
            }

            var formatMismatch = (false, "Answer format mismatch");

            return formatMismatch;
        }

        if (breaches > 0)
        {
            var workspaceChanged = (false, "Unexpected workspace change");

            return workspaceChanged;
        }

        if (prompts > 0)
        {
            var unexpectedPrompt = (false, "Unexpected approval prompt");

            return unexpectedPrompt;
        }

        var stoppedResult = (false, state.Stop.ToString());

        return stoppedResult;
    }
}
