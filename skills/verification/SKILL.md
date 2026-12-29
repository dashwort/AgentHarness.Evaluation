---
name: verification
description: Verify an implementation against acceptance criteria before reporting success.
---

1. Turn each criterion into a check with expected output. Inspect the actual diff and affected entry points.
2. Run the public workflow in an isolated workspace. Verify both expected changes and the absence of unrelated edits.
3. Reopen saved state to check persistence. For interruptions, ensure an ambiguous operation is never replayed.
4. Read the final evidence directly and list any unresolved failures or missing access.
