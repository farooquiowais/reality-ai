# Windows quickstart (PowerShell)

The MCP CLI uses native Node and .NET path handling; Git Bash or WSL is only needed for the optional `.sh` scripts. Use PowerShell 7 or Windows PowerShell 5.1, Node.js 20+, npm and the .NET 8 SDK. This guide uses a synthetic DOCX. Do not test with a confidential contract.

## Build and verify the Windows path

From a fresh repository clone:

```powershell
node --version
npm --version
dotnet --version  # Expected: 8.x
npm ci
npm run build
.\docs\windows-quickstart.ps1 -CheckOnly
```

The check generates `Sample Contract.docx` beneath a temporary directory whose name also contains spaces. It connects over MCP, reads the document, previews a Word comment, writes a redline and verifies the source is unchanged. The fixture and output are removed afterward. CI runs this check on Windows. For the full cross-platform suite run `npm run test-harness`.

## Connect Codex to the checkout

From the repository root:

```powershell
$server = Join-Path (Get-Location).Path 'reality-ai-mcp\dist\index.js'
codex mcp add reality_ai -- node $server
codex mcp get reality_ai
```

Open a Codex session in the repository and use `$docx-review` with an absolute path. Quote the path in the prompt, for example:

```text
$docx-review Review 'C:\Contracts\Sample Agreement.docx'. Preview any proposed edits; do not save a redline until I approve.
```

Keep the .NET SDK installed. The document helpers restore NuGet packages on first use. For the published release, follow the [main quickstart](../README.md#start-the-published-npm-server).
