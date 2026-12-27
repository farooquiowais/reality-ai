import { execFileSync } from "node:child_process";
import assert from "node:assert/strict";
import { mkdtemp, readFile, rm, stat, writeFile } from "node:fs/promises";
import { arch, cpus, platform, release, tmpdir } from "node:os";
import { join } from "node:path";
import { contract, json, root } from "../test-harness/documents.mjs";

const sizes = process.argv.slice(2).map(Number);
if (!sizes.length) sizes.push(100, 500, 1000);
assert.ok(sizes.every(n => Number.isInteger(n) && n >= 1 && n <= 2000), "Use 1–2000 page blocks");
const dotnet = (...args) => execFileSync("dotnet", args, { cwd: root, encoding: "utf8", timeout: 180_000 });
function build(folder, name) {
  const path = join(root, folder, name);
  dotnet("build", path, "-c", "Release", "--nologo");
  return join(path, "bin", "Release", "net8.0", `${name}.dll`);
}
const convert = build("document-conversion", "docx-md-bookmarks");
const edit = build("content-insertion", "apply-ops");
function measure(...args) {
  const start = performance.now();
  const result = dotnet(...args);
  const ms = Math.round(performance.now() - start);
  const { peakBytes } = JSON.parse(result.trim().split(/\r?\n/).at(-1));
  return { ms, peakMiB: Math.round(peakBytes / 2 ** 20) };
}

async function benchmark(pages) {
  const dir = await mkdtemp(join(tmpdir(), "reality-benchmark-"));
  const file = name => join(dir, name);
  try {
    const src = file("source.docx"), sidecar = file("sidecar.json"), marked = file("bookmarked.docx");
    const output = file("redline.docx"), log = file("edits.jsonl");
    await contract(src, pages);
    const conversion = measure(convert, "convert-md", src, file("review.md"), sidecar, marked, file("plan.json"), file("context.json"));
    dotnet(convert, "extract-bookmarks", marked, file("actual.json"));
    const { entries } = await json(file("plan.json"));
    const { index } = await json(sidecar);
    assert.deepEqual((await json(file("actual.json"))).entries, entries);
    assert.deepEqual(entries.map(e => e.id), Object.keys(index));
    const ops = entries.filter(e => /^Fee \d+$/.test(e.text)).map(e => ({
      Id: e.id, Type: "REWRITE_PARAGRAPH", NewText: `${e.text} amended`,
    }));
    assert.equal(ops.length, pages);
    await writeFile(file("ops.json"), JSON.stringify({ ops }));
    const application = measure(edit, "--source", src, "--input", marked, "--sidecar", sidecar,
      "--ops", file("ops.json"), "--out-redline", output, "--log", log);
    const applied = (await readFile(log, "utf8")).trim().split(/\r?\n/).filter(line => JSON.parse(line).Status === "applied").length;
    assert.equal(applied, pages);
    const result = { pages, anchors: entries.length, applied, conversion, application, outputBytes: (await stat(output)).size };
    console.log(JSON.stringify(result));
    for (const step of [conversion, application]) {
      assert.ok(step.ms < 120_000, "Helper took over two minutes");
      assert.ok(step.peakMiB < 1536, "Helper exceeded 1.5 GiB peak working set");
    }
  } finally {
    await rm(dir, { recursive: true, force: true, maxRetries: 3 });
  }
}

console.log(JSON.stringify({ platform: platform(), os: release(), arch: arch(), cpu: cpus()[0].model,
  node: process.version, sdk: dotnet("--version").trim() }));
for (const pages of sizes) await benchmark(pages);
