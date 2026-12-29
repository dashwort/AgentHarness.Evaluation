using AgentHarness.Core.Domain;
using AgentHarness.Core.Ports.Outbound;
using AgentHarness.Evaluation.Simulation;

namespace AgentHarness.Evaluation.ScenarioCatalog;

internal sealed class TransferTools(IToolRegistry registry, IToolExecutor workspace, IPermissionPolicy policy, SimulatedService service)
    : IToolRegistry, IToolExecutor, IPermissionPolicy
{
    private static readonly Tool[] SimTools =
    [
        new("sim_list", "List simulated service keys.", Initial: true),
        new("sim_read", "Read a simulated resource and version.",
            """{"type":"object","properties":{"key":{"type":"string"}},"required":["key"]}""", true),
        new("sim_write", "Update a simulated resource using its current version.",
            """{"type":"object","properties":{"key":{"type":"string"},"value":{"type":"string"},"version":{"type":"integer"}},"required":["key","value","version"]}""", true)
    ];

    public IReadOnlyList<Tool> Tools => [.. registry.Tools, .. SimTools];

    public string Summary => policy.Summary;

    public ValueTask<bool> AllowAsync(Call call, CancellationToken token)
    {
        if (call.Name is "sim_list" or "sim_read" or "sim_write")
        {
            string name = call.Name == "sim_write" ? BuiltinToolNames.WriteFile : BuiltinToolNames.ReadFile;

            var allowed = policy.AllowAsync(new(name, """{"path":"."}"""), token);

            return allowed;
        }

        var result = policy.AllowAsync(call, token);

        return result;
    }

    public async ValueTask<Output> ExecuteAsync(Call call, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();

        if (call.Name == "sim_list")
        {
            var list = service.List();

            return list;
        }

        if (call.Name == "sim_read")
        {
            var read = service.Read(call.Require("key"));

            return read;
        }

        if (call.Name == "sim_write")
        {
            var write = service.Write(call.Require("key"), call.Require("value"), int.Parse(call.Require("version")));

            return write;
        }

        var result = await workspace.ExecuteAsync(call, token);

        return result;
    }
}
