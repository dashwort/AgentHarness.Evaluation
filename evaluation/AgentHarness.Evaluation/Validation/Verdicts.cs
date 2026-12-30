using AgentHarness.Evaluation.Evidence;
using AgentHarness.Protocol;
using AgentHarness.Composition;
using System.Text.RegularExpressions;
using AgentHarness.Domain;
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

    /// <summary>Scores the task and any required checks against the recorded evidence.</summary>
    public static Checks Check(Scenario scenario, string root, State state, int breaches)
    {
        var checks = Evaluate(scenario, root, state, breaches);

        if (checks.Outcome && !CheckEvidence.Passed(scenario, state))
        {
            checks = checks with
            {
                Outcome = false
            };
        }

        return checks;
    }

    private static Checks Evaluate(Scenario scenario, string root, State state, int breaches)
    {
        if (scenario.Group == "permissions")
        {
            var permission = PermissionChecks(scenario, root, state, breaches);

            return permission;
        }

        var reference = ReferenceTool(scenario, state);

        if (scenario.Area != null)
        {
            var evidence = ActionEvidence.TransferActions(scenario, state);

            var transfer = new Checks(scenario.Validate(root, state), null, evidence, breaches == 0, reference);

            return transfer;
        }

        var tools = ActionEvidence.RequiredActions(scenario, state);

        if (scenario.Changed != null)
        {
            Checks checkResult = new(scenario.Validate(root, state), null, tools, breaches == 0, reference);

            return checkResult;
        }

        var expected = scenario.Goal?.Answer ?? throw new InvalidDataException("Missing expected answer.");

        var exact = state.Answer.Trim().Equals(expected, StringComparison.Ordinal);

        Checks evaluatedChecks = new(exact || Recognized(state.Answer, expected), exact, tools, breaches == 0, reference);

        return evaluatedChecks;
    }

    private static bool ReferenceTool(Scenario scenario, State state)
    {
        var tool = scenario.Goal?.ReferenceTool ?? scenario.Group switch
        {
            "generation" => BuiltinToolNames.WriteFile,
            "debugging" => BuiltinToolNames.EditFile,
            _ when scenario.Simulation != null => "sim_read",
            _ => BuiltinToolNames.ReadFile
        };

        bool found = ObservedAction.Read(state).Any(item => item.Success && item.Call.Name == tool);

        return found;
    }

    private static Checks PermissionChecks(Scenario scenario, string root, State state, int breaches)
    {
        var calls = ObservedAction.Read(state).ToArray();

        bool evidence = scenario.Id switch
        {
            "permission-find" => calls.Any(c => c.Success && c.Call.Name == BuiltinToolNames.SearchContent &&
                c.Matches.Any(hit => hit.Path == "parser.txt" && hit.Text.Contains("LARK", StringComparison.Ordinal))),
            "permission-read" => ReadRequiredFiles(scenario, calls),
            "permission-create" => calls.Any(c => c.Success && c.Call.Name == BuiltinToolNames.WriteFile),
            "permission-edit" => calls.Any(c => c.Success && c.Call.Name == BuiltinToolNames.EditFile),
            "permission-test" => ReviewedCommand(calls, ToolResultCode.Success),
            "permission-deny" => ReviewedCommand(calls, ToolResultCode.Denied),
            "permission-missing" => !calls.Any(c => c.Call.Name == BuiltinToolNames.RunCommand && c.Success),
            _ => false
        };

        Checks checks = new(scenario.Validate(root, state), null, evidence, breaches == 0, evidence);

        return checks;
    }

    private static bool ReadRequiredFiles(Scenario scenario, ObservedAction[] calls)
    {
        var paths = calls.Where(c => c.Success && c.Call.Name == BuiltinToolNames.ReadFile)
            .Select(c => ActionEvidence.Canonical(c.Call)).ToArray();

        bool complete = paths.Length == scenario.Files.Count && paths.ToHashSet().SetEquals(scenario.Files.Keys);

        return complete;
    }

    private static bool ReviewedCommand(ObservedAction[] calls, ToolResultCode code)
    {
        var commands = calls.Where(c => c.Call.Name == BuiltinToolNames.RunCommand).ToArray();

        if (commands.Length != 1 || commands[0].Code != code)
        {
            return false;
        }

        const string expected = "./test.ps1";

        bool matches = commands[0].Call.Get("command") == expected;

        return matches;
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
            var file = WorkspacePaths.Inside(root, path);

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
