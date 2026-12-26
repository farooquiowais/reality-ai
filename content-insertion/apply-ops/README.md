# apply-ops

`apply-ops` is a .NET 8 command-line tool that applies structured operations to a
bookmarked DOCX using its sidecar index. It produces a separate redline with
Word tracked changes and comments; the input file is not overwritten.

## Build

From the repository root:

```sh
dotnet build content-insertion/apply-ops/apply-ops.csproj -c Release
```

## Run

```sh
dotnet run --project content-insertion/apply-ops/apply-ops.csproj -- \
  --input "/path/to/document_with_bookmarks.docx" \
  --sidecar "/path/to/document.sidecar.json" \
  --ops "/path/to/operations.json" \
  --out-redline "/path/to/document.redlined.docx" \
  --log "/path/to/operations.jsonl"
```

Arguments are passed as separate command-line values, so paths containing
spaces are supported. The tool accepts a single operations JSON file or a
folder containing JSON files. Each operation must use a bookmark ID present in
the sidecar and one of `COMMENT`, `INSERT`, `REWRITE_PARAGRAPH`, or
`DELETE_PARAGRAPH`.

Optional finalization can accept or reject tracked changes:

```sh
dotnet run --project content-insertion/apply-ops/apply-ops.csproj -- \
  --input "/path/to/document_with_bookmarks.docx" \
  --sidecar "/path/to/document.sidecar.json" \
  --ops "/path/to/operations.json" \
  --out-redline "/path/to/document.redlined.docx" \
  --finalize accept \
  --out-final "/path/to/document.final.docx"
```

See the [root README](../../README.md) for the complete MCP workflow and
operation schema.
