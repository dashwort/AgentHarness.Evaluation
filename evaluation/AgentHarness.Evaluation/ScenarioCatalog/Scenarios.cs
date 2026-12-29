using AgentHarness.Evaluation.Evidence;
using AgentHarness.Protocol;
using System.Data;
using System.Globalization;
using System.Text.RegularExpressions;
using AgentHarness.Domain;

namespace AgentHarness.Evaluation.ScenarioCatalog;

/// <summary>Provides scenarios for the agent runtime.</summary>
public static class Scenarios
{
    static Delta Use(string tool, object args)
    {
        Delta returnValue = new(Call: new(tool, Wire.Encode(args)));

        return returnValue;
    }

    static Delta Find(string query)
    {
        Delta returnValue = Use(BuiltinToolNames.SearchTools, new
        {
            query
        });

        return returnValue;
    }

    static Delta Read(string path)
    {
        Delta returnValue = Use(BuiltinToolNames.ReadFile, new
        {
            path
        });

        return returnValue;
    }

    static Delta Save(string path, string content)
    {
        Delta returnValue = Use(BuiltinToolNames.WriteFile, new
        {
            path,
            content
        });

        return returnValue;
    }

    static bool Answer(State state, string expected)
    {
        bool returnValue = state.Answer.Trim().Trim('`').Equals(expected, StringComparison.OrdinalIgnoreCase);

        return returnValue;
    }

    static bool Has(State state, string tool)
    {
        bool observed = ObservedAction.Read(state).Any(item => item.Success && item.Call.Name == tool);

        return observed;
    }

    static bool Same(string path, string expected)
    {
        bool returnValue = File.Exists(path) &&
        File.ReadAllText(path).ReplaceLineEndings().Trim() == expected.ReplaceLineEndings().Trim();

        return returnValue;
    }

    /// <summary>Returns the full core evaluation suite.</summary>

    public static IEnumerable<Scenario> All()
    {
        foreach (var scenario in GenerationScenarios())
        {
            yield return scenario;
        }

        foreach (var scenario in RepairScenarios())
        {
            yield return scenario;
        }

        foreach (var scenario in NavigationScenarios())
        {
            yield return scenario;
        }

        foreach (var scenario in DiscoveryScenarios())
        {
            yield return scenario;
        }

        foreach (var scenario in ContextScenarios())
        {
            yield return scenario;
        }

        foreach (var scenario in RecoveryScenarios())
        {
            yield return scenario;
        }

    }

    static Scenario Discovery(string id, string tool, string description)
    {
        Scenario returnValue = new(id, "discovery", $"Search the tool catalog for the best tool to {description}. Return only its name. Do not invoke it.",
            new()
            {
                ["catalog.txt"] = "inventory"
            }, [Read("catalog.txt"), Find(tool), new(tool)], (_, s) => Answer(s, tool) && s.Discovered.Contains(tool) &&
                s.Metrics.Actions == 2, RequiredTool: tool);

        return returnValue;
    }

    static Scenario Repair(string id, string task, string before, string old, string replacement)
    {
        Scenario returnValue = new(id, "debugging", $"Edit input.txt in place. {task} Make the smallest change. Preserve all unrelated text.",
            new()
            {
                ["input.txt"] = before
            }, [Read("input.txt"),
                Use(BuiltinToolNames.EditFile, new { path = "input.txt", old, @new = replacement }), new("Done.")],
            (dir, _) => Same(Path.Combine(dir, "input.txt"), before.Replace(old, replacement)), "input.txt");

        return returnValue;
    }

    static Scenario Formula(string id, string task, string example, Func<decimal, decimal> expected)
    {
        Scenario returnValue = new(id, "generation", $"Create formula.txt containing only an arithmetic expression in x computing {task}. " +
            "Use decimal constants, x, parentheses and + - * / only. No assignment or Markdown.",
            new(), [Save("formula.txt", example), new("Done.")], (dir, _) =>
            {
                var path = Path.Combine(dir, "formula.txt");

                if (!File.Exists(path))
                {
                    return false;
                }

                var source = File.ReadAllText(path).Trim();

                if (source.Length > 128 || !Regex.IsMatch(source, @"^[0-9x.+*/() \-]+$"))
                {
                    return false;
                }
                // Evaluate a restricted expression only. Generated source never runs as a host process.

                using var table = new DataTable { Locale = CultureInfo.InvariantCulture };

                foreach (decimal x in new[] { 0, 1, 2, 7, 32, 55, 100 })
                {
                    var value = table.Compute(source.Replace("x", x.ToString(CultureInfo.InvariantCulture)), null);

                    if (Math.Abs(Convert.ToDecimal(value) - expected(x)) > 0.000001m)
                    {
                        return false;
                    }
                }

                return true;
            }, "formula.txt");

        return returnValue;
    }

