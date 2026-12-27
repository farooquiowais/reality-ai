# Dependencies

The npm package combines a TypeScript stdio server and two .NET 8 console tools.
Install Node.js 20+ with npm, and the .NET 8 SDK with `dotnet` on `PATH`.

- `@modelcontextprotocol/sdk` handles tool discovery and stdio. `zod` defines
  the advertised parameter schemas and validates requests.
- Both .NET tools use `DocumentFormat.OpenXml` and compile the same
  `shared/WordParts.cs`. `apply-ops` uses DiffPlex for word-level change blocks,
  System.CommandLine for CLI flags, System.Text.Json for JSON and
  System.IO.Packaging for the document package.
- Development uses TypeScript, Node types, `fflate` for synthetic ZIP fixtures
  and `@xmldom/xmldom` for independent inspection of the resulting XML. These
  test libraries are not installed by the published server.

`package-lock.json` and the two `.csproj` files specify versions. `npm ci`
installs development dependencies. .NET restores NuGet packages on first use.
The optional Bash conversion script needs `jq`; the separate advanced validator
needs `xmllint` and `unzip`. Neither script is required by MCP.
