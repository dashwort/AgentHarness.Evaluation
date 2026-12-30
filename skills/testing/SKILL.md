---
name: testing
description: Choose tests for a behavior change, run them, and interpret failures.
---

1. Identify the public contract and its observable side effects. Start with a normal case, boundary case and denied operation.
2. Isolate writable fixtures per run. Include cancellation and retry when the operation can fail partway.
3. Run the smallest relevant test target, record its exit code and inspect failures before expanding coverage.
4. Run declared checks exactly on the final inputs. Repeat them on resume. Report counts, skips and blocked integrations.
