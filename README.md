# Reality AI

[![CI](https://github.com/farooquiowais/reality-ai/actions/workflows/ci.yml/badge.svg?branch=master)](https://github.com/farooquiowais/reality-ai/actions/workflows/ci.yml)
[![npm version](https://img.shields.io/npm/v/reality-ai-mcp)](https://www.npmjs.com/package/reality-ai-mcp)
[![npm downloads](https://img.shields.io/npm/dm/reality-ai-mcp)](https://www.npmjs.com/package/reality-ai-mcp)
[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](LICENSE)

**Give AI agents Word’s Track Changes.** Reality AI is a local MCP server that turns proposed edits into native Word comments and tracked revisions. Reviewers can open the redlined copy in Word, inspect each change and decide what to accept.

> **Example:** Two schedules say “Payment is due within 30 days of invoice.” Ask for 45 days in Schedule 2 only. The agent picks that paragraph's bookmark. The editor records a deletion of `30`, an insertion of `45` and a comment, leaving Schedule 1 alone. [Run the synthetic check](docs/codex.md#evaluate-an-edit-plan).

[Quickstart](#install-and-quickstart) · [Codex guide](docs/codex.md) · [Tool reference](docs/api.md) · [Benchmarks](docs/benchmarks.md) · [Roadmap](ROADMAP.md)

## Why Reality AI?

- **Word structure stays in code.** Agents read Markdown and propose typed operations. The .NET Open XML SDK handles the XML runs, bookmarks and revision markup.
- **Repeated text has an address.** `BMK_...` IDs distinguish paragraphs. A span comment can select one occurrence of a phrase within a paragraph.
- **The original stays intact.** The editor checks targets against a JSON index, writes a separate redline and records outcomes in a JSONL log.

## Document support

This page describes `master`. The [published 0.1.3 release](https://github.com/farooquiowais/reality-ai/tree/v0.1.3) supports body edits and comments. **Use the checkout below** for preview, detailed outcomes, table/part coverage, word-level revisions and schema checks until the next npm release.

| Region on `master` | Read | Comment | Tracked insert, rewrite, delete |
| --- | --- | --- | --- |
| Body paragraphs and headings | Yes | Paragraph or span | Yes |
| Body tables, including nested and merged cells | Yes | Paragraph or span | Within a cell |
| Headers and footers, including their tables | Once per part | No | Yes |
| Text boxes, footnotes and endnotes | No | No | No |

Word-level rewrites support ordinary text runs. The engine rejects destructive edits on complex fields or pending revisions. Shared header edits affect every section using that part. [Limitations and validation behavior](docs/api.md#limits).

## What it does

`reality-ai-mcp` exposes two local MCP tools:

1. **`read_docx_for_analysis`** converts a `.docx` into compact Markdown with stable `BMK_...` bookmark IDs, and creates a bookmarked DOCX plus a JSON sidecar mapping those IDs to document locations.
2. **`apply_edits_to_docx`** checks operations against the sidecar. Use `dry_run: true` on `master` to preview the plan. Check `applied`, `would_apply`, `rejected` and `results` before reporting success.

The repository includes two .NET 8 helpers: `document-conversion` builds the Markdown, bookmarks, and sidecar; `content-insertion` applies edits using the sidecar. `ms-word-validation` contains an optional, more extensive DOCX validation script. Sample, privacy-edited documents are in `examples/`; operation fixtures and automated tests are in `test-harness/`.

See [Architecture](docs/architecture.md) for the path from an MCP call to a validated redline.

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

To try the latest source and reproduce the example without an API key:

```sh
git clone https://github.com/farooquiowais/reality-ai.git
cd reality-ai
npm ci
npm run build
npm run eval
```

`REALITY_AI_ROOT` can optionally point to a checkout containing the helper projects. By default, the server locates them relative to its installed package, so a normal npm install does not need this setting.

## MCP client configuration

The settings below launch the npm release. To use the checkout, replace `npx` and its arguments with `node` and the absolute path to `reality-ai-mcp/dist/index.js`.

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

## Try a review

Give your MCP client an absolute path to a synthetic `.docx` and ask:

> Read this contract with Reality AI. Find the payment deadline in the second schedule. Show the proposed edit and any skipped regions before you change the file.

See [tool inputs, outputs and examples](docs/api.md) for `COMMENT`, `REWRITE_PARAGRAPH`, `INSERT` and `DELETE_PARAGRAPH`.

## Development and tests

```sh
npm ci
npm run lint          # TypeScript type-check
npm run build         # Compile the MCP server
npm run test-harness  # MCP protocol tests + DOCX conversion/edit integration test
npm run test:package  # Install the tarball and call both tools in isolation
npm run benchmark     # 100, 500 and 1,000 synthetic page blocks
npm pack --dry-run    # Inspect the npm package contents
```

The harness exercises real MCP calls on synthetic documents and a sample from `examples/`. On one Linux run the 1,000-block fixture produced **13,009 anchors and 1,000 applied edits**. [Method and results](docs/benchmarks.md) · [Contributing](CONTRIBUTING.md) · [Changelog](CHANGELOG.md).

## Security

Treat every `.docx`, sidecar, operations file, and MCP request as untrusted input. For supported versions and private disclosure instructions, see [SECURITY.md](SECURITY.md).

## Legal and privacy note

The engine processes files locally. Your MCP client can send returned text and existing comments to its model provider. Check your data policy first. Temporary artifacts contain document data; remove them when the review is complete. The redline is written beside the source. A qualified reviewer should check proposed legal changes.

## License

MIT. See [LICENSE](LICENSE).
