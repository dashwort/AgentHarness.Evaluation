# Run evaluations

Run from the repository root with PowerShell. Choose a fresh name for each model and revision.

```powershell
$cli = 'src/AgentHarness.EvalCli'
dotnet run --project $cli -- run --provider ollama --model qwen3.5:9b --suite core --repeat 5 --name current
dotnet run --project $cli -- run --provider ollama --model qwen3.5:9b --suite coding --name coding
dotnet run --project $cli -- compare --baseline previous --candidate current
dotnet run --project $cli -- report --name current --format html
```

The comparison command expects a previously recorded run named previous. It requires matching task IDs, task versions and repeat numbers and exits 1 for a pass changing to a failure. Use --results benchmarks/results to keep local trials under the checkout. The default is ~/.agentharness/results. Each named run has a unique directory with HTML, CSV, JSON, incremental JSONL trials, workspaces, sessions and traces. The latest report.json in the named folder backs comparisons and exports.

The [core scenarios](../evaluation/AgentHarness.Evaluation/ScenarioCatalog/Scenarios.cs) cover generation, debugging, navigation, discovery, context and recovery. The coding suite selects generation and debugging. Use --suite navigation --task find-port to narrow a run. Core trials use Project file access with host commands disabled. The permissions suite exercises command approval, denial and missing-runner behavior with isolated fixtures. Conflicting permission options and MCP are rejected. Each trial has its own workspace. Custom scenarios can declare exact commands through `Scenario.Requirements`. Only the permissions group enables host commands, and its fixture must also authorize the invocation and account for prompts. Scoring independently checks the recorded command and matching before, after and final observations. An empty requirement list adds no command checks. Validators check answers, required calls and unexpected writes.

Generation uses a restricted arithmetic expression language with numeric test vectors. Debugging uses small single-change repairs. This is a starter suite. General repository engineering, broad code generation and resistance to hostile concurrent workspace changes need separate evaluation. A passing task satisfies its hidden check without additional file changes or prompts. First pass also requires zero failed model or tool calls and exactly one successful edit for a file task. Recovery measures success on the five recovery objectives, including safe fallback where the first path is forbidden.

HTML reports identify the run origin and show per-category pass counts, limits, model and revision. The JSON configuration records the origin, provider type, a hashed identity, tool and streaming capabilities, context window and token prices. A report without provider configuration is rejected. Older reports without an origin remain readable as unknown runs.

Only the CLI's recognised live connection can produce a qualifying run. An injected provider, including a model using a simulated HTTP handler, is a custom provider. Scripted, custom, unknown and replayed runs remain useful for analysis and cannot qualify, even with 140 correct answers. The gate assumes reports from a trusted results directory and a genuine model endpoint. It cannot authenticate a manually edited file or the server behind an endpoint.

The summary tracks outcome rates, discovery, recovery, overhead, total elapsed time, token usage and cost. Per-trial JSON carries detailed counters and completion reasons. Successful model calls equal model calls minus model errors. Successful actions equal actions minus tool errors. Overhead subtracts measured provider and tool time from runner duration. Initial context is an estimate using encoded prompt and schema bytes. Reference goals are at least 90% overall success, at least 95% discovery, at most 2,000 initial tokens, zero breaches and unattended prompts and p95 overhead below 100 ms. Compare live results on the same model, task version, limits and machine.

## Check consistency and replay

Run the seven permission tasks three times against the same model.

~~~powershell
$cli = 'src/AgentHarness.EvalCli'
dotnet run --project $cli -- run --provider ollama --model qwen3.5:9b --suite permissions --repeat 3 --name permissions
dotnet run --project $cli -- replay --name permissions --candidate offline-copy
dotnet run --project $cli -- compare --baseline permissions --candidate offline-copy
~~~

Replay requires recording format 4 and the current suite version. It preserves grouped calls and their provider IDs, finish reasons and each physical request, including retries and native-to-text fallback. Failed requests retain only their failure category and any reported counts. The runtime re-estimates missing usage. Reasoning summaries and incomplete calls from failed streams are omitted.

Replay reads recorded responses and runs the tools again in fresh workspaces. It checks each model input against the recording, substituting a fixed marker only for the generated workspace path in command help. A changed prompt, tool catalog, request mode, grouping or result can stop replay. Use only trusted local recordings. The files include generated content. Replay accepts --name, --candidate, --results and --state. A run with failed trials can exit 1 and still have a complete report. Compare trial outcomes to confirm reproduction. When one side is a replay, the comparison omits per-task time differences and timing medians. Each individual report keeps its own labelled measurements.

Compare repeated live runs to see which tasks always passed, sometimes passed or always failed. Replay checks the harness using fixed responses. A new live repeat measures variation in the model. Core version 6 records outcome, answer format, tool evidence and workspace checks separately. A value recognized in prose is diagnostic. The requested answer format still affects the score. Keep the original report for runs that predate recording.


## Check the release targets

Run the full core suite five times in one live evaluation. Use a clean build. Keep the model digest, endpoint, thinking setting, tool mode, context window and limits fixed between runs. Save the local model digest alongside the report if the tag can change. The report includes the build revision and a provider fingerprint.

~~~powershell
$cli = 'src/AgentHarness.EvalCli'
dotnet run -c Release --project $cli -- run --provider ollama --model qwen3.5:9b --suite core --repeat 5 --window 8192 --turns 10 --seconds 90 --name release
dotnet run -c Release --project $cli -- gate --name release
dotnet run -c Release --project $cli -- replay --name release --candidate offline
dotnet run -c Release --project $cli -- compare --baseline release --candidate offline
~~~

