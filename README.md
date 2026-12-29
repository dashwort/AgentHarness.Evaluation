# AgentHarness Evaluation

Run repeatable agent trials and compare saved results with the standalone CLI.


## Build and release

Use the .NET SDK in global.json and a full checkout. Open a pull request against main.
The required verify job builds and tests the solution. Nerdbank.GitVersioning
calculates the release version from version.json and Git history on main.

Configure [GitHub Packages](https://docs.github.com/packages/working-with-a-github-packages-registry/working-with-the-nuget-registry)
for the github source in NuGet.Config. Use a classic token with read:packages in your user credential store.
Run dotnet restore and dotnet test -c Release --no-restore.

    dotnet run --project src/AgentHarness.EvalCli -- --help

Install the AgentHarness.EvalCli package as a .NET tool with dotnet tool install --global AgentHarness.EvalCli.
Replace the old CLI prefix and eval keyword with agentharness-eval. Examples include agentharness-eval run and agentharness-eval replay.
See [benchmark commands](benchmarks/README.md) and [resuming a run](benchmarks/RESUME.md).
