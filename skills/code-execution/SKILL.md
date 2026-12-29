---
name: code-execution
description: Choose and run Python, JavaScript or C# for repeatable calculations or checks.
---

1. Inspect the active execution policy. Use an offline snippet with explicit inputs. Print only the result needed.
2. For a workspace request, print a single object such as {"name":"read_file","arguments":{"path":"sample.txt"}}.
3. The host checks this action separately. Inspect the returned failure or output before using it.
4. Stop after a policy denial and choose an allowed operation. Never treat a timeout as success.
