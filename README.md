# Reality AI

[![CI](https://github.com/farooquiowais/reality-ai/actions/workflows/ci.yml/badge.svg?branch=master)](https://github.com/farooquiowais/reality-ai/actions/workflows/ci.yml)
[![npm version](https://img.shields.io/npm/v/reality-ai-mcp)](https://www.npmjs.com/package/reality-ai-mcp)
[![npm downloads](https://img.shields.io/npm/dm/reality-ai-mcp)](https://www.npmjs.com/package/reality-ai-mcp)
[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](LICENSE)

**Reality AI is a deterministic OpenXML editing engine for Microsoft Word documents, exposed as an MCP server.** It converts a `.docx` to bookmark-annotated Markdown for review, then applies typed operations back through the OpenXML SDK as native Word comments and tracked changes—without asking the model to edit raw XML.

## Why Reality AI?

- **Zero-corruption OpenXML edits:** LLMs editing raw `word/document.xml` often break comment range pairs, split text runs, or corrupt numbering and trigger Word’s “unreadable content” error. Reality AI applies validated, typed OpenXML SDK operations instead.
- **Stable bookmark anchors:** `BMK_...` bookmarks map each edit to the exact paragraph or span in the original `.docx`, preserving existing styles, numbering, and layout.
- **Auditable redlines:** Every run validates operations against the JSON sidecar, leaves the source `.docx` untouched, and writes a JSONL log alongside native Word comments and tracked changes.

## What it does

`reality-ai-mcp` exposes two local MCP tools:

1. **`read_docx_for_analysis`** converts a `.docx` into compact Markdown with stable `BMK_...` bookmark IDs, and creates a bookmarked DOCX plus a JSON sidecar mapping those IDs to document locations.
2. **`apply_edits_to_docx`** validates structured operations against the sidecar and writes a redlined DOCX with Word comments and tracked insertions/deletions. The source document is not overwritten.

The repository includes two .NET 8 helpers: `document-conversion` builds the Markdown, bookmarks, and sidecar; `content-insertion` applies edits using the sidecar. `ms-word-validation` contains an optional, more extensive DOCX validation script. Sample, privacy-edited documents are in `examples/`; operation fixtures and automated tests are in `test-harness/`.

## Architecture

```text
AI client (Codex, OpenCode, Claude)
                 │ MCP over stdio
                 ▼
        reality-ai-mcp (Node.js)
          ┌──────┴────────┐
          │               │
          ▼               ▼
 document-conversion   content-insertion
   .NET 8 / OpenXML     .NET 8 / OpenXML
          │               │
          └──────┬────────┘
                 ▼
      DOCX + Markdown + sidecar
        + redlined DOCX/log

 ms-word-validation: optional DOCX structure/schema checks
```

The MCP process launches the checked-in .NET projects with `dotnet` and argument arrays (no shell interpolation). Paths are built with Node's `path` module, so the MCP server works with platform-native paths on Linux, macOS, and Windows.

## Requirements

- Node.js **20 or newer** and npm
- .NET **8 SDK** (the helpers restore their NuGet dependencies on first use)
- A compatible MCP client

The optional Bash scripts require Bash and their documented utilities. On Windows, run those scripts under Git Bash or WSL. The installed MCP CLI itself runs natively on Windows.

## Install and quickstart

Start the latest published MCP server with one command:

```sh
npx --yes reality-ai-mcp
```

The command runs as a stdio MCP server and waits for requests from the client. Keep the .NET 8 SDK installed so the document tools can run. To install it globally instead:

```sh
npm install --global reality-ai-mcp
reality-ai-mcp
```

For local development, from the repository root:

```sh
npm ci
npm run build
npm run test-harness
npm start
```

`REALITY_AI_ROOT` can optionally point to a checkout containing the helper projects. By default, the server locates them relative to its installed package, so a normal npm install does not need this setting.

## MCP client configuration

Use the package command below to launch the published server. For local development, replace the `npx` command and arguments with `node` and the absolute path to `reality-ai-mcp/dist/index.js`.

### Codex CLI

Codex stores MCP settings in TOML (not JSON), normally `~/.codex/config.toml`:

```toml
[mcp_servers.reality_ai]
command = "npx"
args = ["--yes", "reality-ai-mcp"]
startup_timeout_sec = 60
tool_timeout_sec = 600
```

### OpenCode

Add this to `opencode.json` or `opencode.jsonc`:

```jsonc
{
  "$schema": "https://opencode.ai/config.json",
  "mcp": {
    "servers": {
      "reality-ai": {
        "type": "local",
        "command": ["npx", "--yes", "reality-ai-mcp"],
        "timeout": {
          "startup": 60000,
          "execution": 600000
        }
      }
    }
  }
}
```

### Claude Desktop and Claude Code

Both use an `mcpServers` JSON object. Add this entry to Claude Desktop's `claude_desktop_config.json` or to a Claude Code `.mcp.json` file:

```json
{
  "mcpServers": {
    "reality-ai": {
      "command": "npx",
      "args": ["--yes", "reality-ai-mcp"]
    }
  }
}
```

## Tool details

### `read_docx_for_analysis`

Input:

```json
{ "filePath": "/absolute/path/to/contract.docx" }
```

The response text is a JSON object containing `markdown_content`, the normalized `original_file_path`, and `artifacts.sidecar_path` / `artifacts.bookmarked_docx_path`. Keep those artifact paths unchanged for the next call. Relative input paths resolve from the MCP process working directory; absolute paths are recommended.

### `apply_edits_to_docx`

Input:

```json
{
  "original_file_path": "/absolute/path/to/contract.docx",
  "bookmarked_docx_path": "/temporary/path/contract_with_bookmarks.docx",
  "sidecar_path": "/temporary/path/contract.sidecar.json",
  "operations": [
    {
      "Id": "BMK_P_exact-id-from-markdown",
      "Type": "COMMENT",
      "Scope": "paragraph",
      "Comment": "Confirm this obligation and its risk allocation."
    }
  ]
}
```

Supported operation types are `COMMENT`, `REWRITE_PARAGRAPH`, `INSERT`, and `DELETE_PARAGRAPH`. Each `Id` must be copied from the Markdown bookmark marker and present in the sidecar. Span comments require `Scope: "span"` and a `Match.Text` exact substring. The output redline is written beside the original DOCX; a JSONL operation log is written in the temporary artifacts directory.

## Development and tests

```sh
npm ci
npm run lint          # TypeScript type-check
npm run build         # Compile the MCP server
npm run test-harness  # MCP protocol tests + DOCX conversion/edit integration test
npm pack --dry-run    # Inspect the npm package contents
```

The test harness uses a sample document from `examples/` and creates all generated files in the OS temporary directory. See [CONTRIBUTING.md](CONTRIBUTING.md) for the full workflow.

## Security

Treat every `.docx`, sidecar, operations file, and MCP request as untrusted input. For supported versions and private disclosure instructions, see [SECURITY.md](SECURITY.md).

## Legal and privacy note

This software is document-processing infrastructure, not legal advice. AI-generated review comments and edits require review by a qualified lawyer. The included examples are provided for demonstration and testing; do not use them as contract templates. Treat any DOCX sent to the local server as sensitive data: the source is processed locally, but temporary artifacts are created under the operating system's temporary directory and the final redline is saved beside the source file.

## License

MIT. See [LICENSE](LICENSE).
