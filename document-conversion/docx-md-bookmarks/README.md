# DOCX → Compact Markdown with Bookmarks + Validation (LLM-friendly)

This tool converts a .docx into compact Markdown with bookmark anchors, inserts stable bookmarks into a copy of the DOCX, generates a sidecar index and planned bookmarks JSON.

## Usage

dotnet run -- convert-md <input.docx> <output.md> <output.sidecar.json> <output.with_bookmarks.docx> <output.planned.json>

Then, extract actual: dotnet run -- extract-bookmarks <output.with_bookmarks.docx> <output.actual.json>

Validation happens in the script.
