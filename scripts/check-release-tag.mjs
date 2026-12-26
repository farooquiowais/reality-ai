import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";

const packageJson = JSON.parse(await readFile(new URL("../package.json", import.meta.url), "utf8"));
const tag = process.env.GITHUB_REF_NAME;

assert.ok(tag, "GITHUB_REF_NAME must be set by the release workflow");
assert.equal(
  tag,
  `v${packageJson.version}`,
  `Release tag ${tag} must match package version v${packageJson.version}`,
);

console.log(`Release tag ${tag} matches package version ${packageJson.version}.`);
