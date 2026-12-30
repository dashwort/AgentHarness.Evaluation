using System.Globalization;
using AgentHarness.Evaluation.Reporting;
using AgentHarness.Evaluation.Validation;

namespace AgentHarness.Evaluation.Runs;

/// <summary>Formats evaluation results for inspection outside the harness.</summary>
public static class ReportRenderer
{
    /// <summary>Exports a row for each trial.</summary>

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
                .Select(CsvCell)));
        }

        var csvResult = string.Join("\n", lines);

        return csvResult;
    }

    private static string CsvCell(object? value)
    {
        string text = Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";

        if (text.IndexOfAny([',', '"', '\r', '\n']) < 0)
        {
            return text;
        }

        string quoted = "\"" + text.Replace("\"", "\"\"") + "\"";

        return quoted;
    }

    /// <summary>Renders a self-contained report.</summary>

    public static string Html(Report report)
    {
        var label = ReportLabel(report);

        var rows = report.Rows;

        var overhead = rows.Select(x => x.OverheadMs).Order().ToArray();

        string p95 = "—";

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
            <title>AgentHarness results · {{Escape(report.Name)}}</title>
            <style>
              body{font:16px/1.5 system-ui;color:#152941;max-width:1120px;margin:3rem auto;padding:0 4%}
              h1,h2{margin-bottom:.4em} h2{font-size:1.25rem;margin-top:2rem}
              section{display:grid;grid-template-columns:repeat(auto-fit,minmax(200px,1fr));gap:12px}
              article{background:#edf6f6;padding:14px;border-radius:8px} strong{display:block;font-size:1.3rem}
              div{overflow:auto} table{width:100%;border-collapse:collapse}td,th{padding:8px;text-align:left}
              tr{border-bottom:1px solid #dfe8eb} thead{background:#16374c;color:white}
              p{overflow-wrap:anywhere} small{font-weight:600;color:#08685c}
            </style>
            <small>{{label}}</small><h1>{{Escape(report.Name)}} · {{Escape(report.Model)}}</h1>
            <p>Suite {{Escape(report.Suite)}} · Task version {{Escape(report.TaskVersion)}} · {{report.Created:u}}<br>
            Revision {{Escape(report.Revision)}}</p>
            {{MetricsHtml(rows, p95, cost)}}
            <h2>By category</h2>
            <table><thead><tr><th>Category</th><th>Passed</th><th>First pass</th></tr></thead>
            <tbody>{{string.Concat(groups)}}</tbody></table>
            <h2>Consistency by task</h2>
            <p>Always pass {{consistency.AlwaysPass}} · Flaky {{consistency.Flaky}} · Always fail {{consistency.AlwaysFail}} · Single {{consistency.Single}}</p>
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

        var caps = config.Capabilities;

        var limits = report.Limits;

        var html = $$"""
            <h2>Run settings</h2>
            <p>Provider {{Escape(config.Provider)}} · Native tools {{Display(caps.Structured, "unknown")}}
            · Streaming {{Display(caps.Streaming, "unknown")}} · Model window {{Display(caps.Window, "unknown")}}<br>
            USD per million tokens · Input {{Display(caps.InputPerMillion, "unknown")}}
            · Output {{Display(caps.OutputPerMillion, "unknown")}}<br>
            Fingerprint {{Escape(config.Fingerprint)}}</p>
            <p>Limits · {{limits.Turns}} turns · {{limits.Actions}} actions · {{limits.Tokens}} tokens ·
            {{limits.Context}} context · {{limits.Seconds}} seconds · {{limits.Retries}} retries ·
            {{limits.Repeats}} repeats · Cost cap {{Display(limits.Cost, "unset")}}</p>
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
            return "Offline replay · replay timings · estimated cost from recorded tokens";
        }

        var config = report.Configuration;

        if (config.Scripted || config.Origin == RunOrigin.Script)
        {
            return "Scripted · offline checks";
        }

        if (config.Origin == RunOrigin.Live)
        {
            return "Live model";
        }

        string label = $"{config.Origin} provider · ineligible for release";

        return label;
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
            return "—";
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
            _ => "—"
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
