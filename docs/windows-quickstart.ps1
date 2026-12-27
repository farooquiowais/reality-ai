param([switch]$CheckOnly)
$ErrorActionPreference = 'Stop'

foreach ($name in @('node', 'npm', 'npx', 'dotnet')) {
    if (-not (Get-Command $name -ErrorAction SilentlyContinue)) {
        throw "Install $name and ensure it is available on PATH."
    }
}
$nodeVersion = node --version
$npmVersion = npm --version
$npxVersion = npx --version
$dotnetVersion = dotnet --version
Write-Host "Node $nodeVersion; npm $npmVersion; npx $npxVersion; .NET SDK $dotnetVersion; PowerShell $($PSVersionTable.PSVersion)"

if ($CheckOnly) {
    node scripts/windows-path-smoke.mjs
    if ($LASTEXITCODE -ne 0) { throw 'Windows MCP path smoke test failed.' }
    exit 0
}

if ($dotnetVersion -notmatch '^8\.') { throw 'Install the .NET 8 SDK for this checkout.' }
npm ci
if ($LASTEXITCODE -ne 0) { throw 'npm ci failed.' }
npm run build
if ($LASTEXITCODE -ne 0) { throw 'MCP server build failed.' }

$server = Join-Path (Get-Location).Path 'reality-ai-mcp\dist\index.js'
Write-Host 'Register the local server with Codex (requires Codex CLI):'
Write-Host "codex mcp add reality_ai -- node `"$server`""
Write-Host 'Then start a Codex session in this checkout.'
Write-Host 'Ask it to review an absolute path, for example:'
Write-Host "`$docx-review Read 'C:\Contracts\Sample Agreement.docx'. Preview proposed edits before saving."
Write-Host 'PowerShell passes quoted paths, including spaces, to the MCP server as one argument.'
