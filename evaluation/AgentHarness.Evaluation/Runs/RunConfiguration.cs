using AgentHarness.Core.Domain;
using AgentHarness.Core.Ports.Outbound;

namespace AgentHarness.Evaluation.Runs;

/// <summary>Provides run configuration for the agent runtime.</summary>
public record RunConfiguration(bool Scripted, string Provider, string Fingerprint, Capabilities Capabilities)
{
    /// <summary>Performs capture.</summary>
    public static RunConfiguration Capture(IModelProvider? live)
    {
        var provider = live ?? throw new ArgumentNullException(nameof(live));

        var hash = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(provider.Identity));

        RunConfiguration captureResult = new(false, provider.GetType().Name, Convert.ToHexString(hash), provider.Capabilities);

        return captureResult;
    }
}
