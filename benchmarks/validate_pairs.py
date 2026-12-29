"""Run alternating pairs of frozen CLI builds under one explicit configuration."""
import argparse
import json
import statistics
import subprocess
from pathlib import Path

LEGACY_FIELDS = {"turns", "actions", "tokens", "cost", "seconds", "retries", "repeats", "context"}
PROFILE = {"output": 2048, "toolChars": 1800, "compactAt": 85, "compactTo": 65}
PROFILE_OPTIONS = ["--output", "--tool-chars", "--compact-at", "--compact-to"]


def profile_flags(help_text):
    options = set(help_text.split())
    supported = options.intersection(PROFILE_OPTIONS)
    if supported == set(PROFILE_OPTIONS):
        return [arg for name, value in zip(PROFILE_OPTIONS, PROFILE.values()) for arg in (name, str(value))]
    if not supported and {"--tokens", "--context", "--seconds"} <= options:
        return []
    raise ValueError("Unknown CLI profile. Require the legacy or complete profile option set.")


def settings(report, key):
    value = report.get(key)
    if key == "limits" and isinstance(value, dict) and value.keys() == LEGACY_FIELDS:
        # The legacy CLI fixed output and page limits. Its compactor had no
        # configurable thresholds. Compare only to the standard modern profile.
        return {**value, **PROFILE}
    return value


def alternate(rounds):
    for number in range(1, rounds + 1):
        order = ("baseline", "candidate")
        for label in order if number % 2 else reversed(order):
            yield number, label


def summarize(pairs):
    shared = [b["durationMs"] - a["durationMs"] for _, a, b in pairs if a["passed"] and b["passed"]]
    result = {
        "pairs": len(pairs),
        "sharedPasses": len(shared),
        "pairedMedianDeltaMs": statistics.median(shared) if shared else None,
        "regressions": [key for key, a, b in pairs if a["passed"] and not b["passed"]],
        "gains": [key for key, a, b in pairs if not a["passed"] and b["passed"]],
    }
    for index, label in enumerate(("baseline", "candidate"), start=1):
        rows = [pair[index] for pair in pairs]
        result[label] = {
            "passed": sum(row["passed"] for row in rows),
            "actions": sum(row["metrics"]["actions"] for row in rows),
            "durationMs": sum(row["durationMs"] for row in rows),
        }
    return result


def index(report):
    rows = {row["id"]: row for row in report["rows"]}
    if not rows or len(rows) != len(report["rows"]):
        raise ValueError("Expected one row per task and run")
    return rows


def compare(before, after):
    reference = before[0]
    pairs = []
    for number, (first, second) in enumerate(zip(before, after, strict=True), 1):
        for key in ("suite", "taskVersion", "model", "configuration", "limits"):
            expected = settings(reference, key)
            if not expected or expected != settings(first, key) or expected != settings(second, key):
                raise ValueError(f"Missing or mismatched {key} in round {number}")
        a, b = index(first), index(second)
        if a.keys() != b.keys() or a.keys() != index(reference).keys():
            raise ValueError(f"Task IDs differ in round {number}")
        pairs.extend((f"{task}#{number}", a[task], b[task]) for task in a)

    groups = {"all": summarize(pairs)}
    for category in ("group", "area", "difficulty"):
        labels = sorted({a[category] for _, a, _ in pairs if a.get(category)})
        for name in labels:
            groups[category + ":" + name] = summarize([p for p in pairs if p[1].get(category) == name])
    return groups


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("baseline", type=Path)
    parser.add_argument("candidate", type=Path)
    parser.add_argument("results", type=Path)
    parser.add_argument("--rounds", type=int, default=4)
    parser.add_argument("--provider", choices=["ollama", "openai", "anthropic", "gemini", "openrouter", "groq", "mistral", "deepseek", "xai", "compatible"], required=True)
    parser.add_argument("--model", required=True)
    parser.add_argument("--endpoint", required=True)
    parser.add_argument("--suite", default="core")
    parser.add_argument("--task")
    args = parser.parse_args()
    if args.rounds < 2 or args.rounds % 2:
        parser.error("Use an even number of rounds, at least two.")
    flags = ["--provider", args.provider, "--model", args.model, "--endpoint", args.endpoint,
             "--window", "8192", "--context", "8192",
             "--tokens", "60000", "--turns", "20", "--actions", "32", "--seconds", "360",
             "--retries", "2", "--repeats", "2",
             "--suite", args.suite, "--repeat", "1", "--state", str(args.results.resolve() / "state"),
             "--results", str(args.results.resolve())]
    if args.task:
        flags.extend(["--task", args.task])
    reports = {"baseline": [], "candidate": []}
    profiles = {}
    for label in reports:
        help_run = subprocess.run(["dotnet", str(getattr(args, label)), "--help"],
                                  capture_output=True, text=True, check=True)
        profiles[label] = profile_flags(help_run.stdout)
    args.results.mkdir(parents=True)
    for number, label in alternate(args.rounds):
        name = f"{label}-{number}"
        print(name, flush=True)
        command = ["dotnet", str(getattr(args, label)), "run", "--name", name, *flags, *profiles[label]]
        report = args.results / name / "report.json"
        with (args.results / (name + ".log")).open("w") as log:
            run = subprocess.run(command, stdout=log, stderr=subprocess.STDOUT)
        if run.returncode not in (0, 1) or not report.is_file():
            raise RuntimeError(f"Run failed. See {name}.log")
        reports[label].append(json.loads(report.read_text(encoding="utf-8")))
        if len(reports["baseline"]) == len(reports["candidate"]):
            groups = compare(reports["baseline"], reports["candidate"])
            (args.results / "pairs.json").write_text(json.dumps(groups, indent=2), encoding="utf-8")


if __name__ == "__main__":
    main()
