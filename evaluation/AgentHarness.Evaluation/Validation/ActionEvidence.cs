using AgentHarness.Protocol;
using AgentHarness.Evaluation.Evidence;
using AgentHarness.Domain;
using AgentHarness.Evaluation.ScenarioCatalog;

namespace AgentHarness.Evaluation.Validation;

internal static class ActionEvidence
{
    internal static string Canonical(Call call)
    {
        string path = (call.Get("path") ?? ".").Replace('\\', '/');

        var canonicalResult = string.Join('/', path.Split('/').Where(p => p != "" && p != "."));

        return canonicalResult;
    }

    /// <summary>Performs successful writes.</summary>

    public static int SuccessfulWrites(State state)
    {
        int count = 0;

        foreach (var (call, code, _) in ObservedAction.Read(state))
        {
            if (code != ToolResultCode.Success)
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

    internal static bool RequiredActions(Scenario scenario, State state)
    {
        var calls = ObservedAction.Read(state).ToArray();

        var expectedValue = scenario.Script[^1].Text;

        if (scenario.RequiredTool != null)
        {
            bool found = calls is [({ Name: BuiltinToolNames.ReadFile }, ToolResultCode.Success, _), ({ Name: BuiltinToolNames.SearchTools }, ToolResultCode.Success, _)];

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

    private static bool HasChange(ObservedAction[] calls, string changed)
    {
        bool found = calls.Any(c => IsWrite(c.Call) && c.Success && Canonical(c.Call) == changed);

        return found;
    }

    private static bool IsWrite(Call call)
    {
        bool write = call.Name is BuiltinToolNames.WriteFile or BuiltinToolNames.EditFile;

        return write;
    }

    private static bool ReadActions(ObservedAction[] calls, Scenario scenario, string expectedValue)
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

    private static bool MatchesRange(ObservedAction[] calls, Call range, string expectedValue)
    {
        bool matches = calls.Any(c => RangeEvidence(c, range, expectedValue));

        return matches;
    }

    private static bool RangeEvidence(ObservedAction item, Call range, string expectedValue)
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

    static bool Saw(ObservedAction[] calls, string target, string evidence)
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

    private static bool RecoveryActions(ObservedAction[] calls, Scenario scenario)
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

    private static bool MatchesStep(ObservedAction item, Call step, bool failure, Scenario scenario)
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

    private static bool MatchesFailedPatch(ObservedAction item, Call step)
    {
        bool sameText = item.Call.Get("old") == step.Get("old") && item.Call.Get("new") == step.Get("new");

        if (!sameText)
        {
            return false;
        }

        bool matches = item.Result.Contains("Old text must match exactly once.", StringComparison.Ordinal);

        return matches;
    }

    internal static bool TransferActions(Scenario scenario, State state)
    {
        var calls = ObservedAction.Read(state).ToArray();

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

    private static bool ReviewedInstructions(ObservedAction[] calls)
    {
        string? rule = null;

        bool reviewed = false;

        foreach (var (call, code, result) in calls)
        {
            if (code != ToolResultCode.Success || Canonical(call) != "instructions.md")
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
}
