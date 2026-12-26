# Repository agent guide

## Project shape

- `reality-ai-mcp/`: TypeScript MCP server source. The package and CLI metadata
  live in the repository-root `package.json`.
- `document-conversion/`: .NET 8 DOCX-to-Markdown/bookmark conversion helper.
- `content-insertion/`: .NET 8 tracked-change and comment application helper.
- `ms-word-validation/`: optional Bash-based DOCX validation utility.
- `examples/`: privacy-edited sample DOCX documents.
- `test-harness/`: automated Node tests and sample operation JSON files.

The MCP server uses `path`-based package-relative paths and launches `dotnet`
with argument arrays. Do not add checkout-specific absolute paths or shell
interpolation to the Node subprocess calls.

## Build, lint, and test

From the repository root:

```sh
npm ci
npm run lint
npm run build
npm run test-harness
npm pack --dry-run
```

`npm run test-harness` requires Node.js 20+ and the .NET 8 SDK. It exercises the
MCP stdio entry point and runs a real sample DOCX through both .NET tools.

The Bash scripts require Bash and shell utilities. Use Git Bash or WSL for those
scripts on Windows; the MCP CLI itself is cross-platform.

## Change discipline

- Keep the package version, MCP server version, changelog, and release tag in
  sync.
- Preserve bookmark IDs and sidecar validation semantics.
- Treat DOCX inputs and outputs as sensitive. Do not commit generated documents
  or expose document contents in logs.
- Do not publish to npm from a development task. The release workflow publishes
  only when a matching `v*` tag is pushed and npm Trusted Publishing is set up.
