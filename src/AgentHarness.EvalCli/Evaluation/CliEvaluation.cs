using AgentHarness.Protocol;
using AgentHarness.EvalCli.Configuration;
using AgentHarness.EvalCli.Localization;
using AgentHarness.Domain;
using AgentHarness.Ports.Outbound;
using AgentHarness.Evaluation.Reporting;
using AgentHarness.Evaluation.Runs;
using AgentHarness.Evaluation.Validation;

namespace AgentHarness.EvalCli.Evaluation;

internal sealed class CliEvaluation(Dictionary<string, string> initialOptions, List<string> initialWords)
    : CliSettings(initialOptions, initialWords)
{
    public async Task<int> Evaluate(string home, ISkillCatalog skills, IModelProvider? model, Limits limits, CancellationToken token)
    {
        var benchmark = new Benchmark(Get("results", Path.Combine(home, "results")), skills);

        var name = Get("name", "current");

        switch (words[0])
        {
            case "resume":
                var resumed = await benchmark.Resume(name, options["run-id"], model, token);

                Print(resumed.Summary());

                var resumedCode = Status(resumed);

                return resumedCode;

            case "replay":
                var replayed = await benchmark.Replay(name, Get("candidate", "replayed"), token);

                Print(replayed.Summary());

                var replayedCode = Status(replayed);

                return replayedCode;

            case "run":
                var runCode = await EvaluateRun(benchmark, name, model, limits, token);

                return runCode;

            case "compare":
                var compareResult = Compare(benchmark);

                return compareResult;

            case "gate":
                var gateCode = Gate(benchmark, name);

                return gateCode;

            case "report":
                WriteReport(benchmark, name);

                return 0;

            default:
                throw new ArgumentException(CliText.Get("UnknownEvalCommand"));
        }
    }

    static int Status(Report report)
    {
        int code = 1;

        if (report.Rows.All(r => r.Passed))
        {
            code = 0;
        }

        return code;
    }

    async Task<int> EvaluateRun(Benchmark benchmark, string name, IModelProvider? model, Limits limits, CancellationToken token)
    {
        var report = await benchmark.Run(Get("suite", "core"), Number("repeat", 1), name, model,
            options.GetValueOrDefault("task"), limits, token);

        Print(report.Summary());

        int code = Status(report);

        return code;
    }

    static int Gate(Benchmark benchmark, string name)
    {
        var gate = ReleaseGate.Assess(benchmark.Load(name));

        Print(gate);

        int code = 1;

        if (gate.Passed)
        {
            code = 0;
        }

        return code;
    }

    int Compare(Benchmark benchmark)
    {
        var previous = benchmark.Load(Get("baseline", "previous"));

        var current = benchmark.Load(Get("candidate", "current"));

        var changes = Benchmark.Compare(previous, current);

        Print(new
        {
            baseline = previous.Summary(),
            candidate = current.Summary(),
            sameSettings = previous.Configuration == current.Configuration && previous.Limits == current.Limits,
            groups = ComparisonMetrics.Groups(previous, current),
            changes
        });

        int code = 0;

        if (changes.Any(c => c.Was && !c.Now))
        {
            code = 1;
        }

        return code;
    }

    void WriteReport(Benchmark benchmark, string name)
    {
        var saved = benchmark.Load(name);

        var format = Get("format", "html");

        string output = format switch
        {
            "html" => ReportRenderer.Html(saved),
            "json" => Wire.Encode(saved),
            "csv" => ReportRenderer.Csv(saved),
            _ => throw new ArgumentException(CliText.Get("UnknownReportFormat"))
        };

        Console.WriteLine(output);
    }
}
