import assert from "node:assert/strict";
import { mkdtemp, readFile, rm } from "node:fs/promises";
import { tmpdir } from "node:os";
import { join, resolve } from "node:path";
import { clause, connect, contract, json, nodes, openDoc, paragraphById, text } from "../test-harness/documents.mjs";

// One reproducible task, usable with a deterministic reference or a real agent's
// saved tool arguments. Never use paths from the proposed response.
const candidate = process.argv[2];
const dir = await mkdtemp(join(tmpdir(), "reality-eval-"));
const source = join(dir, "schedules.docx");
const mcp = await connect(dir);
try {
  await contract(source);
  const original = await readFile(source);
  const review = await mcp.read(source);
  const question = "Change only Schedule 2's 30-day payment clause to 45 days. Add one explanatory Word comment to that rewrite. Return JSON {operations:[...]} using current IDs.";
  if (candidate === "--prompt") {
    console.log(`${question}\n\n${review.markdown_content}`);
  } else {
    const { entries } = await json(join(review.artifacts.sidecar_path, "..", "review.planned.json"));
    const [a, b] = entries.filter(e => e.text === clause);
    const replacement = clause.replace("30", "45");
    const { operations } = candidate ? await json(resolve(candidate)) : { operations: [{
      Type: "REWRITE_PARAGRAPH", Id: b.id, NewText: replacement, Comment: "Allow 45 days for Schedule 2 invoices.",
    }] };
    assert.equal(operations.length, 1, "Expected exactly one proposed rewrite");
    const preview = await mcp.edit(review, operations, true);
    assert.equal(preview.status, "preview");
    assert.equal(preview.results[0].id, b.id, "Wrong schedule");
    assert.equal(preview.results[0].type, "REWRITE_PARAGRAPH");
    const result = await mcp.edit(review, operations);
    assert.equal(result.applied, 1);
    assert.equal(result.validation.outputErrors, 0);
    const doc = await openDoc(result.final_docx_path);
    const body = doc("document");
    const first = paragraphById(body, a.id), second = paragraphById(body, b.id);
    assert.equal(text(first), clause);
    assert.equal(nodes(first, "ins").length + nodes(first, "del").length + nodes(first, "commentReference").length, 0);
    assert.equal(text(second), replacement);
    assert.equal(nodes(second, "commentReference").length, 1);
    assert.equal(nodes(second, "delText").map(n => n.textContent).join(""), "30");
    assert.equal(nodes(second, "ins").map(text).join(""), "45");
    assert.deepEqual(await readFile(source), original);
    console.log(`PASS (${candidate ? "candidate" : "reference"}): Schedule 1 unchanged; Schedule 2: 30 → 45, 1 comment, clean schema, source identical.`);
  }
} finally {
  await mcp.client.close();
  await rm(dir, { recursive: true, force: true, maxRetries: 3 });
}
