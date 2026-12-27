# Changelog

All notable changes to this project are documented here. This project follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and uses
[Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Added

- Added `SECURITY.md` with a responsible disclosure policy for untrusted DOCX
  and OpenXML inputs.

### Changed

- Updated README badges and links for `farooquiowais/reality-ai`, replaced the
  hardcoded version badge with live npm version and downloads badges, and
  refreshed install examples to use the published package without a version pin.
- Normalized the npm `bin` path to eliminate publish-time normalization
  warnings.
- Synchronized MCP `serverInfo` version with the `0.1.2` package version.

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

[Unreleased]: https://github.com/farooquiowais/reality-ai/compare/v0.1.2...HEAD
[0.1.2]: https://github.com/farooquiowais/reality-ai/releases/tag/v0.1.2
[0.1.1]: https://github.com/farooquiowais/reality-ai/releases/tag/v0.1.1
[0.1.0]: https://github.com/farooquiowais/reality-ai/releases/tag/v0.1.0
