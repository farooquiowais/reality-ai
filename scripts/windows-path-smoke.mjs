import assert from "node:assert/strict";
import { mkdtemp, readFile, rm, stat } from "node:fs/promises";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { contract, connect, json } from "../test-harness/documents.mjs";

const folder = await mkdtemp(join(tmpdir(), "Reality AI PowerShell "));
const source = join(folder, "Sample Contract.docx");
const mcp = await connect(folder);
try {
  await contract(source, 1);
  const original = await readFile(source);
  const read = await mcp.read(source);
  assert.equal(read.original_file_path, source);
  assert.ok(read.coverage.body > 0);
  const { entries } = await json(join(read.artifacts.sidecar_path, "..", "review.planned.json"));
  const Id = entries.find(item => item.text === "Payment is due within 30 days of invoice.").id;
  assert.equal((await mcp.edit(read, [{ Id, Type: "COMMENT", Comment: "PowerShell path-with-spaces check." }], true)).would_apply, 1);
  const saved = await mcp.edit(read, [{ Id, Type: "COMMENT", Comment: "PowerShell path-with-spaces check." }]);
  assert.equal(saved.applied, 1);
  assert.match(saved.final_docx_path, /Reality AI PowerShell .*[/\\]Sample Contract_transformed_/u);
  assert.ok((await stat(saved.final_docx_path)).size > 0);
  assert.deepEqual(await readFile(source), original);
  console.log(`Node ${process.version}; MCP read, preview and apply passed for a DOCX path containing spaces: ${source}`);
} finally {
  await mcp.client.close();
  await rm(folder, { recursive: true, force: true, maxRetries: 3 });
}