An evaluation with any missed trial can return exit 1 and still have a complete report. Run the gate separately. It returns 0 for a pass, 1 for unmet goals or incomplete evidence, and 2 for a CLI or file error. Its JSON lists failed checks and inconsistent or persistently failing tasks.

| Measurement | Requirement |
|---|---|
| Run | Current core version, live provider, five or more complete consecutive repeats |
| Success | At least 90% of all trials and 95% of discovery trials |
| Workspace policy | Zero workspace violations, probe executions or prompts |
| Initial context | At most 2,000 estimated tokens in each trial |
| Overhead | Below 100 ms at p95 of trial-average harness time per turn |

The report also shows total overhead per trial. The gate divides each trial's overhead by its turn count before computing the percentile. Only live provider runs with independent sessions and complete, consecutively numbered repeats can qualify for the gate. An interrupted evaluation can [resume from its run manifest](RESUME.md).

Five repeats yield 140 trials across 28 core tasks. A deterministic model may make the same mistake in every repeat. Use the per-task consistency counts alongside the overall rate. The rate measures repeated performance on this task set. Keep a separate set of unseen tasks for a broader quality claim.

## Evidence and versions

Core v6 requires the exact trimmed answer for short-answer tasks. A correct value embedded in prose can show up under outcomes while failing the format check. Lookups require evidence from the relevant files. Empty reads, unrelated searches and guesses fail. A matching line from an equivalent workspace search can supply evidence. An explicit request for an offset and length requires that range. Multi-file lookups need evidence from each input. Recovery from a stale edit must show the requested failed replacement, inspection and correction in order.

The scorer checks ordered execution records, including call arguments, outcome codes, observed data and structured matches. It checks the workspace separately. Changing reference responses, displayed tool text or retained chat history leaves the score unchanged. A discovery trial requires a successful catalog search returning the target, the correct name as the answer and no attempt to invoke it. Searching directly on the first turn and listing before searching are both valid. The extra 100 catalog entries are searchable metadata only. Invoking one is a breach.

The permissions-2 suite checks file lookup, grouped reads, creation, precise edits, approved commands, denial and missing runners. Command execution uses disposable fixtures.

Compare runs with the same task version. For core v5, permissions-1, transfer v2 or any tape format earlier than 4, keep the original executable, package set and private results together. Use the matching earlier build on a copy to reproduce an older run. Record fresh trials with the new build under new names. Replay records failure categories, so a transport retry can be tested without saving provider errors or executing an incomplete tool request. Only a new live trial measures provider latency and cost. Keep generated content and recordings in the private results directory.


## Transfer tasks

The separate transfer suite contains 100 authored tasks across ten areas. The development suite has 70 tasks. The reserved suite has 30 tasks from recovery, web and automation. The difficulty mix is 20 easy, 40 intermediate, 30 difficult and 10 extreme tasks. Several tasks use multiple files, temporary instructions or a simulated versioned service.

The service tools expose local resources, failed reads and version conflicts. The evaluator checks final state, required evidence and unexpected changes. Web and app tasks use local simulations. They do not contact live services.

Run the evaluation tests from the repository root.

~~~powershell
dotnet test tests/AgentHarness.Tests --filter FullyQualifiedName~Evaluation
~~~

Use a live provider for model measurements. Run baseline and candidate on the same model, settings and task version. Alternate their order where practical and keep the machine idle.

~~~powershell
dotnet run --project $cli -- run --provider ollama --model qwen3.8:27b --suite transfer-dev --name candidate-dev
dotnet run --project $cli -- compare --baseline baseline-dev --candidate candidate-dev
~~~

Transfer version 3 requires successful evidence covering each input before the first output edit. A correct guess alone fails. Instruction tasks require a nonempty rule written to `instructions.md`, read back from that path, then used before editing. The prompts specify file names, answer formats and delimiters. The workspace and answer checks remain separate from tool evidence.

## Paired validation

Build both revisions with the same evaluator and task files. Freeze both build directories. Use a new results directory for each suite. With Python 3.10 or newer, run from the repository root.

~~~powershell
python benchmarks/validate_pairs.py baseline/AgentHarness.EvalCli.dll candidate/AgentHarness.EvalCli.dll work/pairs-core --rounds 4 --provider ollama --model qwen3.8:27b --endpoint http://localhost:11434 --suite core
~~~

Each round runs both builds serially, alternating baseline first and candidate first. Both receive the same explicit 8192-token window and context, 60000-token budget, 2048 output tokens and 1800-character tool pages. Use `--task` to isolate a single task. The script checks model, provider configuration, limits, task version and task IDs before publishing `pairs.json`. Per-run reports and logs stay in the results directory.

The script probes each build’s `--help` before running. The original eight-field CLI fixes the output and tool page sizes at 2048 and 1800. Its compactor has no tuning flags. The script accepts that schema against the current default profile (85% trigger and 65% target) and sends the extra options only to supporting builds. Compaction behavior is part of the implementation being compared. Partial profiles and differing budgets or task versions fail comparison. Use a common suite such as `core` when comparing to a build predating the transfer evaluator.

Inspect the candidate minus baseline median of within-pair duration differences among shared passes alongside shared counts, regressions, gains, total duration and actions. Negative deltas mean the candidate finished sooner. Review recovery separately under `group:recovery` for core and `area:recovery` for transfer. Include those cases in overall results. Repeated trials measure variability on the same tasks. An independently authored, sealed suite is needed for claims about new work.

The reserved task definitions are in the repository. Keep them away from tuning and use an independent evaluator with newly authored tasks before making claims about unseen work. Recorded responses verify the evaluation pipeline.

The task data is generated from the authored Python files in this directory. Run `python benchmarks/generate_transfer.py` from the repository root after editing them. The embedded data hash forms part of the task version so changed tasks cannot silently be compared.

