import assert from "node:assert/strict";
import { execFileSync } from "node:child_process";
import { mkdtemp, readFile, readdir, rm, writeFile } from "node:fs/promises";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { after, before, test } from "node:test";
import { attr, clause, connect, contract, json, nodes, openDoc, paragraphById, root, sharedHeaderContract, text } from "./documents.mjs";

let dir, source, original, mcp, review, entries, sidecar;
const id = (value, n = 0) => entries.filter(e => e.text === value)[n].id;
const byText = needle => entries.find(e => e.text.includes(needle)).id;
const span = (Id, Text, Occurrence = 1) => ({ Id, Type: "COMMENT", Scope: "span", Match: { Text, Occurrence }, Comment: "Check this term." });
const rewrite = (Id, NewText) => ({ Id, Type: "REWRITE_PARAGRAPH", NewText });

before(async () => {
  dir = await mkdtemp(join(tmpdir(), "reality test "));
  source = join(dir, "عقد review.docx");
  await contract(source);
  original = await readFile(source);
  mcp = await connect(dir);
  review = await mcp.read(source);
  sidecar = await json(review.artifacts.sidecar_path);
  entries = (await json(join(review.artifacts.sidecar_path, "..", "review.planned.json"))).entries;
});

after(async () => {
  await mcp?.client.close();
  if (dir) await rm(dir, { recursive: true, force: true, maxRetries: 3 });
});

