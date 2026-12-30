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

## Declared checks and replay

Evaluation 0.6.0 uses runtime 0.6.0. Keep `checkpoint.json` and `history.jsonl` together for each v4 runtime session. The evaluation manifest and tape format 4 remain separate. [Resuming an evaluation](benchmarks/RESUME.md) restarts an interrupted trial with fresh sessions.

Custom scenarios can set `Requirements` in a C# initializer. For example, `Requirements = [new("./test.ps1")]` matches the command allowed by the `permission-test` fixture. Only the permissions group enables commands. Declaring a check grants no permission. Scoring independently checks command receipts and matching project input fingerprints before and after execution and at completion. A changed input can invalidate an earlier pass. An empty list adds no command requirement.

Replay accepts tape format 4. Record new tapes for this version and keep older recordings with the build that created them. Offline replay does not qualify as a live run.

See the [benchmark guide](benchmarks/README.md) and [resuming a run](benchmarks/RESUME.md) for details.
