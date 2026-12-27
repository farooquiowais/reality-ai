# Reality AI roadmap

## Current development

- Word-level tracked rewrites, exact comment spans and validation before output.
- Table-cell targeting and part-aware header/footer revisions ([#3](https://github.com/farooquiowais/reality-ai/issues/3)). Header and footer comment references fail the Office schema check. Track changes in these parts without adding comment references.
- Synthetic multi-section [benchmarks](docs/benchmarks.md) and CI package checks ([#2](https://github.com/farooquiowais/reality-ai/issues/2), [#5](https://github.com/farooquiowais/reality-ai/issues/5)).
- Reproducible [Codex evaluation](docs/codex.md) and a reusable review skill.

## Next work

- Validate different first-page, even-page and shared headers against desktop Word. Add a [multi-section regression fixture](https://github.com/farooquiowais/reality-ai/issues/7).
- Improve [Windows onboarding](https://github.com/farooquiowais/reality-ai/issues/6) and collect compatibility reports for Word and LibreOffice.
- Extend evaluation to ambiguous references and interacting edits. Add support for more inline constructs only when accept/reject behavior is covered.
- Produce a reproducible [redline demonstration](https://github.com/farooquiowais/reality-ai/issues/4) using synthetic text.

See [open issues](https://github.com/farooquiowais/reality-ai/issues) for current status. Share only synthetic reproductions. Security reports go through [private disclosure](SECURITY.md).
