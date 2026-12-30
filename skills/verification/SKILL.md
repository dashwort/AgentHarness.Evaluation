---
name: verification
description: Verify an implementation against acceptance criteria before reporting success.
---

1. Map each criterion to observable evidence. Inspect the actual diff and affected entry points.
2. Run declared commands exactly as listed. In Project mode each command needs fresh approval. Stop on refusal.
3. After edits, input-changing checks, unrelated commands or resume, rerun all required checks on stable inputs. A checked plan item or successful launcher alone proves little.
4. Use the runtime’s committed results for verification. A trace event or a log entry alone cannot prove completion. Report failures, missing checks and limits. Never replay a pending effect automatically.
