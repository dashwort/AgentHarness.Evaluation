using AgentHarness.Adapters.Models.Providers;
using System.Text.Json;
using AgentHarness.EvalCli.Localization;

namespace AgentHarness.EvalCli.Configuration;

static class Options
{
    public static string Help => CliText.Get("Help");

    static readonly HashSet<string> Flags = ["help", "json", "network", "no-filesystem", "text-only", "no-stream",
        "think", "trust-project", "git-push", "external-messaging", "no-commands", "review-files"];

    static readonly HashSet<string> Strings = ["config", "provider", "model", "endpoint", "workspace", "state",
        "access", "execution", "input-price", "output-price", "window", "turns", "actions", "tokens", "cost", "seconds",
        "retries", "repeats", "context", "results", "name", "suite", "repeat", "task", "baseline", "candidate",
        "format", "id", "mcp", "run-id", "model-profile", "output", "tool-chars", "compact-at", "compact-to"];

    static readonly HashSet<string> PermissionKeys = ["network", "git-push", "external-messaging", "no-filesystem"];

    static readonly HashSet<string> ReplayKeys = ["name", "candidate", "results", "state"];

    static readonly HashSet<string> ResumeKeys = ["name", "run-id", "provider", "model", "endpoint",
        "window", "text-only", "no-stream", "think", "input-price", "output-price", "results", "state", "config"];

    static string Key(string name)
    {
        var key = name switch
        {
            "approvalMode" or "profile" or "mode" => "access",
            "filesystem" => "no-filesystem",
            "gitPush" => "git-push",
            "externalMessaging" => "external-messaging",
            "maxTurns" => "turns",
            "maxRuntimeSeconds" => "seconds",
            "maxRetries" => "retries",
            "maxCostUsd" => "cost",
            _ => name
        };

        return key;
    }

    static string Value(string name, string value)
    {
        if (Key(name) == "access" && name != "access" && value.Equals("FullAccess", StringComparison.OrdinalIgnoreCase))
        {
            return "LegacyFullAccess";
        }

        if (name == "filesystem")
        {
            string filesystemValue = value.ToLowerInvariant() switch
            {
                "workspace" => "false",
                "deny" => "true",
                _ => throw new ArgumentException(CliText.Get("ExpectedWorkspace"))
            };

            return filesystemValue;
        }

        if (Key(name) == "execution" && value.Equals("sandbox", StringComparison.OrdinalIgnoreCase))
        {
            return "Docker";
        }

        if (Flags.Contains(Key(name)))
        {
            string flagValue = value.ToLowerInvariant() switch
            {
                "true" or "allow" => "true",
                "false" or "deny" => "false",
                _ => throw new ArgumentException(CliText.Format("InvalidSetting", name))
            };

            return flagValue;
        }

        return value;
    }

    public static (Dictionary<string, string>, List<string>) Parse(string[] args)
    {
        var options = new Dictionary<string, string>();

        var words = new List<string>();

        for (int i = 0; i < args.Length; i++)
        {
            if (!args[i].StartsWith("--"))
            {
                words.Add(args[i]);

                continue;
            }

            ParseOption(args, ref i, options);
        }

        ValidateEvaluationCommand(words, options);

        MergeConfig(options);

        if (options.TryGetValue("provider", out var kind) && !ProviderCatalog.Presets.Any(p => p.Provider == kind))
        {
            throw new ArgumentException("Unknown provider. Run models list to see provider IDs.");
        }

        ValidateResume(words, options);

        ValidateNumbers(options);

        var parsed = (options, words);

        return parsed;
    }

    static void ParseOption(string[] args, ref int index, Dictionary<string, string> options)
    {
        var name = args[index][2..];

        var key = Key(name);

        bool hasValue = index + 1 < args.Length && !args[index + 1].StartsWith("--");

        if (Flags.Contains(key))
        {
            ParseFlag(args, ref index, options, name, key, hasValue);

            return;
        }

        if (Strings.Contains(key) && hasValue)
        {
            options.Add(key, Value(name, args[++index]));

            return;
        }

        throw new ArgumentException(CliText.Format("UnknownOption", key));
    }

