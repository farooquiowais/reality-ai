Project Dependencies
====================

This repository is a TypeScript/Node.js MCP package with two .NET 8 helper
applications. It does not use Python. The root `package.json` owns npm metadata,
the `reality-ai-mcp` CLI entry point, and the TypeScript build/test commands.

## MCP server (`reality-ai-mcp/`)

- Node.js 20 or newer
- `@modelcontextprotocol/sdk` — stdio MCP server and protocol handling
- `zod` — tool input validation
- TypeScript and `@types/node` — development and compilation only

See `package.json` and `package-lock.json` for exact npm dependency ranges.

## Document conversion tool (`document-conversion/docx-md-bookmarks/`)

This tool reads a DOCX, injects stable bookmark IDs, and creates Markdown and
JSON artifacts. It uses the .NET 8 SDK and the following NuGet package:

- `DocumentFormat.OpenXml` — Microsoft Word/Open XML document access

## Content insertion tool (`content-insertion/apply-ops/`)

This tool applies comments and tracked edits using the bookmarks and sidecar
from the conversion stage. It uses the .NET 8 SDK and these NuGet packages:

- `DocumentFormat.OpenXml` — DOCX updates
- `System.CommandLine` — command-line parsing
- `System.Text.Json` — sidecar and operation JSON parsing
- `DiffPlex` — word-level diff support for rewrites

Exact versions are declared in the corresponding `.csproj` files.

## Optional validation scripts

The Bash scripts need Bash plus their documented external tools. The conversion
validation harness also uses `jq`; `ms-word-validation/validate-docx.sh` uses
`unzip`, `xmllint`, and .NET. Use Git Bash or WSL to run these scripts on
Windows. The Node MCP CLI itself does not depend on these shell utilities.

1. Document Conversion Tool (docx-md-bookmarks)
This tool is responsible for reading a .docx file and creating the bookmarked version, the markdown file, and the JSON sidecar. It has one primary dependency.

DocumentFormat.OpenXml

What it does: This is the official Microsoft library for working directly with Office files like .docx. It allows the code to read the document's structure, find all the paragraphs, and insert the bookmarks needed for the next step. It's the engine that powers all the document manipulation.

2. Content Insertion Tool (apply-ops)
This tool takes the files from the conversion step and applies the edits. It uses a few more libraries to handle its different tasks.

DocumentFormat.OpenXml

What it does: Just like in the first tool, this is used to open, modify, and save the .docx file. It's what allows the code to add the tracked changes (<w:ins>, <w:del>) and comments.

System.CommandLine

What it does: This package makes it easy to create professional command-line tools. It handles all the logic for parsing arguments like --input, --sidecar, --ops, and showing helpful error messages if you forget one.

System.Text.Json

What it does: This is the standard .NET library for reading and writing JSON files. It's used to load the information from your .sidecar.json and ops.json files, and to write the final .log file.

DiffPlex

What it does: This is a special library for comparing two pieces of text and finding the differences. The apply-ops tool uses it for the REWRITE_PARAGRAPH operation to create a "minimal diff," ensuring that only the specific words that have changed are marked, rather than the entire paragraph.
