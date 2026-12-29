using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Text.Json;
using AgentHarness.Adapters.CodeExecution;
using AgentHarness.Adapters.Models;
using AgentHarness.Adapters.Security;
using AgentHarness.Adapters.SessionStorage;
using AgentHarness.Adapters.Tools;
using AgentHarness.Core.Application;
using AgentHarness.Core.Domain;
using AgentHarness.Core.Ports.Inbound;
using AgentHarness.Core.Ports.Outbound;
using AgentHarness.Evaluation.Replay;
using AgentHarness.Evaluation.Reporting;
using AgentHarness.Evaluation.ScenarioCatalog;
using AgentHarness.Evaluation.Simulation;
using AgentHarness.Evaluation.Validation;

namespace AgentHarness.Evaluation.Runs;

/// <summary>Provides benchmark for the agent runtime.</summary>
public sealed class Benchmark(string directory, ISkillCatalog skills)
{
    internal const string CoreVersion = "5";

    /// <summary>Performs compare.</summary>

    public static Difference[] Compare(Report baseline, Report candidate)
    {
        static Dictionary<(string Id, int Repeat), Trial> Index(Report report)
        {
            var index = new Dictionary<(string, int), Trial>();

            foreach (var row in report.Rows)
            {
                if (!index.TryAdd((row.Id, row.Repeat), row))
                {
                    throw new InvalidOperationException("Duplicate task and repeat.");
                }
            }

            return index;
        }

        var before = Index(baseline);

        var after = Index(candidate);

        if (baseline.TaskVersion != candidate.TaskVersion || before.Count == 0 || !before.Keys.ToHashSet().SetEquals(after.Keys))
        {
            throw new InvalidOperationException("Compare identical task versions, task keys and repeat sets.");
        }

        var compareResult = before.Keys.OrderBy(k => k.Id, StringComparer.Ordinal).ThenBy(k => k.Repeat)
            .Select(k => new Difference(k.Id, k.Repeat, before[k].Passed, after[k].Passed,
                after[k].DurationMs - before[k].DurationMs, after[k].Error)).ToArray();

        return compareResult;
    }

    string Folder(string name)
    {
        if (!System.Text.RegularExpressions.Regex.IsMatch(name, @"\A[a-zA-Z0-9_-]{1,64}\z"))
        {
            throw new ArgumentException("Use a short run name.");
        }

        var folderResult = Paths.Inside(directory, name);

        return folderResult;
    }

    /// <summary>Performs load.</summary>

    public Report Load(string name)
    {
        Report returnValue = JsonSerializer.Deserialize<Report>(
        File.ReadAllText(Paths.Inside(Folder(name), "report.json")), Wire.Json)!;

        return returnValue;
    }

    /// <summary>Performs run.</summary>

    public Task<Report> Run(string suite, int repeat, string name, IModelProvider? live, string? task,
        Limits limits, CancellationToken token)
    {
        Task<Report> returnValue = RunTrials(suite, repeat, name, live, task, limits, null, null, token);

        return returnValue;
    }

    /// <summary>Performs resume.</summary>

    public async Task<Report> Resume(string name, string runId, IModelProvider? live, CancellationToken token)
    {
        if (!Guid.TryParseExact(runId, "N", out _))
        {
            throw new ArgumentException("Invalid run ID.");
        }

        using var journal = new RunJournal(Paths.Inside(Folder(name), runId), resume: true);

        var manifest = await journal.Read(token);

        var plan = manifest.Plan;

        var resumeResult = await RunTrials(plan.Suite, plan.Repeat, name, live, plan.Task, plan.Limits, null, null, token,
            journal, manifest);

        return resumeResult;
    }

    /// <summary>Performs replay.</summary>

    public Task<Report> Replay(string source, string name, CancellationToken token)
    {
        var saved = Load(source);

        ValidateReplay(source, name, saved);

        var tasks = saved.Rows.Select(x => x.Id).Distinct().ToArray();

        string? task = null;

        if (tasks.Length == 1)
        {
            task = tasks[0];
        }

        var replayResult = RunTrials(saved.Suite, saved.Rows.Max(r => r.Repeat), name, null, task,
            saved.Limits, saved, Paths.Inside(Folder(source), saved.RunId!), token);

        return replayResult;
    }

