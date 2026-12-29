---
name: implementation
description: Implement a focused feature or change with tests and minimal edits.
---

1. Read the affected callers and the nearest tests. Write one failing example of the requested behavior.
2. Discover apply_patch. Use a unique old fragment and verify the resulting file. Use write_file for new files.
3. Implement the smallest contract change that supports the example. Preserve existing data and concurrent callers.
4. Run focused tests under the configured permissions. Summarize the actual result and any untested paths.
