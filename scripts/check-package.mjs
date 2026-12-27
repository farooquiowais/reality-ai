import assert from "node:assert/strict";
import { execFileSync } from "node:child_process";
import { copyFile, mkdtemp, readFile, rm } from "node:fs/promises";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { clause, connect, contract, json, root } from "../test-harness/documents.mjs";

const dir = await mkdtemp(join(tmpdir(), "reality-package-"));
function npm(cwd, ...args) {
  return execFileSync(process.execPath, [process.env.npm_execpath, ...args], { cwd, encoding: "utf8" }).trim();
}

try {
  const [pack] = JSON.parse(npm(root, "pack", "--json", "--pack-destination", dir));
  const pkg = await json(join(root, "package.json"));
  assert.equal(pack.version, pkg.version);
  const files = pack.files.map(f => f.path);
  for (const required of ["README.md", "LICENSE", "shared/WordParts.cs", pkg.bin[pkg.name]])
    assert.ok(files.includes(required), `Missing ${required}`);
  assert.ok(!files.some(p => /(^|\/)(bin|obj|examples|test-harness)\/|\.docx$/i.test(p)));
  const tarball = join(dir, pack.filename);
  npm(dir, "install", "--ignore-scripts", "--no-fund", "--no-audit", tarball);
  assert.equal(npm(dir, "exec", "--offline", "--", pkg.name, "--version"), pkg.version);
  const cli = join(dir, "node_modules", pkg.name, pkg.bin[pkg.name]);
  assert.ok((await readFile(cli, "utf8")).startsWith("#!/usr/bin/env node"));
  const mcp = await connect(dir, cli);
  try {
    const file = join(dir, "test.docx");
    await contract(file);
    const read = await mcp.read(file);
    assert.match(read.markdown_content, /Nested fee/);
    const Id = read.markdown_content.match(/\[\[(BMK_P_\w+)\]\]/)[1];
    const edit = await mcp.edit(read, [{ Id, Type: "COMMENT", Comment: "Package smoke test" }]);
    assert.equal(edit.applied, 1);
    assert.equal(edit.validation.outputErrors, 0);
    assert.ok((await mcp.read(edit.final_docx_path)).markdown_content.includes(clause));
  } finally { await mcp.client.close(); }
  console.log(`Installed ${pack.id}: executable, README, both helpers and redline verified (${files.length} files).`);
  if (process.argv.includes("--keep")) await copyFile(tarball, join(root, pack.filename));
} finally {
  await rm(dir, { recursive: true, force: true, maxRetries: 3 });
}