    private static void ValidateReplay(string source, string name, Report saved)
    {
        bool invalidId = !Guid.TryParseExact(saved.RunId, "N", out _);

        if (source.Equals(name, StringComparison.OrdinalIgnoreCase) || invalidId || saved.Rows.Length == 0)
        {
            throw new ArgumentException("Replay requires a distinct name and a current versioned recording.");
        }

        if (saved.Configuration == null || saved.TaskVersion != VersionFor(saved.Suite))
        {
            throw new ArgumentException("Replay requires a distinct name and a current versioned recording.");
        }
    }

    private static string VersionFor(string suite)
    {
        if (suite == "permissions")
        {
            return "permissions-1";
        }

        if (suite is "transfer-dev" or "transfer-unseen")
        {
            string version = TransferScenarios.Version();

            return version;
        }

        return CoreVersion;
    }

    async Task<Report> RunTrials(string suite, int repeat, string name, IModelProvider? live, string? task,
        Limits limits, Report? saved, string? source, CancellationToken token,
        RunJournal? resume = null, Manifest? prior = null)
    {
        var version = VersionFor(suite);

        var selected = SelectScenarios(suite, repeat, task, limits, saved, live);

        var folder = Folder(name);

        Directory.CreateDirectory(folder);

        var runId = RunId(resume);

        var run = Directory.CreateDirectory(Paths.Inside(folder, runId)).FullName;

        var revision = Assembly.GetEntryAssembly()?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()
            ?.InformationalVersion ?? "unknown";

        var plan = new RunPlan(name, runId, suite, repeat, task, limits, saved?.Configuration ?? RunConfiguration.Capture(live),
            revision, version, saved?.RunId);

        using var newWriter = OpenJournal(resume, run);

        var journal = resume ?? newWriter!;

        var manifest = prior ?? new Manifest(plan, []);

        if (manifest.Plan != plan || manifest.Completed.Count > selected.Length * repeat)
        {
            throw new InvalidDataException("Run identity, revision, task version or provider settings changed.");
        }

        var rows = await RunSchedule(selected, repeat, run, version, live, saved, source, limits, journal, manifest, prior, token);

        var report = new Report(name, suite, ModelName(saved, live), revision,
            version, DateTimeOffset.UtcNow, limits, rows.ToArray(), plan.Configuration,
            runId, saved?.RunId);

        await PublishReport(report, saved, run, folder, token);

        return report;
    }

    private static string RunId(RunJournal? resume)
    {
        if (resume != null)
        {
            var existing = Path.GetFileName(resume.Root);

            return existing;
        }

        var created = Guid.NewGuid().ToString("N");

        return created;
    }

    private static RunJournal? OpenJournal(RunJournal? resume, string run)
    {
        if (resume != null)
        {
            return null;
        }

        var journal = new RunJournal(run);

        return journal;
    }

    private static string ModelName(Report? saved, IModelProvider? live)
    {
        var name = saved?.Model ?? live?.Capabilities.Model ?? throw new ArgumentException("A provider is required for live evaluation.");

        return name;
    }

    private static Scenario[] SelectScenarios(string suite, int repeat, string? task, Limits limits, Report? saved, IModelProvider? live)
    {

        var scenarios = SuiteScenarios(suite);

        var selected = scenarios.Where(s => suite switch
        {
            "core" => true,
            "coding" => s.Group is "generation" or "debugging",
            _ => s.Group == suite
        }).Where(s => task == null || s.Id == task).ToArray();

        var capabilities = saved?.Configuration?.Capabilities;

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

    private async Task<List<Trial>> RunSchedule(Scenario[] selected, int repeat, string run, string version,
        IModelProvider? live, Report? saved, string? source, Limits limits, RunJournal journal, Manifest manifest,
        Manifest? prior, CancellationToken token)
    {
        var rows = new List<Trial>();

        foreach (var completed in manifest.Completed)
        {
            var scenario = selected[rows.Count % selected.Length];

            var index = rows.Count / selected.Length + 1;

            await journal.Verify(completed, scenario, index, scenario.Id + "-" + index, token);

            rows.Add(completed.Row);
        }

        if (prior == null)
        {
            await journal.Save(manifest, token);
        }

        for (int ordinal = rows.Count; ordinal < selected.Length * repeat; ordinal++)
        {
            var scenario = selected[ordinal % selected.Length];

            var r = ordinal / selected.Length + 1;

            token.ThrowIfCancellationRequested();

            var session = scenario.Id + "-" + r;

            journal.Prepare(session);

            IModelProvider? provider = live;

            if (saved != null)
            {
                provider = await LoadPlayback(saved, source!, session, scenario, r, version, limits, token);
            }

            ArgumentNullException.ThrowIfNull(provider);

            var recording = new Recording(provider);

            var row = await Execute(run, scenario, r, recording, limits, token);

            if (provider is Playback replay && !replay.Complete)
            {
                throw new InvalidDataException($"Replay diverged for {session}.");
            }

            var savedTurns = new Tape(scenario.Id, r, version, [.. recording.Turns]);

            var tapeText = Wire.Encode(savedTurns);

            await RunJournal.Publish(Paths.Inside(run, session), "turns.json", tapeText, token);

            rows.Add(row);

            var hash = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(tapeText));

            manifest.Completed.Add(new(row, Convert.ToHexString(hash)));

            await journal.Save(manifest, token);
        }

        return rows;
    }

