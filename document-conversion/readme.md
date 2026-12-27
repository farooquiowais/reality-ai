# DOCX conversion and bookmark validation

Follow the [CLI examples](docx-md-bookmarks/README.md) or run
`./document-conversion/run_docx_md_validation.sh` from the checkout. With no
arguments the Bash script processes the three files under `examples/`. Pass
one or more quoted DOCX paths to select inputs. It requires the .NET 8 SDK,
Bash and `jq`. Results go to the ignored `document-conversion/outputs/`.

The converter copies the Word file, adds paragraph bookmarks and derives:

| Output | Use |
| --- | --- |
| `*.md` | Paragraph text and IDs, part/cell markers, existing comments |
| `*_with_bookmarks.docx` | Working copy for `apply-ops` |
| `*.sidecar.json` | ID → part and paragraph location, plus input fingerprints |
| `*.planned.json` | Ordered bookmark IDs and normalized visible text |
| `*.planned_context.json` | Per-paragraph context for review and testing |

The validation script compares the planned IDs and visible text with the
bookmarks extracted from the saved file. It also compares indexed IDs with the
Markdown and sidecar, and verifies comment counts. See [architecture](../docs/architecture.md)
for identity rules and [supported regions](../docs/api.md#limits) for omissions.
Feed the working copy and its matching sidecar to [content insertion](../content-insertion/apply-ops/README.md).
