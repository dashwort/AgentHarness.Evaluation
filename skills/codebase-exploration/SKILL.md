---
name: codebase-exploration
description: Navigate an unfamiliar project, trace a symbol, and map callers to tests.
---

1. Search for list_directory to find manifests, package boundaries and test locations.
2. Use search_content to locate the definition and references of one symbol. Read the smallest relevant ranges.
3. Trace an input from the public entry point to storage and back. Check callers that pass optional or unusual values.
4. Report file paths and line numbers. Distinguish inferred behavior from behavior that a test demonstrated.