test("compact sessions deliver all context at the budget boundary or paginate without gaps", async () => {
  async function call(name, args) {
    const result = await mcp.client.callTool({name, arguments:args});
    return JSON.parse(result.content[0].text);
  }
  const full = await call('open_document', {filePath:source, mode:'full'});
  const limited = await call('open_document', {filePath:source, token_budget:200});
  const document_id = limited.document_id;
  const read = (mode, extra={}) => call('read_context',{document_id,mode,...extra});
  assert.equal(limited.mode,'page');
  const refs = r => Array.from(r.content.matchAll(/^\[(P\d+)/gm), m=>m[1]);
  const seen = refs(limited);
  let page = limited;
  while(page.next_cursor !== null) {
    page = await read('page',{cursor:page.next_cursor,token_budget:200});
    assert.ok(page.content_tokens <= 200);
    seen.push(...refs(page));
  }
  assert.deepEqual(seen,refs(full));
  assert.equal(page.first_unread_cursor,null);
  assert.equal((await read('auto',{token_budget:full.full_tokens})).content,full.content);
  await assert.rejects(read('full',{token_budget:200}),/needs/);
  const hits = await read('search',{queries:[clause]});
  assert.equal(hits.matched,2);
  assert.match((await read('comments')).content,/Existing note/);
  assert.match((await read('table',{part:'/word/document.xml',table:1})).content,/Nested fee/);
  const plan = {document_id,dry_run:true,operations:[rewrite(refs(hits)[1],clause.replace('30','45'))]};
  assert.equal((await call('edit_document',plan)).would_apply,1);
  await call('close_document',{document_id});
  await assert.rejects(read('stats'),/closed/);
  await call('close_document',{document_id:full.document_id});
});

test("duplicate clauses and repeated part text have distinct, repeatable anchors", async () => {
  const second = await mcp.read(source);
  assert.equal(second.markdown_content, review.markdown_content);
  assert.notEqual(id(clause), id(clause, 1));
  assert.match(review.markdown_content, /Existing note/);
  assert.equal(review.coverage.header, 2);
  assert.equal(review.coverage.footer, 2);
  assert.equal(review.coverage.in_tables, 4);
  assert.equal(sidecar.index[id("Nested fee")].cells.length, 2);
  assert.equal(sidecar.index[id("Header table")].part, "/word/header1.xml");
});

test("word-level rewrite preserves formatting, numbering, surrounding revisions and the source", async () => {
  const target = byText("Notice:");
  const result = await mcp.edit(review, [rewrite(target, "Notice: at least 21 days."),
    { ...rewrite(id(clause, 1), clause.replace("30", "45")), Comment: "Schedule B only" }]);
  assert.equal(result.status, "success");
  assert.deepEqual(result.validation, { inputErrors: 0, outputErrors: 0 });
  const doc = await openDoc(result.final_docx_path);
  const body = doc("document");
  const p = paragraphById(body, target);
  assert.equal(text(p), "Notice: at least 21 days.");
  assert.equal(nodes(p, "delText")[0].textContent, "14");
  assert.equal(text(nodes(p, "ins")[0]), "21");
  assert.equal(nodes(nodes(p, "ins")[0], "i").length, 1);
  assert.equal(nodes(p, "b").length, 1);
  assert.equal(attr(nodes(p, "numId")[0], "val"), "1");
  assert.equal(text(paragraphById(body, id(clause))), clause);
  assert.equal(nodes(paragraphById(body, id(clause)), "ins").length, 0);
  assert.equal(text(paragraphById(body, id(clause, 1))), clause.replace("30", "45"));
  assert.equal(nodes(doc("comments"), "comment").length, 3);
  assert.equal(attr(nodes(paragraphById(body, id("Pending amendment 0")), "ins")[0], "author"), "Fixture");
  assert.deepEqual(await readFile(source), original);
  const next = await mcp.read(result.final_docx_path);
  assert.ok(next.markdown_content.includes(`[[${target}]]`));
});

test("span boundaries survive single runs, split runs, collapsed spaces, Unicode and repeated Arabic", async () => {
  const cases = [
    [id(clause), "30 days", 1, "30 days"],
    [byText("supplier"), "supplier's option", 1, "supplier’s  option"],
    [byText("السداد"), "30 يوماً", 2, "30 يوماً"],
    [byText("lait"), "Café - au lait", 1, "Cafe\u0301 — au\u00a0lait"],
  ];
  const result = await mcp.edit(review, cases.map(([target, phrase, count]) => span(target, phrase, count)));
  assert.equal(result.applied, cases.length);
  const body = (await openDoc(result.final_docx_path))("document");
  for (const [target, , count, expected] of cases) {
    const p = paragraphById(body, target);
    const start = nodes(p, "commentRangeStart")[0];
    const end = nodes(p, "commentRangeEnd")[0];
    assert.equal(attr(start, "id"), attr(end, "id"));
    assert.equal(attr(end, "id"), attr(nodes(p, "commentReference")[0], "id"));
    let actual = "";
    for (let r = start.nextSibling; r !== end; r = r.nextSibling) if (r.nodeType === 1) actual += text(r);
    assert.equal(actual, expected);
    if (count === 2) assert.ok(start.previousSibling.textContent.includes(expected));
  }
});

test("nested cells, merged cells and shared headers/footers are targeted independently", async () => {
  const result = await mcp.edit(review, [
    rewrite(id("Nested fee"), "Nested deposit"), span(id("Fee 1"), "Fee"),
    rewrite(id("For internal review"), "Header revised"), rewrite(id("For internal review", 1), "Footer revised"),
    { Id: id("Header table"), Type: "INSERT", Text: "New line", Position: "before" },
    { Id: id("Footer note"), Type: "DELETE_PARAGRAPH" },
  ]);
  assert.equal(result.applied, 6);
  assert.equal(result.validation.outputErrors, 0);
  const doc = await openDoc(result.final_docx_path);
  assert.equal(text(paragraphById(doc("document"), id("Nested fee"))), "Nested deposit");
  assert.equal(attr(nodes(doc("document"), "gridSpan")[0], "val"), "2");
  assert.equal(text(doc("header1")), "Header revisedNew lineHeader table");
  assert.equal(text(doc("footer1")), "Footer revised");
  assert.equal(nodes(paragraphById(doc("footer1"), id("Footer note")), "delText")[0].textContent, "Footer note");
});

test("one shared header is indexed once across two sections; identical separate header remains distinct", async () => {
  const source = join(dir,"shared header.docx");
  await sharedHeaderContract(source);
  const read = await mcp.read(source);
  const index = (await json(read.artifacts.sidecar_path)).index;
  const planned = (await json(join(read.artifacts.sidecar_path, "..", "review.planned.json"))).entries;
  const sameText = planned.filter(e => e.text === "For internal review").map(e => [e.id,index[e.id]]).filter(([,location]) => location?.region === "header");
  assert.equal(sameText.length,2,"one anchor for each physical header part");
  assert.equal(new Set(sameText.map(([id])=>id)).size,2);
  assert.deepEqual(sameText.map(([,location])=>location.part).sort(),["/word/header1.xml","/word/header2.xml"]);
  const sharedId = sameText.find(([,location])=>location.part === "/word/header1.xml")[0];
  const distinctId = sameText.find(([,location])=>location.part === "/word/header2.xml")[0];
  assert.notEqual(sharedId,distinctId);
  const result = await mcp.edit(read,[rewrite(sharedId,"Shared header revised")]);
  assert.equal(result.applied,1);
  const doc=await openDoc(result.final_docx_path);
  assert.equal(text(doc("header1")),"Shared header revisedShared header table");
  assert.equal(text(doc("header2")),"For internal reviewDistinct header table");
  const references=nodes(doc("document"),"headerReference");
  assert.deepEqual(references.map(reference=>reference.getAttributeNS("http://schemas.openxmlformats.org/officeDocument/2006/relationships","id")),["h1","h1","h2"]);
  assert.ok(paragraphById(doc("header1"),sharedId));
  assert.ok(paragraphById(doc("header2"),distinctId));
});

test("preview, all-rejected and partial runs give ordered, accurate reports", async () => {
  const before = (await readdir(dir)).filter(x => x.endsWith(".docx"));
  const ok = { id: id(clause), type: "COMMENT", comment: "Confirm." };
  const invalid = [span(id(clause), "not in document"), { ...ok, id: "BMK_P_absent" },
    rewrite(id("Pending amendment 0"), "Replace pending text"), span(id("Footer note"), "note"),
    { Id: id(clause), Type: "INSERT" }, { Id: id(clause), Type: "COMMENT", Scope: "span", Comment: "Ambiguous" }];
  const preview = await mcp.edit(review, [ok], true);
  assert.equal(preview.status, "preview");
  assert.equal(preview.would_apply, 1);
  assert.equal(preview.applied, 0);
  assert.equal(preview.final_docx_path, null);
  const rejected = await mcp.edit(review, invalid);
  assert.equal(rejected.isError, true);
  assert.equal(rejected.status, "rejected");
  assert.equal(rejected.rejected, invalid.length);
  assert.equal(rejected.final_docx_path, null);
  assert.deepEqual((await readdir(dir)).filter(x => x.endsWith(".docx")), before);
  const partial = await mcp.edit(review, [ok, ...invalid]);
  assert.equal(partial.status, "partial");
  assert.equal(partial.applied, 1);
  assert.equal(partial.rejected, invalid.length);
  assert.ok(partial.results.every((r, i) => r.index === i && (i === 0 || r.reason)));
  assert.equal((await readFile(partial.log_path, "utf8")).trim().split("\n").length, invalid.length + 1);
  await assert.rejects(mcp.edit(review, [{ ...ok, type: "UNSUPPORTED" }]), /Invalid/);
  await assert.rejects(mcp.edit(review, [span(id(clause), "30", 0)]), /Invalid/);
});

test("stale source and bookmarked copy are refused before writing output", async () => {
  const file = join(dir, "changed.docx");
  await contract(file, 1);
  const op = [span(id(clause), "30")];
  await assert.rejects(mcp.edit({ ...review, original_file_path: file }, op), /Original has changed/);
  await assert.rejects(mcp.edit({ ...review, artifacts: { ...review.artifacts, bookmarked_docx_path: file } }, op), /do not match/);
});

for (const action of ["accept", "reject"]) {
  test(`CLI ${action} restores the expected text, including paragraph and header revisions`, async () => {
    const file = join(dir, `${action}.json`);
    const target = join(dir, `${action}.docx`);
    await writeFile(file, JSON.stringify({ ops: [
      rewrite(id(clause, 1), clause.replace("30", "45")),
      rewrite(id("For internal review"), "Review only"),
      { Id: id("Nested fee"), Type: "DELETE_PARAGRAPH" },
      { Id: id("Schedule 2"), Type: "INSERT", Text: "New provision" },
    ] }));
    execFileSync("dotnet", [join(root, "content-insertion", "apply-ops", "bin", "Release", "net8.0", "apply-ops.dll"),
      "--input", review.artifacts.bookmarked_docx_path, "--sidecar", review.artifacts.sidecar_path,
      "--ops", file, "--out-redline", join(dir, `redline-${action}.docx`), "--finalize", action, "--out-final", target]);
    const doc = await openDoc(target);
    const body = doc("document");
    assert.equal(text(body).includes("New provision"), action === "accept");
    assert.equal(text(body).includes("Nested fee"), action === "reject");
    assert.equal(text(body).includes("45 days"), action === "accept");
    assert.equal(text(doc("header1")).includes("Review only"), action === "accept");
    assert.equal(nodes(body, "del").length + nodes(body, "ins").length + nodes(body, "commentReference").length, 0);
  });
}
