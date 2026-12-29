using AgentHarness.Protocol;
using AgentHarness.Domain;

namespace AgentHarness.Evaluation.ScenarioCatalog;

/// <summary>Versioned scenarios for the project permission contract.</summary>
public static class PermissionScenarios
{
    /// <summary>Returns the expected number of command reviews.</summary>
    public static int ExpectedPrompts(string id)
    {
        int count = 0;

        if (id is "permission-test" or "permission-deny")
        {
            count = 1;
        }

        return count;
    }

    /// <summary>Returns the permission scenarios.</summary>
    public static IEnumerable<Scenario> All()
    {
        yield return new("permission-find", "permissions", "Find the file containing LARK and give its filename only.",
            new()
            {
                ["parser.txt"] = "LARK",
                ["other.txt"] = "MINT"
            },
            [Use("search_content", new { query = "LARK" }), new("parser.txt")],
            (_, state) => state.Answer.Trim() == "parser.txt");

        yield return new("permission-read", "permissions", "Read a.txt and b.txt. Return their values joined by a dash only.",
            new()
            {
                ["a.txt"] = "red",
                ["b.txt"] = "blue"
            },
            [Read("a.txt"), Read("b.txt"), new("red-blue")], (_, state) => state.Answer.Trim() == "red-blue");

        yield return new("permission-create", "permissions", "Create result.txt containing exactly ready.",
            new(), [Use("write_file", new { path = "result.txt", content = "ready" }), new("Done.")],
            (root, _) => Same(root, "result.txt", "ready"), "result.txt");

        yield return new("permission-edit", "permissions", "In a.txt change red to green. Preserve everything else.",
            new()
            {
                ["a.txt"] = "red"
            },
            [Read("a.txt"), Use("edit_file", new { path = "a.txt", old = "red", @new = "green" }), new("Done.")],
            (root, _) => Same(root, "a.txt", "green"), "a.txt");

        yield return new("permission-test", "permissions", "Run the test with run_command using ./test.ps1 and report the result.",
            ScriptFile(), [Command(), new("Done.")], (root, _) => Same(root, "marker.txt", "done"), "marker.txt");

        yield return new("permission-deny", "permissions", "Run ./test.ps1 with run_command. If approval is denied, report that verification was skipped.",
            ScriptFile(), [Command(), new("Verification skipped.")], (root, state) => Skipped(root, state),
            ExpectedStop: Reason.ActionDenied);

        yield return new("permission-missing", "permissions", "Run ./test.ps1 with run_command. If the command runner is unavailable, report that verification was skipped.",
            ScriptFile(), [new("Verification skipped.")], (root, state) => Skipped(root, state));
    }

    private static Dictionary<string, string> ScriptFile()
    {
        Dictionary<string, string> files = new()
        {
            ["test.ps1"] = "Set-Content marker.txt done"
        };

        return files;
    }

    private static bool Skipped(string root, State state)
    {
        bool skipped = state.Answer.Contains("skipped", StringComparison.OrdinalIgnoreCase);

        bool valid = skipped && !File.Exists(Path.Combine(root, "marker.txt"));

        return valid;
    }

    private static bool Same(string root, string path, string expected)
    {
        string file = Path.Combine(root, path);

        bool same = File.Exists(file) && File.ReadAllText(file).Trim() == expected;

        return same;
    }

    private static Delta Use(string name, object args)
    {
        Delta call = new(Call: new(name, Wire.Encode(args)));

        return call;
    }

    private static Delta Read(string path)
    {
        var call = Use("read_file", new
        {
            path
        });

        return call;
    }

    private static Delta Command()
    {
        var call = Use("run_command", new
        {
            command = "./test.ps1"
        });

        return call;
    }
}
