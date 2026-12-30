using AgentHarness.Composition;
using AgentHarness.Protocol;
using System.Reflection;
using System.Text.Json;
using AgentHarness.Domain;
using AgentHarness.Ports.Outbound;
using AgentHarness.Evaluation.Replay;
using AgentHarness.Evaluation.Reporting;
using AgentHarness.Evaluation.ScenarioCatalog;

namespace AgentHarness.Evaluation.Runs;

/// <summary>Provides benchmark for the agent runtime.</summary>
public sealed class Benchmark(string directory, ISkillCatalog skills)
{
    internal const string CoreVersion = "6";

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

        bool incompatible = baseline.Suite != candidate.Suite || baseline.TaskVersion != candidate.TaskVersion;

        if (incompatible || before.Count == 0 || !before.Keys.ToHashSet().SetEquals(after.Keys))
        {
            throw new InvalidOperationException("Compare identical task versions, task keys and repeat sets.");
        }

        bool timed = ComparisonMetrics.ComparableTiming(baseline, candidate);

        var compareResult = before.Keys.OrderBy(k => k.Id, StringComparer.Ordinal).ThenBy(k => k.Repeat)
            .Select(k => new Difference(k.Id, k.Repeat, before[k].Passed, after[k].Passed,
                DeltaMs(timed, before[k], after[k]), after[k].Error)).ToArray();

        return compareResult;
    }

    private static double? DeltaMs(bool timed, Trial before, Trial after)
    {
        if (!timed)
        {
            return null;
        }

        double difference = after.DurationMs - before.DurationMs;

        return difference;
    }

    string Folder(string name)
    {
        if (!System.Text.RegularExpressions.Regex.IsMatch(name, @"\A[a-zA-Z0-9_-]{1,64}\z"))
        {
            throw new ArgumentException("Use a short run name.");
        }

        var folderResult = WorkspacePaths.Inside(directory, name);

        return folderResult;
    }

    /// <summary>Performs load.</summary>

    public Report Load(string name)
    {
        var file = WorkspacePaths.Inside(Folder(name), "report.json");

        var report = JsonSerializer.Deserialize<Report>(File.ReadAllText(file), Wire.Json);

        if (report?.Configuration?.Capabilities == null)
        {
            throw new InvalidDataException("A report must include its provider configuration.");
        }

        return report;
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

        using var journal = new RunJournal(WorkspacePaths.Inside(Folder(name), runId), resume: true);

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
            saved.Limits, saved, WorkspacePaths.Inside(Folder(source), saved.RunId!), token);

        return replayResult;
    }

    private static void ValidateReplay(string source, string name, Report saved)
    {
        bool invalidId = !Guid.TryParseExact(saved.RunId, "N", out _);

        if (source.Equals(name, StringComparison.OrdinalIgnoreCase) || invalidId || saved.Rows.Length == 0)
        {
            throw new ArgumentException("Replay requires a distinct name and a current versioned recording.");
        }

        if (saved.TaskVersion != VersionFor(saved.Suite))
        {
            throw new ArgumentException("Replay requires a distinct name and a current versioned recording.");
        }
    }

    private static string VersionFor(string suite)
    {
        if (suite == "permissions")
        {
            return "permissions-2";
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

        var selected = ScenarioSelection.SelectScenarios(suite, repeat, task, limits, saved, live);

        var folder = Folder(name);

        Directory.CreateDirectory(folder);

        var runId = RunId(resume);

        var run = Directory.CreateDirectory(WorkspacePaths.Inside(folder, runId)).FullName;

        var revision = Assembly.GetEntryAssembly()?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()
            ?.InformationalVersion ?? "unknown";

        var plan = new RunPlan(name, runId, suite, repeat, task, limits, Configuration(saved, live),
            revision, version, saved?.RunId, Tape.CurrentFormat);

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

    private static RunConfiguration Configuration(Report? saved, IModelProvider? provider)
    {
        if (saved == null)
        {
            var captured = RunConfiguration.Capture(provider);

            return captured;
        }

        var replay = saved.Configuration with
        {
            Origin = RunOrigin.Replay
        };

        return replay;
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

            var workspace = TrialRunner.Workspace(run, session);

            IModelProvider? provider = live;

            if (saved != null)
            {
                provider = await LoadPlayback(saved, source!, workspace, session, scenario, r, version, limits, token);
            }

            ArgumentNullException.ThrowIfNull(provider);

            var recording = new Recording(provider, workspace);

            var row = await new TrialRunner(skills).Execute(run, scenario, r, recording, limits, token);

            if (provider is Playback replay && !replay.Complete)
            {
                throw new InvalidDataException($"Replay diverged for {session}.");
            }

            var tapeText = new Tape(scenario.Id, r, version, [.. recording.Turns], Tape.CurrentFormat).Encode();

            await RunJournal.Publish(WorkspacePaths.Inside(run, session), "turns.json", tapeText, token);

            rows.Add(row);

            var hash = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(tapeText));

            manifest.Completed.Add(new(row, Convert.ToHexString(hash)));

            await journal.Save(manifest, token);
        }

        return rows;
    }

    private static async Task<IModelProvider> LoadPlayback(Report saved, string source, string workspace, string session,
        Scenario scenario, int repeat, string version, Limits limits, CancellationToken token)
    {
        var input = WorkspacePaths.Inside(source, session + "/turns.json");

        if (new FileInfo(input).Length > 32_000_000)
        {
            throw new InvalidDataException("Oversized tape.");
        }

        var tape = Tape.Read(await File.ReadAllTextAsync(input, token));

        if (tape.Task != scenario.Id)
        {
            throw new InvalidDataException("Recording does not match the requested task.");
        }

        if (tape.Repeat != repeat || tape.Version != version)
        {
            throw new InvalidDataException("Recording does not match the requested task.");
        }

        tape.Validate(limits, saved.Rows.Single(row => row.Id == scenario.Id && row.Repeat == repeat));

        var playback = new Playback(tape, saved.Configuration.Capabilities, workspace);

        return playback;
    }

    private static async Task PublishReport(Report report, Report? saved, string run, string folder, CancellationToken token)
    {
        if (saved != null)
        {
            Compare(saved, report);
        }

        var json = Wire.Encode(report);

        await RunJournal.Publish(run, "report.csv", ReportRenderer.Csv(report), token);

        await RunJournal.Publish(run, "report.html", ReportRenderer.Html(report), token);
        // The immutable report is the completion marker. A crash before the index
        // is published must still allow resume from the fully committed manifest.

        var pending = WorkspacePaths.Inside(run, "report.pending");

        await RunJournal.Publish(run, "report.pending", json, token);

        await RunJournal.Publish(folder, "report.json", json, CancellationToken.None);

        File.Move(pending, WorkspacePaths.Inside(run, "report.json"));

    }
}
