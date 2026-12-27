import assert from "node:assert/strict";
import { spawnSync } from "node:child_process";
import {
  mkdtemp,
  readFile,
  rm,
  stat,
  writeFile,
} from "node:fs/promises";
import os from "node:os";
import path from "node:path";
import { fileURLToPath } from "node:url";
import test from "node:test";
import { openDoc, nodes, attr } from "./documents.mjs";

const testDirectory = path.dirname(fileURLToPath(import.meta.url));
const repositoryRoot = path.resolve(testDirectory, "..");
const conversionProject = path.join(
  repositoryRoot,
  "document-conversion",
  "docx-md-bookmarks",
  "docx-md-bookmarks.csproj",
);
const applyOpsProject = path.join(
  repositoryRoot,
  "content-insertion",
  "apply-ops",
  "apply-ops.csproj",
);
const sampleDocx = path.join(
  repositoryRoot,
  "examples",
  "PEB_Draft",
  "PEB_Draft_onlyoffice.docx",
);

function runDotnet(args, description) {
  const result = spawnSync("dotnet", args, {
    cwd: repositoryRoot,
    encoding: "utf8",
    timeout: 300_000,
    maxBuffer: 10 * 1024 * 1024,
    windowsHide: true,
  });

  assert.equal(result.error, undefined, result.error?.message);
  assert.equal(
    result.status,
    0,
    `${description} failed (exit ${result.status})\n${result.stdout}\n${result.stderr}`,
  );
}

test(
  "sample DOCX converts, validates bookmark IDs, and accepts a redline operation",
  async () => {
    const outputDirectory = await mkdtemp(
      path.join(os.tmpdir(), "reality-ai-test-"),
    );

    try {
      const markdownPath = path.join(outputDirectory, "sample.md");
      const sidecarPath = path.join(outputDirectory, "sample.sidecar.json");
      const bookmarkedPath = path.join(
        outputDirectory,
        "sample_with_bookmarks.docx",
      );
      const plannedPath = path.join(outputDirectory, "sample.planned.json");
      const contextPath = path.join(
        outputDirectory,
        "sample.planned_context.json",
      );
      const actualPath = path.join(outputDirectory, "sample.actual.json");
      const operationsPath = path.join(outputDirectory, "operations.json");
      const redlinePath = path.join(outputDirectory, "sample.redlined.docx");
      const logPath = path.join(outputDirectory, "operations.jsonl");

      runDotnet(
        [
          "run",
          "--project",
          conversionProject,
          "--",
          "convert-md",
          sampleDocx,
          markdownPath,
          sidecarPath,
          bookmarkedPath,
          plannedPath,
          contextPath,
        ],
        "DOCX conversion",
      );

      const markdown = await readFile(markdownPath, "utf8");
      const sidecar = JSON.parse(await readFile(sidecarPath, "utf8"));
      const planned = JSON.parse(await readFile(plannedPath, "utf8"));
      const sidecarIds = Object.keys(sidecar.index).sort();
      const plannedIds = planned.entries.map((entry) => entry.id).sort();

      assert.ok(sidecarIds.length > 0, "conversion should create bookmark IDs");
      assert.deepEqual(sidecarIds, plannedIds);
      assert.match(markdown, /\[\[BMK_[^\]]+\]\]/u);

      runDotnet(
        [
          "run",
          "--project",
          conversionProject,
          "--",
          "extract-bookmarks",
          bookmarkedPath,
          actualPath,
        ],
        "Bookmark extraction",
      );
      const actual = JSON.parse(await readFile(actualPath, "utf8"));
      assert.deepEqual(
        actual.entries.map((entry) => entry.id).sort(),
        plannedIds,
      );

      // This template begins with many pending revisions. Select ordinary text
      // paragraphs for the five happy paths; the fidelity suite exercises refusals.
      const xml = (await openDoc(bookmarkedPath))("document");
      const editable = new Set(nodes(xml, "bookmarkStart").filter(b => {
        const p = b.parentNode;
        return p.localName === "p" && nodes(p, "t").length > 0 &&
          Array.from(p.childNodes).every(e => e.nodeType !== 1 || ["pPr", "bookmarkStart", "bookmarkEnd", "r"].includes(e.localName)) &&
          nodes(p, "r").every(r => Array.from(r.childNodes).every(e => e.nodeType !== 1 || ["rPr", "t"].includes(e.localName)));
      }).map(b => attr(b, "name")));
      const paragraphEntries = planned.entries.filter(e => e.id.startsWith("BMK_P_") && editable.has(e.id));
      assert.ok(
        paragraphEntries.length >= 5,
        "sample needs five paragraph bookmarks for operation coverage",
      );
      const firstWordForSpan = paragraphEntries[4].text
        .split(/\s+/u)
        .find((word) => word.length > 0);
      assert.ok(firstWordForSpan, "span-comment target must have text");
      await writeFile(
        operationsPath,
        JSON.stringify(
          {
            meta: { author: "Reality AI test", reason: "Integration test" },
            ops: [
              {
                Id: paragraphEntries[0].id,
                Type: "COMMENT",
                Scope: "paragraph",
                Comment: "Automated integration test comment.",
              },
              {
                Id: paragraphEntries[1].id,
                Type: "INSERT",
                Position: "after",
                Text: "Automated integration test insertion.",
              },
              {
                Id: paragraphEntries[2].id,
                Type: "REWRITE_PARAGRAPH",
                NewText: "Automated integration test replacement.",
                Comment: "Automated integration test rewrite comment.",
              },
              {
                Id: paragraphEntries[3].id,
                Type: "DELETE_PARAGRAPH",
                Comment: "Automated integration test deletion comment.",
              },
              {
                Id: paragraphEntries[4].id,
                Type: "COMMENT",
                Scope: "span",
                Match: { Text: firstWordForSpan, Occurrence: 1 },
                Comment: "Automated integration test span comment.",
              },
            ],
          },
          null,
          2,
        ),
        "utf8",
      );

      runDotnet(
        [
          "run",
          "--project",
          applyOpsProject,
          "--",
          "--input",
          bookmarkedPath,
          "--sidecar",
          sidecarPath,
          "--ops",
          operationsPath,
          "--out-redline",
          redlinePath,
          "--log",
          logPath,
        ],
        "DOCX edit application",
      );

      assert.ok((await stat(redlinePath)).size > 0);
      const logEntries = (await readFile(logPath, "utf8"))
        .split(/\r?\n/u)
        .filter(Boolean)
        .map((line) => JSON.parse(line));
      assert.equal(logEntries.length, 5);
      assert.ok(
        logEntries.every(
          (entry) => (entry.Status ?? entry.status) === "applied",
        ),
        JSON.stringify(logEntries),
      );
    } finally {
      await rm(outputDirectory, { recursive: true, force: true });
    }
  },
);
