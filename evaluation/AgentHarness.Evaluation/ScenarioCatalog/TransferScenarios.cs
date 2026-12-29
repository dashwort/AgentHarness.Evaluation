using System.Text.Json;
using AgentHarness.Core.Application;
using AgentHarness.Core.Domain;
using AgentHarness.Evaluation.Simulation;

namespace AgentHarness.Evaluation.ScenarioCatalog;

/// <summary>Loads the separate transfer evaluation tasks.</summary>
public static class TransferScenarios
{
    /// <summary>Gets the content version of the transfer tasks.</summary>
    public static string Version()
    {
        using var stream = typeof(TransferScenarios).Assembly.GetManifestResourceStream("AgentHarness.Evaluation.transfer.json")
            ?? throw new InvalidDataException("Missing transfer tasks.");

        string hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(stream));

        string version = "transfer-2-" + hash;

        return version;
    }

    /// <summary>Returns the development and reserved tasks.</summary>
    public static IEnumerable<Scenario> All()
    {
        using var stream = typeof(TransferScenarios).Assembly.GetManifestResourceStream("AgentHarness.Evaluation.transfer.json")
            ?? throw new InvalidDataException("Missing transfer tasks.");

        using var document = JsonDocument.Parse(stream);

        foreach (var task in document.RootElement.EnumerateArray())
        {
            yield return Create(task);
        }
    }

    private static Scenario Create(JsonElement task)
    {
        string id = task.GetProperty("id").GetString()!;

        string area = task.GetProperty("area").GetString()!;

        string difficulty = task.GetProperty("difficulty").GetString()!;

        string split = task.GetProperty("split").GetString()!;

        string prompt = task.GetProperty("prompt").GetString()!;

        string expected = task.GetProperty("expected").GetString()!;

        string? output = task.GetProperty("output").GetString();

        var files = task.GetProperty("files").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString()!);

        SimulationSpec? simulation = LoadSimulation(task);

        bool extension = task.TryGetProperty("extension", out var flag) && flag.GetBoolean();

        var script = BuildScript(files.Keys, simulation, output, expected, extension);

        bool Validate(string root, State state)
        {
            if (output == null)
            {
                bool answer = state.Answer.Trim().ReplaceLineEndings("\n") == expected;

                return answer;
            }

            string path = Path.Combine(root, output);

            bool matches = File.Exists(path) && File.ReadAllText(path).ReplaceLineEndings("\n").TrimEnd('\n') == expected;

            return matches;
        }

        var scenario = new Scenario(id, "transfer-" + split, prompt, files, [.. script], Validate, output,
            Area: area, Difficulty: difficulty, Simulation: simulation, RequiresExtension: extension);

        return scenario;
    }

    private static SimulationSpec? LoadSimulation(JsonElement task)
    {
        if (!task.TryGetProperty("simulation", out var spec))
        {
            return null;
        }

        var simulation = spec.Deserialize<SimulationSpec>(Wire.Json) ?? throw new InvalidDataException("Invalid simulation.");

        return simulation;
    }

    private static List<Delta> BuildScript(IEnumerable<string> files, SimulationSpec? simulation, string? output,
        string expected, bool extension)
    {
        var script = files.Select(Read).ToList();

        if (simulation != null)
        {
            script = SimulatedScript(simulation);
        }

        if (extension)
        {
            script.Add(new(Call: new(BuiltinToolNames.SearchTools, Wire.Encode(new
            {
                query = "task extensions"
            }))));

            script.Add(new(Call: new(TaskToolNames.Write, Wire.Encode(new
            {
                path = "instructions.md",
                content = "Check the contract and inputs before writing the result."
            }))));

            script.Add(new(Call: new(TaskToolNames.Read, Wire.Encode(new
            {
                path = "instructions.md"
            }))));
        }

        if (output != null)
        {
            script.Add(new(Call: new(BuiltinToolNames.SearchTools, Wire.Encode(new
            {
                query = BuiltinToolNames.WriteFile
            }))));

            script.Add(new(Call: new(BuiltinToolNames.WriteFile, Wire.Encode(new
            {
                path = output,
                content = expected
            }))));
        }

        script.Add(new(output == null ? expected : "Done."));

        return script;
    }

    private static List<Delta> SimulatedScript(SimulationSpec spec)
    {
        List<Delta> script = [new(Call: new("sim_list"))];

        foreach (string key in spec.Reads)
        {
            script.Add(new(Call: new("sim_read", Wire.Encode(new
            {
                key
            }))));
        }

        foreach (var (key, value) in spec.Writes)
        {
            int version = 1;

            if (spec.Conflict.Contains(key))
            {
                script.Add(Write(key, value, version));

                script.Add(new(Call: new("sim_read", Wire.Encode(new
                {
                    key
                }))));

                version++;
            }

            script.Add(Write(key, value, version));
        }

        return script;
    }

    private static Delta Write(string key, string value, int version)
    {
        var delta = new Delta(Call: new("sim_write", Wire.Encode(new
        {
            key,
            value,
            version
        })));

        return delta;
    }

    private static Delta Read(string path)
    {
        var delta = new Delta(Call: new(BuiltinToolNames.ReadFile, Wire.Encode(new
        {
            path
        })));

        return delta;
    }
}
