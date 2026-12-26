# Changelog

All notable changes to this project are documented here. This project follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and uses
[Semantic Versioning](https://semver.org/spec/v2.0.0.html).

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
