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

Offline tests exercise the scoring and replay paths. Production scoring reads typed execution records, goal definitions and the trial workspace. The enforcement tests reject dependencies on chat history, display text or reference scripts. Only a live run from the evaluation host can qualify for the release gate.

See the [benchmark guide](benchmarks/README.md) and [resuming a run](benchmarks/RESUME.md) for details.
