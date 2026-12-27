# Changelog

All notable changes to this project are documented here. This project follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and uses
[Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [0.2.1] - 2026-12-27

### Added

- Windows PowerShell quickstart, an automated path-with-spaces smoke check and Windows CI coverage.
- Regression coverage for one shared header referenced by multiple Word sections.

### Changed

- Removed the temporary npm availability note from the README now that `0.2.0` is published.

## [0.2.0] - 2026-12-27

### Added

- Compact full-document sessions, budgeted navigation, search and short edit references.
- Reproducible browser preview of a table revision and margin comment.

- Preview mode, ordered edit outcomes, coverage counts and Open XML checks before output.
- Paragraphs inside nested/merged table cells and shared header/footer parts. Header/footer comments are rejected explicitly.
- Word-level tracked diffs, source and artifact fingerprints, repeatable anchors, and CLI version output.
- Synthetic fidelity tests, an isolated npm install check, benchmarks, a Codex skill and an edit-plan evaluator.
- Node 24 CI, weekly dependency updates, optional Codex PR review and tag-only OIDC publishing of the tested artifact.

### Fixed

- All-rejected plans no longer report success. Partial outcomes identify each rejected operation.
- Span comments use exact run boundaries and normalized Unicode offsets. Unsupported destructive changes are refused rather than flattening complex runs.
- Preserved unrelated revision IDs and stopped rewriting unrelated numeric attributes.

## [0.1.3] - 2026-12-27

### Added

- Added `SECURITY.md` with a responsible disclosure policy for untrusted DOCX
  and OpenXML inputs.

### Changed

- Updated README badges, links, install examples, and npm metadata for the
  public repository and live npm package.
- Normalized the npm `bin` path to eliminate publish-time warnings.
- Synchronized MCP `serverInfo` metadata with the package version.

### Fixed

- Updated the contributor clone URL and added a security-reporting note.

## [0.1.2] - 2026-12-27

### Changed

- Repointed npm `repository`, `homepage`, and `bugs` metadata to
  `farooquiowais/reality-ai`.
- Released version `0.1.2` to npm with the updated package metadata.

## [0.1.1] - 2026-12-26

### Changed

- Normalized the npm `repository.url` metadata to the `git+https://` format.
- Updated package metadata and version for the `v0.1.1` release.

## [0.1.0] - 2026-12-26

### Added

- Initial public release of the `reality-ai-mcp` stdio MCP server.
- DOCX-to-Markdown conversion with stable bookmark IDs, a bookmarked DOCX, and
  a sidecar index.
- Structured DOCX comments, insertions, rewrites, and deletions applied as Word
  comments and tracked changes.
- .NET 8 conversion and content-insertion tools, sample documents, and an
  automated MCP and DOCX pipeline test harness.
- npm CLI packaging, client setup documentation, and GitHub CI/release workflows.

### Changed

- Standardized the content-insertion and examples directory names.
- Replaced hardcoded checkout paths with package-relative, platform-aware paths.
- Replaced the Ubuntu-only conversion scaffolder with a wrapper around the
  checked-in conversion and validation pipeline.

[0.2.1]: https://github.com/farooquiowais/reality-ai/releases/tag/v0.2.1
[0.2.0]: https://github.com/farooquiowais/reality-ai/compare/v0.1.3...v0.2.0
[0.1.3]: https://github.com/farooquiowais/reality-ai/releases/tag/v0.1.3
[0.1.2]: https://github.com/farooquiowais/reality-ai/releases/tag/v0.1.2
[0.1.1]: https://github.com/farooquiowais/reality-ai/releases/tag/v0.1.1
[0.1.0]: https://github.com/farooquiowais/reality-ai/releases/tag/v0.1.0