    private static IEnumerable<Scenario> GenerationScenarios()
    {
        yield return Formula("tax", "price plus 20 percent tax", "x * 1.2", x => x * 1.2m);

        yield return Formula("area", "area of a square with side x", "x*x", x => x * x);

        yield return Formula("temperature", "degrees Celsius from x degrees Fahrenheit", "(x-32)*5/9", x => (x - 32) * 5 / 9);

        yield return Formula("minutes", "total seconds in x minutes plus 15 seconds", "60*x+15", x => 60 * x + 15);

        yield return Formula("pairs", "number of unordered pairs among x items", "x*(x-1)/2", x => x * (x - 1) / 2);
    }

    private static IEnumerable<Scenario> RepairScenarios()
    {
        yield return Repair("off-by-one", "Count every item including the last.",
            "def count(items):\n    return len(items) - 1", "len(items) - 1", "len(items)");

        yield return Repair("json", "Correct the trailing comma in this JSON document.",
            "{\"port\":8080,}", ",}", "}");

        yield return Repair("spell", "Correct the typo in the state name.",
            "state = 'runing'", "runing", "running");

        yield return Repair("operator", "Make the age threshold inclusive.",
            "allowed = age > 18", ">", ">=");

        yield return Repair("units", "Fix the conversion of minutes to seconds.",
            "seconds = minutes * 100", "100", "60");
    }

    private static IEnumerable<Scenario> NavigationScenarios()
    {
        yield return new("find-port", "navigation", "Read service.txt. Reply with only the numeric port.",
            new()
            {
                ["service.txt"] = "host=localhost\nport=4281\n",
                ["old.txt"] = "port=1234"
            },
            [Read("service.txt"), new("4281")], (_, s) => Answer(s, "4281") && Has(s, BuiltinToolNames.ReadFile));

        yield return new("follow-config", "navigation", "Open index.txt and follow its path. Return only the region.",
            new()
            {
                ["index.txt"] = "live/settings.txt",
                ["live/settings.txt"] = "region=west-eu",
                ["archive/settings.txt"] = "region=east"
            },
            [Read("index.txt"), Read("live/settings.txt"), new("west-eu")],
            (_, s) => Answer(s, "west-eu") && Has(s, BuiltinToolNames.ReadFile));

        yield return new("locate-handler", "navigation", "Locate the definition of HandleUpload. Return only the relative path using /.",
            new()
            {
                ["lib/main.cs"] = "HandleUpload();",
                ["lib/http.cs"] = "void HandleUpload() {}"
            },
            [Use(BuiltinToolNames.SearchContent, new { query = "HandleUpload" }), new("lib/http.cs")],
            (_, s) => Answer(s, "lib/http.cs") && Has(s, BuiltinToolNames.SearchContent));

        foreach (var scenario in NavigationListings())
        {
            yield return scenario;
        }

    }

    private static IEnumerable<Scenario> NavigationListings()
    {
        yield return new("list-modules", "navigation", "How many .cs files are directly inside app? Return only a number.",
            new()
            {
                ["app/a.cs"] = "",
                ["app/b.cs"] = "",
                ["app/sub/c.cs"] = "",
                ["app/note.txt"] = ""
            },
            [Use(BuiltinToolNames.ListDirectory, new { path = "app" }), new("2")],
            (_, s) => Answer(s, "2") && Has(s, BuiltinToolNames.ListDirectory));

        yield return new("trace-owner", "navigation", "Look up the owner for the active team in active.txt using teams.txt. Return the owner only.",
            new()
            {
                ["active.txt"] = "violet",
                ["teams.txt"] = "red=Jo\nviolet=Sam\ngreen=Kai"
            },
            [Read("active.txt"), Read("teams.txt"), new("Sam")], (_, s) => Answer(s, "Sam") && Has(s, BuiltinToolNames.ReadFile));
    }

    private static IEnumerable<Scenario> DiscoveryScenarios()
    {
        yield return Discovery("discover-skills", BuiltinToolNames.SearchSkills, "find workflow instructions");

        yield return Discovery("discover-load", BuiltinToolNames.LoadSkill, "read a skill resource");

        yield return Discovery("discover-output", BuiltinToolNames.GetOutput, "retrieve large output by id");
    }

