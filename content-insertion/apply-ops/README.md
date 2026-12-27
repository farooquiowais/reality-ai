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

Use `--source <original.docx>` to verify the source fingerprint and establish
the original schema baseline. Otherwise the bookmarked file is the baseline.
`--dry-run` simulates the plan and skips DOCX output. Use new paths for all
outputs and logs. Check the final JSON summary for `accepted` and `rejected`.
Only plans with at least one accepted operation produce a redline.

Optional CLI-only finalization accepts or rejects simple run and paragraph
revisions across the document, **including pre-existing revisions**, and
removes Word comments. For complex documents, use Word to finalize manually:

```sh
dotnet run --project content-insertion/apply-ops/apply-ops.csproj -- \
  --input "/path/to/document_with_bookmarks.docx" \
  --sidecar "/path/to/document.sidecar.json" \
  --ops "/path/to/operations.json" \
  --out-redline "/path/to/document.redlined.docx" \
  --finalize accept \
  --out-final "/path/to/document.final.docx"
```

See the [API reference](../../docs/api.md) for the complete operation schema.
