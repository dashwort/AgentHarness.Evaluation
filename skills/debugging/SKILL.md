---
name: debugging
description: Investigate a defect, reproduce a failure, and isolate a root cause.
---

1. Record the observed input, expected behavior and earliest incorrect output.
2. Trace a failing case and a passing case through the same entry point. Compare the first place they diverge.
3. Make one hypothesis with a specific predicted outcome. Check it with a focused test or inspection.
4. Add a regression check before editing. Re-run it after the fix, then check adjacent cases.
