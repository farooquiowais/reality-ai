import assert from "node:assert/strict";
import { spawnSync } from "node:child_process";
import { readFile } from "node:fs/promises";
import path from "node:path";
import { fileURLToPath } from "node:url";
import test from "node:test";

const testDirectory = path.dirname(fileURLToPath(import.meta.url));
const repositoryRoot = path.resolve(testDirectory, "..");
const pkg = JSON.parse(await readFile(path.join(repositoryRoot, "package.json"), "utf8"));
const serverEntry = path.join(
  repositoryRoot,
  "reality-ai-mcp",
  "dist",
  "index.js",
);

function sendMcpMessages(messages) {
  const result = spawnSync(process.execPath, [serverEntry], {
    cwd: repositoryRoot,
    encoding: "utf8",
    input: `${messages.map((message) => JSON.stringify(message)).join("\n")}\n`,
    timeout: 30_000,
    maxBuffer: 2 * 1024 * 1024,
  });

  assert.equal(result.error, undefined, result.error?.message);
  assert.equal(
    result.status,
    0,
    `MCP server exited with ${result.status}\n${result.stderr}`,
  );

  return result.stdout
    .split(/\r?\n/u)
    .filter((line) => line.trim().length > 0)
    .map((line) => JSON.parse(line));
}

function handshakeMessages(request) {
  return [
    {
      jsonrpc: "2.0",
      id: 1,
      method: "initialize",
      params: {
        protocolVersion: "2024-11-05",
        capabilities: {},
        clientInfo: { name: "reality-ai-test", version: pkg.version },
      },
    },
    {
      jsonrpc: "2.0",
      method: "notifications/initialized",
      params: {},
    },
    request,
  ];
}

test("MCP CLI starts and advertises both document tools", () => {
  const responses = sendMcpMessages(
    handshakeMessages({
      jsonrpc: "2.0",
      id: 2,
      method: "tools/list",
      params: {},
    }),
  );
  const initializeResponse = responses.find((response) => response.id === 1);
  const toolsResponse = responses.find((response) => response.id === 2);
  const applyTool = toolsResponse?.result?.tools.find(
    (tool) => tool.name === "apply_edits_to_docx",
  );

  assert.ok(initializeResponse?.result?.serverInfo);
  assert.equal(initializeResponse.result.serverInfo.name, "reality-ai-mcp");
  assert.equal(initializeResponse.result.serverInfo.version, pkg.version);
  assert.deepEqual(
    toolsResponse?.result?.tools.map((tool) => tool.name).sort(),
    ["apply_edits_to_docx", "close_document", "edit_document", "open_document", "read_context", "read_docx_for_analysis"],
  );
  assert.deepEqual(applyTool?.inputSchema.required, [
    "operations",
    "bookmarked_docx_path",
    "sidecar_path",
    "original_file_path",
  ]);
});

test("read tool rejects a missing DOCX without crashing the server", () => {
  const responses = sendMcpMessages(
    handshakeMessages({
      jsonrpc: "2.0",
      id: 2,
      method: "tools/call",
      params: {
        name: "read_docx_for_analysis",
        arguments: {
          filePath: path.join(repositoryRoot, "test-harness", "missing.docx"),
        },
      },
    }),
  );
  const toolResponse = responses.find((response) => response.id === 2);

  assert.ok(toolResponse?.error, JSON.stringify(toolResponse));
  assert.match(toolResponse.error.message, /Input file not found/u);
});

test("operation fixtures contain supported operations", async () => {
  const fixtureNames = ["PEB_DRAFT.json", "PEB_ZSID.json", "SSD_PROP.json"];
  const supportedTypes = new Set([
    "COMMENT",
    "DELETE_PARAGRAPH",
    "INSERT",
    "REWRITE_PARAGRAPH",
  ]);

  for (const fixtureName of fixtureNames) {
    const fixturePath = path.join(testDirectory, fixtureName);
    const fixture = JSON.parse(await readFile(fixturePath, "utf8"));
    assert.ok(Array.isArray(fixture.ops), `${fixtureName} needs an ops array`);
    assert.ok(fixture.ops.length > 0, `${fixtureName} must not be empty`);

    for (const operation of fixture.ops) {
      assert.equal(typeof (operation.Id ?? operation.id), "string");
      assert.ok(
        supportedTypes.has(operation.Type ?? operation.type),
        `Unsupported operation type in ${fixtureName}`,
      );
      if ((operation.Scope ?? operation.scope) === "span") {
        const match = operation.Match ?? operation.match;
        assert.equal(
          typeof (match?.Text ?? match?.text),
          "string",
          `Span operation in ${fixtureName} needs match text`,
        );
      }
    }
  }
});
