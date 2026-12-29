using System.Security.Cryptography;
using AgentHarness.Core.Application;

namespace AgentHarness.Evaluation.Runs;

internal record Manifest(RunPlan Plan, List<CompletedTrial> Completed, string? Checksum = null)
{
    /// <summary>Performs digest.</summary>
    public string Digest()
    {
        string returnValue = Convert.ToHexString(SHA256.HashData(
        System.Text.Encoding.UTF8.GetBytes(Wire.Encode(this with
        {
            Checksum = null
        }))));

        return returnValue;
    }
}
