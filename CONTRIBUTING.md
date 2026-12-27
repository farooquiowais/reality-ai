# Contributing

Issues and pull requests are welcome. For substantial changes, open an issue
first to discuss scope and compatibility. Do not report security
vulnerabilities in public issues; follow [SECURITY.md](SECURITY.md) instead.

## Development prerequisites

- Node.js 20+ and npm (CI uses Node 24)
- .NET 8 SDK
- Git

## Set up

```sh
git clone https://github.com/farooquiowais/reality-ai.git
cd reality-ai
npm ci
npm run build
```

The .NET helpers restore their NuGet packages when first run. No Python runtime
is used by this project.

## Validate your changes

```sh
npm run lint
npm run test-harness
npm run eval
npm run test:package
npm pack --dry-run
```

`test-harness` runs protocol, DOCX and round-trip tests. The evaluation checks
duplicate-clause targeting. The package check installs a real tarball and tests
both tools. Test documents live in the OS temporary directory. For a starting
point, see [good first issues](https://github.com/farooquiowais/reality-ai/issues?q=is%3Aopen+label%3A%22good+first+issue%22)
and [architecture](docs/architecture.md). For performance work, run
`npm run benchmark` and include environment details with results.

The shell convenience scripts need Bash. On Windows, use Git Bash or WSL; the
Node MCP CLI and .NET tools run natively on Windows.

## Pull requests

1. Fork the project and create a focused branch from `master`.
2. Make the smallest change that addresses the issue and update relevant docs.
3. Run the validation commands above on your change.
4. Open a pull request using the repository template. Describe behavior changes,
   platform coverage, and any known limitations. Include test output when useful.

Do not commit generated `bin/`, `obj/`, `dist/`, or document output files.

## Release maintainers

See the [maintainer guide](docs/maintainers.md) for dependency maintenance,
release rehearsals, trusted publishing and recovery.
