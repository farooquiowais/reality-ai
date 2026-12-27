# Reality AI

[![CI](https://github.com/farooquiowais/reality-ai/actions/workflows/ci.yml/badge.svg?branch=master)](https://github.com/farooquiowais/reality-ai/actions/workflows/ci.yml)
[![npm version](https://img.shields.io/npm/v/reality-ai-mcp)](https://www.npmjs.com/package/reality-ai-mcp)
[![npm downloads](https://img.shields.io/npm/dm/reality-ai-mcp)](https://www.npmjs.com/package/reality-ai-mcp)
[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](LICENSE)

**Your AI agent proposes edits. You accept or reject them in Word.**

Reality AI turns suggestions from Codex, Claude or OpenCode into **native Word comments and tracked changes**. It saves a redlined `.docx` beside the original. Reviewers only need the file and Microsoft Word. They don’t need a plugin, an AI account or access to your chat.

[Run the example](#install-and-quickstart) · [Connect Codex](docs/codex.md) · [Other MCP clients](#mcp-client-configuration) · [Document support](#document-support) · [Benchmarks](#tested-on-ubuntu-and-windows)

![Schedule 2 payment term revised from 30 to 45 days with an explanatory margin comment](https://raw.githubusercontent.com/farooquiowais/reality-ai/master/docs/redline.png)

*Browser preview of revisions and a comment extracted from a generated Word document. [Regenerate the example](test-harness/readme.md#redline-preview).*

## Two identical clauses. One change.

Both schedules in a contract contain the same payment clause. You ask your agent:

> In Schedule 2 only, extend the payment deadline from 30 to 45 days. Add a comment explaining the change.

| Section | Redlined copy |
| --- | --- |
| Schedule 1 | Payment is due within 30 days of invoice. |
| Schedule 2 | Payment is due within ~~30~~ **45** days of invoice. |

**Word comment on Schedule 2:** “Allow 45 days for Schedule 2 invoices.”

A text search finds both clauses. Reality AI gives each paragraph a distinct Word bookmark. Once the agent selects Schedule 2’s bookmark, the editor tracks just the number that changed.

## Why Reality AI?

**Keep the agent focused on the clause.** Reality AI is an open-source [Model Context Protocol (MCP)](https://modelcontextprotocol.io/) server that runs locally. The agent reads annotated Markdown and sends a bookmark ID, a proposed change and an optional comment. The editor handles XML runs, comment ranges and tracked revisions. The agent never needs to read or generate raw Word XML.

Across [three sample contracts](docs/benchmarks.md#document-context), the annotated Markdown used **93.8% fewer tokens** than the full XML for the document body, headers, footers and comments. That measures document context, not the total cost of an agent session.

- **Preserve surrounding formatting.** Word can split a phrase across several XML runs. The editor uses the .NET Open XML SDK to revise the affected text while keeping surrounding styles and paragraph numbering in place.
- **Preview before saving.** A dry run checks for changes to the source, resolves each bookmark and tests the proposed redline for new Open XML schema errors.
- **See what needs attention.** If a pending revision blocks a rewrite, the agent gets the rejected edit and its reason. A JSONL log records the outcome of each operation.

## Keep the whole contract in context

A liability cap in one section may have an exception in another. On `master`, `open_document` can return **all indexed text and comments in one call**. Short paragraph references replace long bookmarks in the agent’s view. The editor keeps the full mapping locally.

Across the three [sample contracts](docs/benchmarks.md#compact-full-context), compact mode used **55,530 tokens instead of 122,361** for annotated Markdown, retaining all 2,039 indexed paragraphs. That’s **54.6% less document context** without selecting excerpts.

Use `auto` with the available document budget to read everything that fits in one response or page through larger contracts. Use `full` to explicitly request the whole indexed document, or search for a specific clause when the task is narrow. [Session tools and examples](docs/api.md#compact-contract-sessions)

## Install and quickstart

You’ll need **Node.js 20+**, **npm** and the **[.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)**. The .NET tools restore their NuGet dependencies on first use.

On Windows, use the [PowerShell quickstart](docs/windows-quickstart.md). The native MCP server does not require Git Bash or WSL.

### Run the example without an API key

Run the example from source or [start the npm server](#start-the-published-npm-server) for use with an agent.

```sh
git clone https://github.com/farooquiowais/reality-ai.git
cd reality-ai
npm ci
npm run build
npm run eval
```

The [evaluation](scripts/evaluate.mjs) creates a temporary contract, sends a reference edit plan through both MCP tools and inspects the resulting Word XML. It checks that the original is byte-for-byte identical.

```text
PASS (reference): Schedule 1 unchanged; Schedule 2: 30 → 45, 1 comment, clean schema, source identical.
```

Want to test whether your agent picks the right clause? [Score its proposed edits against the same contract](docs/codex.md#evaluate-an-edit-plan).

### Connect the checkout to Codex

From the built checkout in Bash or Zsh:

```sh
codex mcp add reality_ai -- node "$PWD/reality-ai-mcp/dist/index.js"
```

Open Codex in the checkout and try the [document review skill](.agents/skills/docx-review/SKILL.md) with a file you’re authorized to share:

> `$docx-review` Read `/absolute/path/to/contract.docx`. Find the payment terms in each schedule. Preview a 45-day deadline in Schedule 2 only. Show me the proposed change and any rejected edits before saving.

### Start the published npm server

The npm `latest` tag is currently **0.1.3**, which supports body-paragraph edits and comments. Compact sessions, previews, table editing and header/footer tracked revisions are in `master`/GitHub release `v0.2.0`; use the source quickstart above until that version is published to npm. [Check the published version](https://www.npmjs.com/package/reality-ai-mcp).

```sh
npx --yes reality-ai-mcp
```

The server waits for MCP requests over stdio. To install it globally:

```sh
npm install --global reality-ai-mcp
reality-ai-mcp
```

## Document support

| Region on `master` | Read | Comment | Tracked insert, rewrite, delete |
| --- | --- | --- | --- |
| Body paragraphs and headings | Yes | Paragraph or span | Yes |
| Body tables, including nested and merged cells | Yes | Paragraph or span | Within a cell |
| Headers and footers, including their tables | Once per part | No | Yes |
| Text boxes, footnotes and endnotes | No | No | No |

Word-level rewrites support ordinary text runs. The editor rejects destructive changes to complex fields or pending revisions. Editing a shared header affects every section that uses it. [Read the limits](docs/api.md#limits).

## How it works

1. **Read.** `read_docx_for_analysis` returns Markdown with `BMK_...` paragraph IDs, region counts and paths to a bookmarked copy and its JSON index (the sidecar).
2. **Preview.** Call `apply_edits_to_docx` with the returned paths, proposed operations and `dry_run: true`. Inspect `would_apply`, `rejected` and the reasons in `results`.
3. **Apply.** Submit the approved plan with `dry_run: false`. Check `applied` and `rejected` before handing off the redline. If every edit is rejected, the editor saves no redline.

[Tool inputs and outputs](docs/api.md) · [Architecture](docs/architecture.md) · [Example documents](examples/)

## Tested on Ubuntu and Windows

In a [cross-platform benchmark](https://github.com/farooquiowais/reality-ai/issues/2#issuecomment-8115370990), both runners verified **13,009 bookmarks** and applied **1,000 of 1,000 table edits** to the same synthetic contract.

| Runner | Convert and bookmark | Apply edits and validate |
| --- | ---: | ---: |
| Ubuntu | 1.36 s | 2.97 s |
| Windows | 1.40 s | 3.07 s |

These are single runs of the .NET tools on 1,000 synthetic page blocks. Timings include process startup and file I/O, and exclude model calls and Word rendering. [Reproduce the benchmark](docs/benchmarks.md) · [Inspect the CI tests](test-harness/fidelity.test.mjs)

## MCP client configuration

The settings below launch the npm release. To use `master`, replace `npx` with `node` and pass the absolute path to the built `reality-ai-mcp/dist/index.js` as its only argument.

<details>
<summary>Codex CLI</summary>

Codex stores MCP settings in TOML (not JSON), normally `~/.codex/config.toml`:

```toml
[mcp_servers.reality_ai]
command = "npx"
args = ["--yes", "reality-ai-mcp"]
startup_timeout_sec = 60
tool_timeout_sec = 600
```

</details>

<details>
<summary>OpenCode</summary>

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

</details>

<details>
<summary>Claude Desktop and Claude Code</summary>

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

</details>

The server locates its .NET helpers relative to the installed package. Set `REALITY_AI_ROOT` only to use helpers from another compatible checkout.

## Contributing

Found a Word document that behaves differently? A small synthetic `.docx` that reproduces the behavior makes a useful regression test. Start with the [contributor guide](CONTRIBUTING.md), [good first issues](https://github.com/farooquiowais/reality-ai/issues?q=is%3Aopen+label%3A%22good+first+issue%22) or [roadmap](ROADMAP.md).

```sh
npm ci
npm run lint          # TypeScript type-check
npm run build         # Compile the MCP server
npm run test-harness  # MCP protocol tests + DOCX conversion/edit integration test
npm run test:package  # Install the tarball and call both tools in isolation
npm run benchmark     # 100, 500 and 1,000 synthetic page blocks
npm pack --dry-run    # Inspect the npm package contents
```

The MCP server runs natively on Windows. For the optional Bash scripts, use Git Bash or WSL. [Changelog](CHANGELOG.md) · [Maintainer guide](docs/maintainers.md)

## Privacy and security

The engine processes files locally. Your MCP client can send returned text and existing comments to its model provider. Check your data policy first and remove temporary review files when finished. Have a qualified reviewer check legal changes.

Treat documents, sidecars, edit plans and MCP requests as untrusted input. [Report security issues privately](SECURITY.md).

## License

MIT. See [LICENSE](LICENSE).
