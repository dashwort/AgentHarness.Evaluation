# AgentHarness Evaluation

Run repeatable agent trials and compare saved results using the standalone evaluation CLI.

## Get started

Use the .NET SDK specified in `global.json`. Configure the GitHub Packages source in `NuGet.Config` with access to the package feed, then run:

```powershell
dotnet restore
dotnet test -c Release --no-restore
dotnet run --project src/AgentHarness.EvalCli -- --help
```

The `AgentHarness.EvalCli` package can also be installed as a .NET tool from its package source. Use `agentharness-eval --help` to see its commands.

See the [benchmark guide](benchmarks/README.md) and [resuming a run](benchmarks/RESUME.md) for details.
