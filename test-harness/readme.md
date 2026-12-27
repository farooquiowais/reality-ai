# Test harness

Run the automated suite from the repository root:

```sh
npm run test-harness
```

The suite builds and starts the MCP stdio server, checks its advertised tools,
validates the operation fixture JSON, then converts a sample DOCX and applies a
comment, insertion, rewrite, and deletion through the .NET helpers. Generated
files are kept in the OS temporary directory and removed after the test.

`fidelity.test.mjs` exercises both tools over stdio on generated documents
and inspects the resulting XML with an independent parser. It includes
Arabic, repeated clauses, complex run boundaries, pre-existing comments,
rejections, dry runs, part targeting and accept/reject round trips.
See [agent evaluations](../docs/codex.md#evaluate-an-edit-plan) and
[large-document benchmarks](../docs/benchmarks.md) for separate commands.

The `.json` files in this folder are representative LLM operation datasets.
Their bookmark IDs are tied to particular source-document versions and are not
used by the automated integration test. Always obtain IDs from the current
conversion Markdown and sidecar before applying operations.
