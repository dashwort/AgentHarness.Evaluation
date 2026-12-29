using AgentHarness.Protocol;
using AgentHarness.Domain;
using AgentHarness.Ports.Outbound;
using AgentHarness.Evaluation.Simulation;

namespace AgentHarness.Evaluation.ScenarioCatalog;

internal sealed class TransferTools(IToolSet workspace, IPermissionPolicy policy, SimulatedService service)
    : IToolSet
{
    private static readonly Tool[] SimTools =
    [
        new("sim_list", "List simulated service keys.", Initial: true),
        new("sim_read", "Read a simulated resource and version.",
            """{"type":"object","properties":{"key":{"type":"string"}},"required":["key"]}""", true),
        new("sim_write", "Update a simulated resource using its current version.",
            """{"type":"object","properties":{"key":{"type":"string"},"value":{"type":"string"},"version":{"type":"integer"}},"required":["key","value","version"]}""", true)
    ];

    public IReadOnlyList<Tool> Tools => [.. workspace.Tools, .. SimTools];

    public string Summary => workspace.Summary;

    public async ValueTask<Output> ExecuteAsync(Call call, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();

        if (SimTools.Any(tool => tool.Name == call.Name))
        {
            string name = call.Name == "sim_write" ? BuiltinToolNames.WriteFile : BuiltinToolNames.ReadFile;

            if (!await policy.AllowAsync(new(name, """{"path":"."}"""), token))
            {
                var denied = new Output("Permission denied.", true, Denied: true);

                return denied;
            }
        }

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
