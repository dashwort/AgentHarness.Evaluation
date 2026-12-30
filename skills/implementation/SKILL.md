---
name: implementation
description: Implement a focused feature or change with tests and minimal edits.
---

1. Read affected callers and the nearest tests. Start with a failing example of the requested behavior.
2. Use read_file and edit_file with a unique old fragment for existing files. Use write_file for new files. Re-read after a stale edit.
3. Make the smallest contract change that supports the example. Preserve existing data and concurrent edits.
4. Run focused tests under the configured permissions, then run outstanding required commands exactly. Report actual results and untested paths.
