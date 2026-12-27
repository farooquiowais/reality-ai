# Synthetic contract benchmarks

## Document context

How much text would an agent receive if it read the full Word XML instead of the annotated Markdown? These measurements use the three existing [example contracts](../examples/) and the converter at `edee61e`, separately from the generated performance fixtures below.

| Example | Full XML tokens | Annotated Markdown tokens | Reduction |
| --- | ---: | ---: | ---: |
| PEB Draft | 900,873 | 57,779 | 93.6% |
| PEB ZSID | 558,116 | 46,291 | 91.7% |
| SSD Proposal | 527,465 | 18,291 | 96.5% |
| **Total** | **1,986,454** | **122,361** | **93.8%** |

Method: use `tiktoken` with `o200k_base` and `encode_ordinary`. For each DOCX, sum the counts of the UTF-8 XML parts `word/document.xml`, `word/comments.xml` and numbered `word/header*.xml` and `word/footer*.xml` where present. Compare with the complete `convert-md` Markdown output, including bookmarks, location labels and comment context. The total reduction is one minus the ratio of the two totals.

Markdown omits layout markup and [unsupported regions](api.md#limits). Plain text or selected excerpts can be smaller, but plain text alone lacks the paragraph IDs used to apply edits. These figures exclude tool schemas, JSON wrapping, prompts, responses and retries. They do not measure another agent or skill’s token use.

## Compact full context

On the same samples, count `read_docx_for_analysis.markdown_content` and `open_document`'s `content` in `full` mode using `gpt-tokenizer` with `o200k_base`. Both represent the same supported paragraphs. Compact mode shortens IDs, groups locations and omits empty context markers. Counts exclude JSON envelopes and generation. This measures input size, not model accuracy.

| Sample | Indexed / returned | Annotated | Compact |
| --- | ---: | ---: | ---: |
| PEB Draft | 1,074 / 1,074 | 57,779 | 20,411 |
| PEB ZSID | 670 / 670 | 46,291 | 25,751 |
| SSD Proposal | 295 / 295 | 18,291 | 9,368 |

## Large synthetic contracts

From the checkout, install dependencies (`npm ci`), then run `npm run benchmark`. To choose sizes, run e.g. `npm run benchmark -- 25 250`. The [manual benchmark workflow](https://github.com/farooquiowais/reality-ai/actions/workflows/benchmarks.yml) runs on Linux and Windows and uploads only metrics.

## Local baseline

One run, 2026-12-27, Linux x64 (7.3.6-arch1-1), Core i7-1165G7, 7.4 GiB RAM, Node 24.18.0, .NET SDK 8.0.134. These are observations on one machine, not service guarantees.

| Page blocks | Verified anchors | Table rewrites applied | Convert ms / peak MiB | Apply ms / peak MiB | Output bytes |
| ---: | ---: | ---: | ---: | ---: | ---: |
| 100 | 1,309 | 100 / 100 | 350 / 82 | 779 / 92 | 49,553 |
| 500 | 6,509 | 500 / 500 | 635 / 98 | 1,401 / 123 | 232,853 |
| 1,000 | 13,009 | 1,000 / 1,000 | 1,115 / 122 | 2,308 / 146 | 462,140 |

## What was measured

`test-harness/documents.mjs` generates reproducible OOXML in a temporary directory. Each page block has a schedule label, a repeated clause, eight provisions, a table, a comment and a pending revision. Explicit page breaks separate blocks; a new section starts every 25 blocks. One nested table, merged cells, shared headers/footers and multilingual cases exercise edge conditions. Physical pagination depends on the Word renderer and fonts.

`scripts/benchmark.mjs` times separate Release-mode .NET processes, including startup and disk I/O, excluding build, fixture generation, independent bookmark extraction, npm and model latency. Peak memory is the helper process's peak working set. Apply includes schema checks. Archive bytes and timings vary. Every planned bookmark and its text must match extraction and all IDs must match the sidecar. Every requested edit must be logged as applied. Runs fail at 120 seconds or 1,536 MiB per measured helper. These are broad regression guardrails. Compare repeated measurements on the same machine before interpreting smaller changes.
