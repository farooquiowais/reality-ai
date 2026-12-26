# docx-md-bookmarks

This .NET 8 command-line tool creates bookmark-annotated Markdown and the
artifacts used by `content-insertion`.

## Build

From the repository root:

```sh
dotnet build document-conversion/docx-md-bookmarks/docx-md-bookmarks.csproj -c Release
```

## Convert and validate bookmarks

```sh
dotnet run --project document-conversion/docx-md-bookmarks/docx-md-bookmarks.csproj -- \
  convert-md \
  "/path/to/source.docx" \
  "/path/to/output.md" \
  "/path/to/output.sidecar.json" \
  "/path/to/output_with_bookmarks.docx" \
  "/path/to/output.planned.json" \
  "/path/to/output.planned_context.json"

dotnet run --project document-conversion/docx-md-bookmarks/docx-md-bookmarks.csproj -- \
  extract-bookmarks \
  "/path/to/output_with_bookmarks.docx" \
  "/path/to/output.actual.json"
```

Paths are passed as individual arguments, not shell-interpolated. The
repository-level `document-conversion/run_docx_md_validation.sh` automates the
conversion and consistency checks; it requires Bash, .NET 8, and `jq` (use Git
Bash or WSL on Windows).
