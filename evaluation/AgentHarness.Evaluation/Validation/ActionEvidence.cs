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

        if (scenario.RequiredTool != null)
        {
            bool found = calls.Any(c => c.Success && c.Call.Name == BuiltinToolNames.SearchTools &&
                c.Discoveries.Contains(scenario.RequiredTool));

            bool lookedUpOnly = found && state.Evidence.All(e => e.Tool != scenario.RequiredTool);

            return lookedUpOnly;
        }

        if (scenario.Changed != null && scenario.Group != "recovery")
        {
            var hasChangeResult = HasChange(calls, scenario.Changed);

            return hasChangeResult;
        }

        var goal = scenario.Goal ?? throw new InvalidDataException("Missing scenario goal.");

        if (scenario.Group != "recovery")
        {
            var readActionsResult = ReadActions(calls, scenario, goal);

            return readActionsResult;
        }

        var recoveryActionsResult = RecoveryActions(calls, scenario, goal);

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

    private static bool ReadActions(ObservedAction[] calls, Scenario scenario, ScenarioGoal goal)
    {
        if (goal.Offset.HasValue)
        {
            bool range = calls.Any(item => RangeEvidence(item, goal));

            return range;
        }

        if (goal.ReferenceTool == BuiltinToolNames.ListDirectory)
        {
            bool listed = calls.Any(c => c.Success && c.Call.Name == goal.ReferenceTool &&
                Canonical(c.Call) == goal.Inputs.Single());

            return listed;
        }

        foreach (var path in goal.Inputs)
        {
            var file = scenario.Files[path];

            string evidence = file.Split('\n').FirstOrDefault(line =>
                line.Contains(goal.Answer, StringComparison.Ordinal)) ?? file;

            if (!Saw(calls, path, evidence))
            {
                return false;
            }
        }

        bool complete = goal.Inputs.Length > 0;

        return complete;
    }

    private static bool RangeEvidence(ObservedAction item, ScenarioGoal goal)
    {
        if (!item.Success || item.Call.Name != BuiltinToolNames.ReadFile || Canonical(item.Call) != goal.Inputs.Single())
        {
            return false;
        }

        bool same = item.Call.Get("offset") == goal.Offset.ToString() && item.Call.Get("limit") == goal.Limit.ToString();

        bool found = same && item.Result.Contains(goal.Answer, StringComparison.Ordinal);

        return found;
    }

    private static bool Saw(ObservedAction[] calls, string target, string evidence)
    {
        bool seen = calls.Any(c => c.Success && c.Call.Name switch
        {
            BuiltinToolNames.ReadFile => Canonical(c.Call) == target && c.Result.Contains(evidence, StringComparison.Ordinal),
            BuiltinToolNames.SearchContent => c.Matches.Any(hit => MatchesSearch(hit, target, evidence)),
            _ => false
        });

        return seen;
    }

    private static bool MatchesSearch(SearchMatch hit, string target, string evidence)
    {
        bool matches = hit.Line > 0 && hit.Path.Replace('\\', '/') == target &&
            hit.Text.Contains(evidence, StringComparison.Ordinal);

        return matches;
    }

    private static bool RecoveryActions(ObservedAction[] calls, Scenario scenario, ScenarioGoal goal)
    {
        int index = 0;

        if (goal.MissingPath != null || goal.StaleOld != null)
        {
            if (calls.Length == 0 || calls[0].Position != 0 || !FirstFailure(calls[0], goal))
            {
                return false;
            }

            index++;
        }

        foreach (var path in goal.Inputs)
        {
            int next = Array.FindIndex(calls, index, item => ReviewedFile(item, path, scenario.Files[path]));

            if (next < 0)
            {
                return false;
            }

            index = next + 1;
        }

        bool valid = scenario.Changed == null || HasChange(calls[index..], scenario.Changed);

        return valid;
    }

    private static bool ReviewedFile(ObservedAction item, string path, string contents)
    {
        bool read = item.Success && item.Call.Name == BuiltinToolNames.ReadFile;

        bool observed = read && Canonical(item.Call) == path && item.Result.Contains(contents.TrimEnd(), StringComparison.Ordinal);

        return observed;
    }

    private static bool FirstFailure(ObservedAction item, ScenarioGoal goal)
    {
        if (item.Code != ToolResultCode.Failure)
        {
            return false;
        }

        if (goal.MissingPath != null)
        {
            bool missing = item.Call.Name == BuiltinToolNames.ReadFile && Canonical(item.Call) == goal.MissingPath;

            return missing;
        }

        if (!item.StaleEdit || item.Call.Name != BuiltinToolNames.EditFile || Canonical(item.Call) != goal.Inputs.Single())
        {
            return false;
        }

        bool stale = item.Call.Get("old") == goal.StaleOld && item.Call.Get("new") == goal.StaleNew;

        return stale;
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
