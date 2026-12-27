# Contributing

Issues and pull requests are welcome. For substantial changes, open an issue
first to discuss scope and compatibility. Do not report security
vulnerabilities in public issues; follow [SECURITY.md](SECURITY.md) instead.

## Development prerequisites

- Node.js 20+ and npm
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
npm pack --dry-run
```

`test-harness` runs MCP startup/protocol checks and an end-to-end conversion and
redline test against a privacy-edited sample DOCX. Test artifacts are written
to the operating system's temporary directory, not into the repository.

The shell convenience scripts need Bash. On Windows, use Git Bash or WSL; the
Node MCP CLI and .NET tools run natively on Windows.

## Pull requests

1. Create a focused branch from `main`.
2. Make the smallest change that addresses the issue and update relevant docs.
3. Run the validation commands above on your change.
4. Open a pull request using the repository template. Describe behavior changes,
   platform coverage, and any known limitations. Include test output when useful.

Do not commit generated `bin/`, `obj/`, `dist/`, or document output files.

## Release maintainers

The `.github/workflows/publish.yml` workflow runs for `v*` tags, verifies the
tag matches `package.json`, runs the test harness, and publishes to npm with
provenance. Before tagging, configure npm Trusted Publishing for this GitHub
repository and the `publish.yml` workflow, and make the package's npm
permissions public. Do not add an npm token to repository secrets.
