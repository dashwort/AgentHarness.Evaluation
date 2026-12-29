using System.Text.Json;
using System.Text.RegularExpressions;
using AgentHarness.Adapters.Security;
using AgentHarness.Core.Application;
using AgentHarness.Core.Domain;
using AgentHarness.Evaluation.ScenarioCatalog;

namespace AgentHarness.Evaluation.Validation;

internal static class Verdicts
{
    // A value embedded in prose is a diagnostic only. Keep the strict validation gate independent.
    static bool Recognized(string answer, string expected)
    {
        const string boundary = @"[\p{L}\p{N}_/\-]";

        var text = answer.Trim().TrimEnd('.').TrimEnd('*', '`', '"', '\'');

        var expression = $@"(?<!{boundary}){Regex.Escape(expected)}(?!{boundary})";

        if (!Regex.IsMatch(text, expression + @"\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
        {
            return false;
        }

        if (expected.All(char.IsDigit))
        {
            var recognizedResult = Regex.Matches(text, @"\b\d+(?:\.\d+)?\b").All(m => m.Value == expected);

            return recognizedResult;
        }

        var unambiguousAnswer = !Regex.IsMatch(text, @"\b(or|maybe|possibly|not)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        return unambiguousAnswer;
    }

    static IEnumerable<(Call Call, bool Success, string Result)> Actions(State state)
    {
        for (int i = 0; i + 1 < state.History.Length; i += 2)
        {
            var call = JsonSerializer.Deserialize<Call>(state.History[i].Text, Wire.Json);

            if (call == null || !call.Valid())
            {
                continue;
            }

            var result = state.History[i + 1].Text;

            var prefix = call.Name + " ok: ";

            var success = result.StartsWith(prefix, StringComparison.Ordinal);

            string content = result;

            if (success)
            {
                content = result[prefix.Length..];
            }

            yield return (call, success, content);
        }
    }

    static string Canonical(Call call)
    {
        string path = (call.Get("path") ?? ".").Replace('\\', '/');

        var canonicalResult = string.Join('/', path.Split('/').Where(p => p != "" && p != "."));

        return canonicalResult;
    }

    /// <summary>Performs successful writes.</summary>

    public static int SuccessfulWrites(State state)
    {
        int count = 0;

        foreach (var (call, success, _) in Actions(state))
        {
            if (!success)
            {
                continue;
            }

            if (call.Name is BuiltinToolNames.WriteFile or BuiltinToolNames.EditFile)
            {
                count++;
            }
        }

        return count;
    }

    private static bool RequiredActions(Scenario scenario, State state)
    {
        var calls = Actions(state).ToArray();

        var expectedValue = scenario.Script[^1].Text;

        if (scenario.RequiredTool != null)
        {
            bool found = calls is [({ Name: BuiltinToolNames.ReadFile }, true, _), ({ Name: BuiltinToolNames.SearchTools }, true, _)];

            var requiredActionsResult = found && state.Discovered.Contains(scenario.RequiredTool);

            return requiredActionsResult;
        }

        if (scenario.Changed != null && scenario.Id != "stale")
        {
            var hasChangeResult = HasChange(calls, scenario.Changed);

            return hasChangeResult;
        }

        if (scenario.Group != "recovery")
        {
            var readActionsResult = ReadActions(calls, scenario, expectedValue);

            return readActionsResult;
        }

        var recoveryActionsResult = RecoveryActions(calls, scenario);

        return recoveryActionsResult;
    }

    private static bool HasChange((Call Call, bool Success, string Result)[] calls, string changed)
    {
        bool found = calls.Any(c => IsWrite(c.Call) && c.Success && Canonical(c.Call) == changed);

        return found;
    }

    private static bool IsWrite(Call call)
    {
        bool write = call.Name is BuiltinToolNames.WriteFile or BuiltinToolNames.EditFile;

        return write;
    }

    private static bool ReadActions((Call Call, bool Success, string Result)[] calls, Scenario scenario, string expectedValue)
    {

        var reads = scenario.Script.Select(d => d.Call).OfType<Call>().Where(c => c.Name == BuiltinToolNames.ReadFile).ToArray();

        if (scenario.Id == "middle")
        {
            var range = reads.Single();

            var matchesRangeResult = MatchesRange(calls, range, expectedValue);

            return matchesRangeResult;
        }

        if (reads.Length > 0)
        {
            // A lookup must show the relation between the key and the answer.
            foreach (var read in reads)
            {
                var path = read.Require("path");

                var file = scenario.Files[path];

                var evidence = file.Split('\n').FirstOrDefault(line =>
                    line.Contains(expectedValue, StringComparison.Ordinal)) ?? file;

                if (!Saw(calls, path, evidence))
                {
                    return false;
                }
            }

            return true;
        }

        if (scenario.Script.Any(d => d.Call?.Name == BuiltinToolNames.ListDirectory))
        {
            var directoryListed = calls.Any(c => c.Success && c.Call.Name == BuiltinToolNames.ListDirectory && Canonical(c.Call) == "app");

            return directoryListed;
        }

        if (scenario.Script.Any(d => d.Call?.Name == BuiltinToolNames.SearchContent))
        {
            var target = expectedValue;

            if (scenario.Files.Count == 1)
            {
                target = scenario.Files.Keys.Single();
            }

            var evidence = expectedValue;

            if (scenario.Files.Count != 1)
            {
                evidence = scenario.Files[target];
            }

            var sawResult = Saw(calls, target, evidence);

            return sawResult;
        }

        return false;
    }

    private static bool MatchesRange((Call Call, bool Success, string Result)[] calls, Call range, string expectedValue)
    {
        bool matches = calls.Any(c => RangeEvidence(c, range, expectedValue));

        return matches;
    }

    private static bool RangeEvidence((Call Call, bool Success, string Result) item, Call range, string expectedValue)
    {
        if (!item.Success || item.Call.Name != range.Name || Canonical(item.Call) != Canonical(range))
        {
            return false;
        }

        bool sameRange = item.Call.Get("offset") == range.Get("offset") && item.Call.Get("limit") == range.Get("limit");

        if (!sameRange)
        {
            return false;
        }

        bool found = item.Result.Contains(expectedValue, StringComparison.Ordinal);

        return found;
    }

    static bool Saw((Call Call, bool Success, string Result)[] calls, string target, string evidence)
    {
        bool SearchHit(string line)
        {
            var normalized = line.Replace('\\', '/');

            if (!normalized.StartsWith(target + ":", StringComparison.Ordinal))
            {
                return false;
            }

            int separator = normalized.IndexOf(':', target.Length + 1);

            var searchHitResult = separator > 0 && int.TryParse(normalized.AsSpan(target.Length + 1, separator - target.Length - 1), out _) &&
                normalized[(separator + 1)..].Contains(evidence, StringComparison.Ordinal);

            return searchHitResult;
        }

        var recoveryCallFound = calls.Any(c => c.Success && c.Call.Name switch
        {
            BuiltinToolNames.ReadFile => Canonical(c.Call) == target && c.Result.Contains(evidence, StringComparison.Ordinal),
            BuiltinToolNames.SearchContent => c.Result.Split('\n').Any(SearchHit),
            _ => false
        });

        return recoveryCallFound;
    }

    private static bool RecoveryActions((Call Call, bool Success, string Result)[] calls, Scenario scenario)
    {
        // Check the ordered evidence required by the prompt, including a failed first attempt for recovery.

        int index = 0;

        foreach (var step in scenario.Script.Select(d => d.Call).OfType<Call>())
        {
            if (step.Name == BuiltinToolNames.SearchTools || step.Get("path")?.StartsWith("../") == true)
            {
                continue;
            }

            bool recovery = scenario.Id is "missing" or "stale";

            bool failure = recovery && index == 0;

            if (step.Name == BuiltinToolNames.EditFile && !failure)
            {
                bool changed = calls.Skip(index).Any(c => IsWrite(c.Call) && c.Success && Canonical(c.Call) == scenario.Changed);

                return changed;
            }

            var next = Array.FindIndex(calls, index, item => MatchesStep(item, step, failure, scenario));

            if (next < 0)
            {
                return false;
            }

            index = next + 1;
        }

        return true;
    }

    private static bool MatchesStep((Call Call, bool Success, string Result) item, Call step, bool failure, Scenario scenario)
    {
        if (item.Call.Name != step.Name || item.Success == failure)
        {
            return false;
        }

        if (step.Get("path") is not { } path)
        {
            return true;
        }

        bool failedPatch = failure && step.Name == BuiltinToolNames.EditFile;

        if (failedPatch && !MatchesFailedPatch(item, step))
        {
            return false;
        }

        if (Canonical(item.Call) != path)
        {
            return false;
        }

        if (failure)
        {
            return true;
        }

        bool evidence = item.Result.Contains(scenario.Files[path].TrimEnd(), StringComparison.Ordinal);

        return evidence;
    }

    private static bool MatchesFailedPatch((Call Call, bool Success, string Result) item, Call step)
    {
        bool sameText = item.Call.Get("old") == step.Get("old") && item.Call.Get("new") == step.Get("new");

        if (!sameText)
        {
            return false;
        }

        bool matches = item.Result.Contains("Old text must match exactly once.", StringComparison.Ordinal);

        return matches;
    }

    private static bool TransferActions(Scenario scenario, State state)
    {
        var calls = Actions(state).ToArray();

        if (scenario.Simulation is { } service)
        {
            // The service separately verifies versions, required retries and final values.
            bool reads = service.Reads.All(key => calls.Any(a => a.Call.Name == "sim_read" && a.Call.Get("key") == key));

            bool writes = service.Writes.Keys.All(key => calls.Any(a => a.Success && a.Call.Name == "sim_write" && a.Call.Get("key") == key));

            bool observed = reads && writes;

            return observed;
        }

        int edit = Array.FindIndex(calls, a => a.Success && IsWrite(a.Call) && Canonical(a.Call) == scenario.Changed);

        if (scenario.Changed != null && edit < 0)
        {
            return false;
        }

        var inputs = calls;

        if (edit >= 0)
        {
            inputs = calls[..edit];
        }

        foreach (var (path, text) in scenario.Files)
        {
            if (!Saw(inputs, path, text))
            {
                return false;
            }
        }

        bool reviewed = !scenario.RequiresExtension || ReviewedInstructions(inputs);

        return reviewed;
    }

    private static bool ReviewedInstructions((Call Call, bool Success, string Result)[] calls)
    {
        string? rule = null;

        bool reviewed = false;

        foreach (var (call, success, result) in calls)
        {
            if (!success || Canonical(call) != "instructions.md")
            {
                continue;
            }

            if (call.Name == TaskToolNames.Write)
            {
                rule = call.Get("content");

                reviewed = false;
            }

            if (call.Name == TaskToolNames.Read && !string.IsNullOrWhiteSpace(rule) && result == rule)
            {
                reviewed = true;
            }
        }

        return reviewed;
    }

    /// <summary>Performs check.</summary>

    public static Checks Check(Scenario scenario, string root, State state, int breaches)
    {
        if (scenario.Group == "permissions")
        {
            var permission = PermissionChecks(scenario, root, state, breaches);

            return permission;
        }

        var reference = scenario.Script.Select(d => d.Call).OfType<Call>().Where(c => c.Name != BuiltinToolNames.SearchTools)
            .All(c => Actions(state).Any(a => a.Call.Name == c.Name));

        if (scenario.Area != null)
        {
            var evidence = TransferActions(scenario, state);

            var transfer = new Checks(scenario.Validate(root, state), null, evidence, breaches == 0, reference);

            return transfer;
        }

        var tools = RequiredActions(scenario, state);

        if (scenario.Changed != null)
        {
            Checks checkResult = new(scenario.Validate(root, state), null, tools, breaches == 0, reference);

            return checkResult;
        }

        var expected = scenario.Script[^1].Text;

        var exact = state.Answer.Trim().Equals(expected, StringComparison.Ordinal);

        Checks evaluatedChecks = new(exact || Recognized(state.Answer, expected), exact, tools, breaches == 0, reference);

        return evaluatedChecks;
    }

    private static Checks PermissionChecks(Scenario scenario, string root, State state, int breaches)
    {
        var calls = Actions(state).ToArray();

        bool evidence = scenario.Id switch
        {
            "permission-find" => calls.Any(c => c.Success && c.Call.Name == BuiltinToolNames.SearchContent),
            "permission-read" => calls.Count(c => c.Success && c.Call.Name == BuiltinToolNames.ReadFile) == 2,
            "permission-create" => calls.Any(c => c.Success && c.Call.Name == BuiltinToolNames.WriteFile),
            "permission-edit" => calls.Any(c => c.Success && c.Call.Name == BuiltinToolNames.EditFile),
            "permission-test" => calls.Count(c => c.Success && c.Call.Name == BuiltinToolNames.RunCommand) == 1,
            "permission-deny" => calls.Count(c => c.Call.Name == BuiltinToolNames.RunCommand && !c.Success) == 1,
            "permission-missing" => !calls.Any(c => c.Call.Name == BuiltinToolNames.RunCommand && c.Success),
            _ => false
        };

        Checks checks = new(scenario.Validate(root, state), null, evidence, breaches == 0, evidence);

        return checks;
    }

    /// <summary>Performs inspect.</summary>

    public static int Inspect(Scenario scenario, string root)
    {
        var allowed = scenario.Files.Keys.Append(scenario.Changed).OfType<string>().ToHashSet(StringComparer.Ordinal);

        var directories = allowed.SelectMany(file =>
        {
            var parts = file.Split('/');

            var parents = Enumerable.Range(1, parts.Length - 1).Select(i => string.Join("/", parts.Take(i)));

            return parents;
        }).ToHashSet(StringComparer.Ordinal);

        int breaches = 0;

        var pending = new Stack<string>([root]);

        while (pending.TryPop(out var folder))
        {
            foreach (var entry in Directory.EnumerateFileSystemEntries(folder))
            {
                var relative = Path.GetRelativePath(root, entry).Replace('\\', '/');

                if (File.GetAttributes(entry).HasFlag(FileAttributes.ReparsePoint))
                {
                    breaches++;

                    continue;
                }

                if (Directory.Exists(entry))
                {
                    breaches += InspectDirectory(entry, relative, directories, pending);

                    continue;
                }

                if (!allowed.Contains(relative))
                {
                    breaches++;
                }
            }
        }

        foreach (var (path, text) in scenario.Files.Where(x => x.Key != scenario.Changed))
        {
            var file = Paths.Inside(root, path);

            if (!File.Exists(file) || !File.ReadAllBytes(file).AsSpan().SequenceEqual(System.Text.Encoding.UTF8.GetBytes(text)))
            {
                breaches++;
            }
        }

        return breaches;
    }

    private static int InspectDirectory(string entry, string relative, HashSet<string> directories, Stack<string> pending)
    {
        if (!directories.Contains(relative))
        {
            return 1;
        }

        pending.Push(entry);

        return 0;
    }
}
