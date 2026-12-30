# Resume an interrupted evaluation

Find the 32-character run ID under the results directory in the named run's folder. Check its `manifest.json` for the original settings. Use the same binary, results directory, provider, model and provider options.

```powershell
dotnet run --no-build --project src/AgentHarness.EvalCli -- resume --name current --run-id <id> --provider ollama --model qwen3.5:9b
```

Replace `<id>` with the selected run ID. Add `--results DIR` if the original run used a custom directory. The manifest supplies the suite, task, repeats and limits. Each committed trial keeps its original result, including failures. An interrupted trial starts again with fresh files and sessions. Its earlier directory is kept under `interrupted-<guid>`.

Resume checks the writer lock, run identity, revision, provider fingerprint and origin, task version, recording format and completed recordings before calling the provider. Only interrupted runs with a manifest can resume. Completed runs can be replayed offline with the matching evaluator. Older runs require their original executable and packages. Keep their results intact and choose a fresh name for a new evaluation.
