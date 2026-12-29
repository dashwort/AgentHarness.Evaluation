using AgentHarness.Core.Application;

namespace AgentHarness.EvalCli.Configuration;

internal abstract class CliSettings(Dictionary<string, string> initialOptions, List<string> initialWords)
{
    protected readonly Dictionary<string, string> options = initialOptions;

    protected readonly List<string> words = initialWords;

    protected string Get(string key, string fallback)
    {
        string value = options.GetValueOrDefault(key, fallback);

        return value;
    }

    protected bool Flag(string key)
    {
        bool value = bool.Parse(Get(key, "false"));

        return value;
    }

    protected int Number(string key, int fallback)
    {
        int value = int.Parse(Get(key, fallback.ToString()));

        return value;
    }

    protected decimal? Price(string key)
    {
        if (!options.TryGetValue(key, out var value))
        {
            return null;
        }

        decimal amount = decimal.Parse(value);

        return amount;
    }

    protected static void Print(object item)
    {
        Console.WriteLine(Wire.Encode(item));
    }

}