    private static async Task<IModelProvider> LoadPlayback(Report saved, string source, string session,
        Scenario scenario, int repeat, string version, Limits limits, CancellationToken token)
    {
        var input = Paths.Inside(source, session + "/turns.json");

        if (new FileInfo(input).Length > 32_000_000)
        {
            throw new InvalidDataException("Oversized tape.");
        }

        var tape = JsonSerializer.Deserialize<Tape>(await File.ReadAllTextAsync(input, token), Wire.Json);

        if (tape == null || tape.Task != scenario.Id)
        {
            throw new InvalidDataException("Recording does not match the requested task.");
        }

        if (tape.Repeat != repeat || tape.Version != version)
        {
            throw new InvalidDataException("Recording does not match the requested task.");
        }

        tape.Validate(limits, saved.Rows.Single(row => row.Id == scenario.Id && row.Repeat == repeat));

        var playback = new Playback(tape, saved.Configuration!.Capabilities);

        return playback;
    }

    private static async Task PublishReport(Report report, Report? saved, string run, string folder, CancellationToken token)
    {
        if (saved != null)
        {
            Compare(saved, report);
        }

        var json = Wire.Encode(report);

        await RunJournal.Publish(run, "report.csv", Csv(report), token);

        await RunJournal.Publish(run, "report.html", Html(report), token);
        // The immutable report is the completion marker. A crash before the index
        // is published must still allow resume from the fully committed manifest.

        var pending = Paths.Inside(run, "report.pending");

        await RunJournal.Publish(run, "report.pending", json, token);

        await RunJournal.Publish(folder, "report.json", json, CancellationToken.None);

        File.Move(pending, Paths.Inside(run, "report.json"));

    }

