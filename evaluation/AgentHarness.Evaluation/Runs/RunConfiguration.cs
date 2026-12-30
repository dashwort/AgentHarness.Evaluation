using AgentHarness.Domain;
using AgentHarness.Ports.Outbound;

namespace AgentHarness.Evaluation.Runs;

/// <summary>Provides run configuration for the agent runtime.</summary>
public record RunConfiguration(bool Scripted, string Provider, string Fingerprint, Capabilities Capabilities)
{
    /// <summary>Only the evaluator can classify a known transport as live.</summary>
    public RunOrigin Origin
    {
        get; init;
    }

    /// <summary>Captures a provider without recording credentials or endpoint details.</summary>
    public static RunConfiguration Capture(IModelProvider? live)
    {
        var provider = live ?? throw new ArgumentNullException(nameof(live));

        var hash = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(provider.Identity));

        var name = (provider as LiveTransport)?.Name ?? provider.GetType().Name;

        RunConfiguration captureResult = new(false, name, Convert.ToHexString(hash), provider.Capabilities)
        {
            Origin = provider switch
            {
                LiveTransport => RunOrigin.Live,
                _ => RunOrigin.Custom
            }
        };

        return captureResult;
    }
}
