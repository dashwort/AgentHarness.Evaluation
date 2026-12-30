using AgentHarness.Composition;
using AgentHarness.EvalCli.Configuration;
using AgentHarness.EvalCli.Evaluation;
using AgentHarness.EvalCli.Localization;
using AgentHarness.Domain;
using AgentHarness.Evaluation.Runs;
using AgentHarness.Ports.Outbound;

namespace AgentHarness.EvalCli.Hosting;

internal sealed class CliApplication(Dictionary<string, string> initialOptions, List<string> initialWords)
    : CliSettings(initialOptions, initialWords)
{
    public async Task<int> Run(CancellationToken token)
    {
        if (Flag("help"))
        {
            Console.WriteLine(Options.Help);

            return 0;
        }

        var user = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        var home = Path.GetFullPath(Get("state", Path.Combine(user, ".agentharness")));

        using var handler = new HttpClientHandler
        {
            AllowAutoRedirect = false
        };

        using var http = new HttpClient(handler)
        {
            Timeout = Timeout.InfiniteTimeSpan
        };

        var connection = await ResolveAsync(http, token);

        var profile = CreateProfile();

        var model = CreateModel(http, profile, connection);

        var limits = CreateLimits(profile);

        var skills = RuntimeFactory.CreateSkills([Path.Combine(AppContext.BaseDirectory, "skills")]);

        int exitCode = await new CliEvaluation(options, words).Evaluate(home, skills, model, limits, token);

        return exitCode;
    }

    ModelProfile CreateProfile()
    {
        var identifier = Get("model", "unselected");

        var profile = ProviderConnection.Defaults(Get("provider", ""), identifier);

        if (options.TryGetValue("model-profile", out var profileFile))
        {
            profile = System.Text.Json.JsonSerializer.Deserialize<ModelProfile>(File.ReadAllText(profileFile),
                new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true })
                ?? throw new ArgumentException(CliText.Get("InvalidModelProfile"));
        }

        profile = profile with
        {
            Window = Number("window", profile.Window),
            Output = Number("output", profile.Output),
            ToolChars = Number("tool-chars", profile.ToolChars),
            CompactAt = Number("compact-at", profile.CompactAt),
            CompactTo = Number("compact-to", profile.CompactTo)
        };

        profile.Apply(new Limits());

        return profile;
    }

    private async Task<ProviderConnection?> ResolveAsync(HttpClient http, CancellationToken token)
    {
        bool inference = words[0] is "run" or "resume";

        if (!inference)
        {
            return null;
        }

        var connection = ResolveConnection();

        string identifier = Get("model", connection.Model);

        if (string.IsNullOrWhiteSpace(identifier))
        {
            var available = await connection.ListAsync(http, token);

            identifier = connection.SelectModel(available) ?? throw new ArgumentException("Select --model. Available models: " + string.Join(", ", available));
        }

        options["provider"] = connection.Provider;

        options["model"] = identifier;

        options["endpoint"] = connection.Endpoint;

        if (!options.ContainsKey("model-profile") && connection.Window != 32768)
        {
            options.TryAdd("window", connection.Window.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        options.TryAdd("think", connection.Think.ToString());

        return connection;
    }

    private ProviderConnection ResolveConnection()
    {
        var profile = new ProviderConnection(options.GetValueOrDefault("provider"), options.GetValueOrDefault("endpoint"));

        return profile;
    }

    IModelProvider? CreateModel(HttpClient http, ModelProfile profile, ProviderConnection? connection)
    {
        if (connection == null)
        {
            return null;
        }

        var identifier = options["model"];

        var caps = new Capabilities(identifier, !Flag("text-only"), !Flag("no-stream"),
            Price("input-price"), Price("output-price"), profile.Window);

        var model = new LiveTransport(connection, http, caps, Flag("think"));

        return model;
    }

    Limits CreateLimits(ModelProfile profile)
    {
        var limits = new Limits(Number("turns", 20), Number("actions", 32), Number("tokens", (int)Math.Min(int.MaxValue, Math.Max(60000L, profile.Window * 20L))),
            Price("cost"), Number("seconds", 300), Number("retries", 2), Number("repeats", 2), Number("context", profile.Window));

        limits = profile.Apply(limits) with
        {
            Context = Number("context", profile.Window)
        };

        return limits;
    }
}