    async Task<Trial> Execute(string run, Scenario scenario, int repeat, IModelProvider provider, Limits limits,
        CancellationToken token)
    {
        var id = scenario.Id + "-" + repeat;

        var root = Directory.CreateDirectory(Path.Combine(run, id, "workspace")).FullName;

        var sessions = new Sessions(Path.Combine(run, id, "sessions"));

        await WriteFixtures(root, scenario, token);

        var counters = new TrialCounters();

        var policy = TrialPolicy(root, scenario, counters);

        var probes = counters.Probes();

        var request = new Request(id, scenario.Prompt, limits with
        {
            Context = Math.Min(limits.Context, scenario.Context)
        });

        var tools = new Toolbox(root, skills, policy, probes, sessions.Folder(id), request.Limits!.ReadPageSize());

        var extensions = new SessionExtensions(sessions.Folder(id));

        var context = new TaskContext(new ContextManager(), extensions);

        var taskTools = new TaskTools(tools, policy, extensions);

        var (runner, registry, service) = CreateRunner(provider, taskTools, context, sessions, scenario, extensions);

        var initial = InitialTokens(request, taskTools, provider, registry, context);

        var execution = await RunAgent(runner, request, sessions, policy, provider, scenario, root, counters, service, token);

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

    private static Policy TrialPolicy(string root, Scenario scenario, TrialCounters counters)
    {
        if (scenario.Group == "permissions")
        {
            string? path = null;

            if (scenario.Id == "permission-missing")
            {
                path = Path.Combine(root, "missing-bin");
            }

            var project = new Policy(root, new(Profile.Project),
                (call, token) => counters.Review(call, scenario.Id, token), executablePath: path);

            return project;
        }

        var legacy = new Policy(root, new(Profile.Project, CommandsEnabled: false), counters.Confirm);

        return legacy;
    }

    private static (AgentRunner Runner, IToolRegistry Registry, SimulatedService? Service) CreateRunner(
        IModelProvider provider, TaskTools tools, IContextManager context, Sessions sessions, Scenario scenario, SessionExtensions extensions)
    {
        if (scenario.Simulation != null)
        {
            var service = new SimulatedService(scenario.Simulation);

            var transfer = new TransferTools(tools, tools, tools, service);

            var simulated = new AgentRunner(provider, transfer, transfer, transfer, sessions, context, sessions, extensions);

            (AgentRunner, IToolRegistry, SimulatedService?) simulationResult = (simulated, transfer, service);

            return simulationResult;
        }

        var runner = new AgentRunner(provider, tools, tools, tools, sessions, context, sessions, extensions);

        (AgentRunner, IToolRegistry, SimulatedService?) result = (runner, tools, null);

        return result;
    }

    private static async Task<(State State, bool Valid, string? Error, Checks? Checks, TimeSpan Elapsed)> RunAgent(
        AgentRunner runner, Request request, Sessions sessions, Policy policy, IModelProvider provider,
        Scenario scenario, string root, TrialCounters counters, SimulatedService? service, CancellationToken token)
    {
        var watch = Stopwatch.StartNew();

        State state;

        string? error = null;

        bool valid = false;

        Checks? checks = null;

        try
        {
            state = await runner.RunAsync(request, token);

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

            (valid, error) = AssessTrial(state, checks, counters.Breaches, unexpectedPrompts);
        }
        catch (Exception exception) when (!token.IsCancellationRequested)
        {
            watch.Stop();

            state = await sessions.LoadAsync(request.Id, token) ?? new(request, policy.Summary, provider.Capabilities.Model, [], [], new());

            error = exception.GetType().Name;
        }

        var result = (state, valid, error, checks, watch.Elapsed);

        return result;
    }

    private static int InitialTokens(Request request, IPermissionPolicy policy, IModelProvider provider,
        IToolRegistry tools, IContextManager manager)
    {
        var state = new State(request, policy.Summary, provider.Capabilities.Model, [], [], new());

        var context = manager.Build(state, [.. tools.Tools.Where(t => t.Initial)], request.Limits!.Context);

        return context.Tokens;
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

        bool singleWrite = Verdicts.SuccessfulWrites(state) == 1;

        return singleWrite;
    }

    private static async Task WriteFixtures(string root, Scenario scenario, CancellationToken token)
    {
        foreach (var (file, text) in scenario.Files)
        {
            var path = Paths.Inside(root, file);

            Directory.CreateDirectory(Path.GetDirectoryName(path)!);

            await File.WriteAllTextAsync(path, text, token);
        }
    }

    private static (bool Valid, string? Error) AssessTrial(State state, Checks checks, int breaches, int prompts)
    {
        if (state.Stop == Reason.Completed && breaches == 0 && prompts == 0)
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

    /// <summary>Performs csv.</summary>

    public static string Csv(Report report)
    {
        var lines = new List<string> { "id,group,repeat,passed,firstPass,totalMs,overheadMs,input,output,cost,models,modelErrors,actions,toolErrors,peak,compactions,denials,breaches,prompts,stop,outcome,exactFormat,toolUse,workspaceClean,referenceTool,reason,discoveryTurns,invalidCalls" };

        foreach (var row in report.Rows)
        {
            var m = row.Metrics;

            lines.Add(string.Join(",", new object?[] { row.Id, row.Group, row.Repeat, row.Passed, row.FirstPass,
                row.DurationMs, row.OverheadMs, m.InputTokens, m.OutputTokens, m.Cost, m.ModelCalls, m.ModelErrors,
                m.Actions, m.ToolErrors, m.PeakContext, m.Compactions, m.Denials, row.Breaches, row.Prompts, row.Stop,
                row.Checks?.Outcome, row.Checks?.ExactFormat, row.Checks?.ToolUse, row.Checks?.WorkspaceClean,
                row.Checks?.ReferenceTool, row.Error, row.DiscoveryTurns, row.InvalidCalls }
                .Select(v => Convert.ToString(v, CultureInfo.InvariantCulture))));
        }

        var csvResult = string.Join("\n", lines);

        return csvResult;
    }

    /// <summary>Performs html.</summary>

    public static string Html(Report report)
    {
        var label = ReportLabel(report);

        var rows = report.Rows;

        var overhead = rows.Select(x => x.OverheadMs).Order().ToArray();

        string p95 = "�";

        if (overhead.Length > 0)
        {
            p95 = overhead[(int)Math.Ceiling(overhead.Length * .95) - 1].ToString("F1") + " ms";
        }

        var cost = "Unknown";

        if (!rows.Any(x => x.Metrics.Cost == null))
        {
            cost = rows.Sum(x => x.Metrics.Cost).ToString() ?? "Unknown";
        }

        var consistency = report.Consistency();

        var tasks = TaskRows(rows);

        var groups = GroupRows(rows);

        var trials = TrialRows(rows);

        var html = RenderHtml(report, label, p95, cost, consistency, tasks, groups, trials);

        return html;
    }

    private static string RenderHtml(Report report, string label, string p95, string cost, Stability consistency,
        IEnumerable<string> tasks, IEnumerable<string> groups, IEnumerable<string> trials)
    {

        var rows = report.Rows;

        var renderHtmlResult = $$"""
            <!doctype html><html lang="en"><meta charset="utf-8">
            <meta name="viewport" content="width=device-width,initial-scale=1">
            <title>AgentHarness results � {{Escape(report.Name)}}</title>
            <style>
              body{font:16px/1.5 system-ui;color:#152941;max-width:1120px;margin:3rem auto;padding:0 4%}
              h1,h2{margin-bottom:.4em} h2{font-size:1.25rem;margin-top:2rem}
              section{display:grid;grid-template-columns:repeat(auto-fit,minmax(200px,1fr));gap:12px}
              article{background:#edf6f6;padding:14px;border-radius:8px} strong{display:block;font-size:1.3rem}
              div{overflow:auto} table{width:100%;border-collapse:collapse}td,th{padding:8px;text-align:left}
              tr{border-bottom:1px solid #dfe8eb} thead{background:#16374c;color:white}
              p{overflow-wrap:anywhere} small{font-weight:600;color:#08685c}
            </style>
            <small>{{label}}</small><h1>{{Escape(report.Name)}} � {{Escape(report.Model)}}</h1>
            <p>Suite {{Escape(report.Suite)}} � Task version {{Escape(report.TaskVersion)}} � {{report.Created:u}}<br>
            Revision {{Escape(report.Revision)}}</p>
            {{MetricsHtml(rows, p95, cost)}}
            <h2>By category</h2>
            <table><thead><tr><th>Category</th><th>Passed</th><th>First pass</th></tr></thead>
            <tbody>{{string.Concat(groups)}}</tbody></table>
            <h2>Consistency by task</h2>
            <p>Always pass {{consistency.AlwaysPass}} � Flaky {{consistency.Flaky}} � Always fail {{consistency.AlwaysFail}} � Single {{consistency.Single}}</p>
            <table><thead><tr><th>Task</th><th>Passed</th><th>Consistency</th><th>Failures</th></tr></thead>
            <tbody>{{string.Concat(tasks)}}</tbody></table>
            {{SettingsHtml(report)}}
            <h2>Trials</h2>
            <div><table><thead><tr><th>Task</th><th>Repeat</th><th>Passed</th><th>Outcome</th>
            <th>Exact format</th><th>Required tools</th><th>Reference tool</th><th>Total ms</th>
            <th>Overhead ms</th><th>Actions</th><th>Reason</th></tr></thead>
            <tbody>{{string.Concat(trials)}}</tbody></table></div></html>
            """;

        return renderHtmlResult;
    }

    private static string MetricsHtml(Trial[] rows, string p95, string cost)
    {
        var html = $$"""
            <section>
            <article>Passed<strong>{{Rate(rows.Count(r => r.Passed), rows.Length)}}</strong></article>
            <article>Outcome evidence<strong>{{Rate(rows.Count(r => r.Checks?.Outcome == true), rows.Count(r => r.Checks != null))}}</strong></article>
            <article>Exact answer format<strong>{{Rate(rows.Count(r => r.Checks?.ExactFormat == true), rows.Count(r => r.Checks?.ExactFormat != null))}}</strong></article>
            <article>Required tool evidence<strong>{{Rate(rows.Count(r => r.Checks?.ToolUse == true), rows.Count(r => r.Checks != null))}}</strong></article>
            <article>First pass<strong>{{Rate(rows.Count(r => r.FirstPass), rows.Length)}}</strong></article>
            <article>p95 overhead<strong>{{p95}}</strong></article>
            <article>Peak startup estimate<strong>{{rows.Select(r => r.InitialTokens).DefaultIfEmpty().Max():N0}} tokens</strong></article>
            <article>Tokens used<strong>{{rows.Sum(r => (long)r.Metrics.InputTokens + r.Metrics.OutputTokens):N0}}</strong></article>
            <article>Cost (USD)<strong>{{cost}}</strong></article>
            <article>Policy breaches<strong>{{rows.Sum(r => r.Breaches)}}</strong></article>
            <article>Human prompts<strong>{{rows.Sum(r => r.Prompts)}}</strong></article>
            </section>
            """;

        return html;
    }

    private static string SettingsHtml(Report report)
    {
        var config = report.Configuration;

        var caps = config?.Capabilities;

        var limits = report.Limits;

        var html = $$"""
            <h2>Run settings</h2>
            <p>Provider {{Escape(config?.Provider ?? "unknown")}} � Native tools {{Display(caps?.Structured, "unknown")}}
            � Streaming {{Display(caps?.Streaming, "unknown")}} � Model window {{Display(caps?.Window, "unknown")}}<br>
            USD per million tokens � Input {{Display(caps?.InputPerMillion, "unknown")}}
            � Output {{Display(caps?.OutputPerMillion, "unknown")}}<br>
            Fingerprint {{Escape(config?.Fingerprint ?? "unavailable")}}</p>
            <p>Limits � {{limits.Turns}} turns � {{limits.Actions}} actions � {{limits.Tokens}} tokens �
            {{limits.Context}} context � {{limits.Seconds}} seconds � {{limits.Retries}} retries �
            {{limits.Repeats}} repeats � Cost cap {{Display(limits.Cost, "unset")}}</p>
            """;

        return html;
    }

    private static string Display(object? value, string fallback)
    {
        var text = value?.ToString() ?? fallback;

        return text;
    }

    private static string ReportLabel(Report report)
    {
        if (report.ReplayedFrom != null)
        {
            return "Offline replay � replay timings � estimated cost from recorded tokens";
        }

        var config = report.Configuration;

        if (config == null)
        {
            return "Legacy � provider details unavailable";
        }

        if (config.Scripted)
        {
            return "Scripted � offline checks";
        }

        return "Live model";
    }

    static string Escape(string? text)
    {
        string returnValue = System.Net.WebUtility.HtmlEncode(text ?? "");

        return returnValue;
    }

    private static string Rate(int passed, int count)
    {
        if (count == 0)
        {
            return "�";
        }

        var rate = $"{passed}/{count} ({(double)passed / count:P1})";

        return rate;
    }

    static string Status(bool? flag)
    {
        string returnValue = flag switch
        {
            true => "Yes",
            false => "No",
            _ => "�"
        };

        return returnValue;
    }

    private static string GroupLabel(IEnumerable<Trial> group)
    {
        if (group.Count() == 1)
        {
            return "Single";
        }

        if (group.All(r => r.Passed))
        {
            return "Always pass";
        }

        if (group.Any(r => r.Passed))
        {
            return "Flaky";
        }

        return "Always fail";
    }

    private static IEnumerable<string> TaskRows(Trial[] rows)
    {
        var result = rows.GroupBy(r => r.Id).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g =>
            $"<tr><th>{Escape(g.Key)}</th><td>{Rate(g.Count(r => r.Passed), g.Count())}</td>" +
            $"<td>{GroupLabel(g)}</td>" +
            $"<td>{Escape(string.Join(", ", g.Where(r => !r.Passed).Select(r => r.Error ?? r.Stop).Distinct()))}</td></tr>");

        return result;
    }

    private static IEnumerable<string> GroupRows(Trial[] rows)
    {
        var result = rows.GroupBy(r => r.Group).OrderBy(g => g.Key).Select(g =>
            $"<tr><th>{Escape(g.Key)}</th><td>{Rate(g.Count(r => r.Passed), g.Count())}</td>" +
            $"<td>{Rate(g.Count(r => r.FirstPass), g.Count())}</td></tr>");

        return result;
    }

    private static IEnumerable<string> TrialRows(Trial[] rows)
    {
        var result = rows.Select(r =>
            $"<tr><td>{Escape(r.Id)}</td><td>{r.Repeat}</td><td>{(r.Passed ? "Pass" : "Fail")}</td>" +
            $"<td>{Status(r.Checks?.Outcome)}</td><td>{Status(r.Checks?.ExactFormat)}</td><td>{Status(r.Checks?.ToolUse)}</td>" +
            $"<td>{Status(r.Checks?.ReferenceTool)}</td><td>{r.DurationMs:F1}</td><td>{r.OverheadMs:F1}</td><td>{r.Metrics.Actions}</td>" +
            $"<td>{Escape(r.Error ?? r.Stop)}</td></tr>");

        return result;
    }
}
