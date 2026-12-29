using System.Globalization;
using System.Resources;

namespace AgentHarness.EvalCli.Localization;

internal static class CliText
{
    private static readonly ResourceManager Resources = new("AgentHarness.EvalCli.CliStrings", typeof(CliText).Assembly);

    internal static string Get(string key)
    {
        var text = Resolve(Resources, key, CultureInfo.CurrentUICulture);

        return text;
    }

    internal static string Format(string key, params object?[] arguments)
    {
        var text = Format(Resources, key, CultureInfo.CurrentUICulture, arguments);

        return text;
    }

    internal static string Format(ResourceManager resources, string key, CultureInfo culture, params object?[] arguments)
    {
        var template = Resolve(resources, key, culture);

        var text = string.Format(CultureInfo.CurrentCulture, template, arguments);

        return text;
    }

    internal static string Resolve(ResourceManager resources, string key, CultureInfo culture)
    {
        var text = resources.GetString(key, culture) ?? throw new MissingManifestResourceException(key);

        return text;
    }
}