    static void ParseFlag(string[] args, ref int index, Dictionary<string, string> options,
        string name, string key, bool hasValue)
    {
        bool explicitValue = hasValue && IsFlagValue(args[index + 1]);

        bool permission = PermissionKeys.Contains(key);

        if (!explicitValue && hasValue && permission)
        {
            throw new ArgumentException(CliText.Format("InvalidPermission", name));
        }

        if (!explicitValue && name != key)
        {
            throw new ArgumentException(CliText.Format("MissingValue", name));
        }

        string value = "true";

        if (explicitValue)
        {
            value = Value(name, args[++index]);
        }

        options.Add(key, value);
    }

    static bool IsFlagValue(string value)
    {
        bool named = value.ToLowerInvariant() is "allow" or "deny" or "workspace";

        bool valid = named || bool.TryParse(value, out _);

        return valid;
    }

    static void ValidateEvaluationCommand(List<string> words, Dictionary<string, string> options)
    {
        if (words.Count != 1 && !options.ContainsKey("help"))
        {
            throw new ArgumentException(CliText.Get("EvalUsage"));
        }

        bool invalidReplay = words.FirstOrDefault() == "replay" &&
            options.Keys.Any(k => !ReplayKeys.Contains(k));

        if (invalidReplay)
        {
            throw new ArgumentException(CliText.Get("ReplayOptions"));
        }
    }

    static void MergeConfig(Dictionary<string, string> options)
    {
        if (!options.TryGetValue("config", out var path))
        {
            return;
        }

        using var file = JsonDocument.Parse(File.ReadAllText(path));

        MergeElement(file.RootElement, options);
    }

    static void MergeElement(JsonElement element, Dictionary<string, string> options)
    {
        foreach (var property in element.EnumerateObject())
        {
            if (property.Name is "permissions" or "limits")
            {
                MergeElement(property.Value, options);

                continue;
            }

            var normalized = Key(property.Name);

            if (!Flags.Contains(normalized) && !Strings.Contains(normalized))
            {
                throw new ArgumentException(CliText.Format("UnknownConfig", property.Name));
            }

            options.TryAdd(normalized, Value(property.Name, property.Value.ToString()));
        }
    }

    static void ValidateResume(List<string> words, Dictionary<string, string> options)
    {
        bool resume = words.SequenceEqual(["resume"]) && !options.ContainsKey("help");

        if (!resume)
        {
            if (options.ContainsKey("run-id"))
            {
                throw new ArgumentException(CliText.Get("RunIdRequiresResume"));
            }

            return;
        }

        bool missing = !options.ContainsKey("name");

        bool invalidId = !Guid.TryParseExact(options.GetValueOrDefault("run-id"), "N", out _);

        bool extra = options.Keys.Any(k => !ResumeKeys.Contains(k));

        if (missing || invalidId || extra)
        {
            throw new ArgumentException(CliText.Get("ResumeOptions"));
        }
    }

    static void ValidateNumbers(Dictionary<string, string> options)
    {
        foreach (var key in new[] { "input-price", "output-price", "cost" })
        {
            if (!options.TryGetValue(key, out var price))
            {
                continue;
            }

            bool valid = decimal.TryParse(price, System.Globalization.NumberStyles.Number,
                System.Globalization.CultureInfo.InvariantCulture, out var amount);

            if (!valid || amount < 0)
            {
                throw new ArgumentException(CliText.Format("NonnegativeAmount", key));
            }
        }

        if (!options.TryGetValue("repeats", out var repetitionLimit))
        {
            return;
        }

        bool validRepeat = int.TryParse(repetitionLimit, out var allowed);

        if (!validRepeat || allowed <= 0)
        {
            throw new ArgumentException(CliText.Get("PositiveRepeats"));
        }
    }
}
