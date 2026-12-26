import { fileURLToPath } from "node:url";
import * as path from "node:path";

const moduleDirectory = path.dirname(fileURLToPath(import.meta.url));
const defaultRepositoryRoot = path.resolve(moduleDirectory, "..", "..");
const configuredRepositoryRoot = process.env.REALITY_AI_ROOT?.trim();

export const REALITY_AI_ROOT = configuredRepositoryRoot
  ? path.resolve(configuredRepositoryRoot)
  : defaultRepositoryRoot;

export const CONVERSION_PROJECT_PATH = path.join(
  REALITY_AI_ROOT,
  "document-conversion",
  "docx-md-bookmarks",
  "docx-md-bookmarks.csproj",
);

export const APPLY_OPS_PROJECT_PATH = path.join(
  REALITY_AI_ROOT,
  "content-insertion",
  "apply-ops",
  "apply-ops.csproj",
);
