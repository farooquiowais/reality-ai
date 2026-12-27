# Synthetic contract benchmarks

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