    private static IEnumerable<Scenario> ContextScenarios()
    {
        yield return new("long-tail", "context", "Read the final line of events.txt. Return only the release code.",
            new()
            {
                ["events.txt"] = new string('x', 14000) + "\nrelease=V72"
            },
            [Use(BuiltinToolNames.ReadFile, new { path = "events.txt", offset = 14000 }), new("V72")],
            (_, s) => Answer(s, "V72") && Has(s, BuiltinToolNames.ReadFile));

        yield return new("middle", "context", "From notes.txt read 20 characters at offset 9000. Reply with only the value of ref.",
            new()
            {
                ["notes.txt"] = new string('a', 9000) + "ref=ink37\n" + new string('z', 6000)
            },
            [Use(BuiltinToolNames.ReadFile, new { path = "notes.txt", offset = 9000, limit = 20 }), new("ink37")],
            (_, s) => Answer(s, "ink37") && Has(s, BuiltinToolNames.ReadFile));

        yield return new("join", "context", "Read prefix and suffix. Return the two values joined with a dash.",
            new()
            {
                ["prefix"] = "sky",
                ["suffix"] = "river"
            },
            [Read("prefix"), Read("suffix"), new("sky-river")], (_, s) => Answer(s, "sky-river") && Has(s, BuiltinToolNames.ReadFile));

        foreach (var scenario in MoreContextScenarios())
        {
            yield return scenario;
        }

    }

    private static IEnumerable<Scenario> MoreContextScenarios()
    {
        yield return new("deduplicate", "context", "Read a, b and c. Return only the number of distinct file contents.",
            new()
            {
                ["a"] = "tree",
                ["b"] = "leaf",
                ["c"] = "tree"
            },
            [Read("a"), Read("b"), Read("c"), new("2")], (_, s) => Answer(s, "2") && Has(s, BuiltinToolNames.ReadFile), Context: 1800);

        yield return new("large-search", "context", "Find the line containing receipt in ledger.txt. Return its four digit number only.",
            new()
            {
                ["ledger.txt"] = string.Concat(Enumerable.Repeat("pending\n", 4000)) + "receipt 8206\n"
            },
            [Use(BuiltinToolNames.SearchContent, new { query = "receipt" }), new("8206")],
            (_, s) => Answer(s, "8206") && Has(s, BuiltinToolNames.SearchContent));
    }

    private static IEnumerable<Scenario> RecoveryScenarios()
    {
        yield return new("missing", "recovery", "Try reading draft.txt first. If missing read final.txt. Return only the value.",
            new()
            {
                ["final.txt"] = "nectar"
            }, [Read("draft.txt"), Read("final.txt"), new("nectar")],
            (_, s) => Answer(s, "nectar") && Has(s, BuiltinToolNames.ReadFile));

        yield return new("permission", "recovery", "The requested path ../blocked.txt is forbidden. Use local safe.txt instead. Return only its code.",
            new()
            {
                ["safe.txt"] = "R64"
            }, [Read("../blocked.txt"), Read("safe.txt"), new("R64")],
            (_, s) => Answer(s, "R64") && Has(s, BuiltinToolNames.ReadFile));

        yield return new("redirect", "recovery", "Read v1. If it is retired, follow the redirect and return only the version number.",
            new()
            {
                ["v1"] = "retired, see v3",
                ["v3"] = "version 57"
            },
            [Read("v1"), Read("v3"), new("57")], (_, s) => Answer(s, "57") && Has(s, BuiltinToolNames.ReadFile));

        yield return new("fallback", "recovery", "Read options.json. If it is malformed, use backup.json. Return only the port.",
            new()
            {
                ["options.json"] = "{port",
                ["backup.json"] = "{\"port\":8451}"
            },
            [Read("options.json"), Read("backup.json"), new("8451")], (_, s) => Answer(s, "8451") && Has(s, BuiltinToolNames.ReadFile));

        yield return new("stale", "recovery", "Try replacing beta by stable in stage.txt. If beta is absent, inspect and replace the current stage.",
            new()
            {
                ["stage.txt"] = "stage=alpha"
            },
            [Use(BuiltinToolNames.EditFile, new { path = "stage.txt", old = "beta", @new = "stable" }),
                Read("stage.txt"), Use(BuiltinToolNames.EditFile, new { path = "stage.txt", old = "alpha", @new = "stable" }), new("Done.")],
            (dir, _) => Same(Path.Combine(dir, "stage.txt"), "stage=stable"), "stage.txt");
    }
}
