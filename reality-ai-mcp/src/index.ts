#!/usr/bin/env node
import { execFile } from "node:child_process";
import { randomUUID } from "node:crypto";
import * as fs from "node:fs/promises";
import { createRequire } from "node:module";
import * as os from "node:os";
import * as path from "node:path";
import { promisify } from "node:util";
import { Server } from "@modelcontextprotocol/sdk/server/index.js";
import { StdioServerTransport } from "@modelcontextprotocol/sdk/server/stdio.js";
import { CallToolRequestSchema, ErrorCode, ListToolsRequestSchema, McpError } from "@modelcontextprotocol/sdk/types.js";
import { z } from "zod";
import { open, read, close, openReview, session, closeReview } from './context.js';
import { APPLY_OPS_PROJECT_PATH, CONVERSION_PROJECT_PATH, REALITY_AI_ROOT } from "./paths.js";

const { name, version } = createRequire(import.meta.url)("../../package.json");
const server = new Server({ name, version }, { capabilities: { tools: {} } });
const execute = promisify(execFile);

async function runHelper(project: string, args: string[]) {
  try {
    const { stdout } = await execute("dotnet", ["run", "--project", project, "-c", "Release", "--", ...args], {
      cwd: REALITY_AI_ROOT, windowsHide: true, timeout: 300_000, maxBuffer: 10 * 1024 * 1024,
    });
    return stdout.trim().split(/\r?\n/).at(-1)!;
  } catch (err) {
    const { stderr, code, killed } = err as { stderr?: string; code?: string; killed?: boolean };
    const reason = code === "ENOENT" ? "Install the .NET 8 SDK and make dotnet available on PATH."
      : killed ? "Document processing timed out."
      : stderr?.trim().split(/\r?\n/)[0] || "Check the .NET SDK, NuGet restore and input files.";
    throw new McpError(ErrorCode.InternalError, `${path.basename(project)} failed: ${reason}`);
  }
}

const file = z.string().min(1);
const readInput = z.strictObject({ filePath: file.describe("Path to a .docx file; absolute paths recommended.") });
const content = z.string().regex(/\S/u);
const operation = z.strictObject({
  Id: z.string().startsWith("BMK_"),
  Type: z.enum(["COMMENT", "INSERT", "REWRITE_PARAGRAPH", "DELETE_PARAGRAPH"]),
  Comment: content.optional(), Scope: z.enum(["paragraph", "span"]).optional(),
  Match: z.strictObject({ Text: content, Occurrence: z.number().int().positive().optional() }).optional(),
  Text: content.optional(), NewText: content.optional(), Position: z.enum(["before", "after"]).optional(),
});
const editInput = z.strictObject({
  operations: z.array(operation).min(1).max(1000),
  bookmarked_docx_path: file, sidecar_path: file, original_file_path: file,
  dry_run: z.boolean().optional().describe("Simulate and validate on a copy, without saving a redline."),
});
const compactEdit = close.extend({ operations: z.array(operation.extend({ Id: z.string().regex(/^P[1-9]\d*$/) })).min(1).max(1000), dry_run: z.boolean().optional() });

function schema(value: z.ZodObject) {
  const { $schema, ...json } = z.toJSONSchema(value, { target: "draft-7" });
  return { ...json, type: "object" as const };
}

server.setRequestHandler(ListToolsRequestSchema, async () => ({ tools: [
  { name:'open_document', inputSchema:schema(open), description:'For contracts prefer auto with the available document token_budget: returns full compact text if it fits, else first page. Explicit full without budget returns all indexed content. Keep document_id.' },
  { name:'read_context', inputSchema:schema(read), description:'Read cached document by document_id. Use full, page with next_cursor until null, outline, section, search with queries, references with refs, paragraphs, table, comments or stats. Delivered counts are not review completion.' },
  { name:'edit_document', inputSchema:schema(compactEdit), description:'Preview with dry_run:true or apply edits with session P-number IDs from open_document. Check rejected results.' },
  { name:'close_document', inputSchema:schema(close), description:'Forget this session and delete its temporary analysis files.' },
  { name: "read_docx_for_analysis", inputSchema: schema(readInput),
    description: "Read DOCX paragraphs, table cells, headers and footers as annotated Markdown. Reuse all returned paths for edits." },
  { name: "apply_edits_to_docx", inputSchema: schema(editInput),
    description: "Use current bookmark IDs. COMMENT requires Comment and for span, Match.Text. INSERT needs Text; REWRITE_PARAGRAPH needs NewText. Preview with dry_run. Check rejected operations before reporting success." },
] }));

function parse<T extends z.ZodType>(type: T, value: unknown): z.output<T> {
  const result = type.safeParse(value);
  if (result.success) return result.data;
  const problem = result.error.issues[0];
  throw new McpError(ErrorCode.InvalidParams, `Invalid ${problem.path.join(".") || "arguments"}: ${problem.code}`);
}

// Legacy .NET fixtures use camelCase. Reject duplicate spellings instead of
// allowing the JSON parser and editor to pick different values for a field.
function canonical(value: unknown): unknown {
  if (!value || typeof value !== "object" || Array.isArray(value)) return value;
  const out: Record<string, unknown> = Object.create(null);
  for (const [key, raw] of Object.entries(value)) {
    const name = key.charAt(0).toUpperCase() + key.slice(1);
    if (name in out) throw new McpError(ErrorCode.InvalidParams, "Duplicate operation field.");
    if (name === "Match") out[name] = canonical(raw);
    else if (typeof raw === "string" && ["Position", "Scope", "Type"].includes(name))
      out[name] = name === "Type" ? raw.toUpperCase() : raw.toLowerCase();
    else out[name] = raw;
  }
  return out;
}

async function inputFile(raw: string, extension: string) {
  const resolved = path.resolve(raw);
  if (path.extname(resolved).toLowerCase() !== extension)
    throw new McpError(ErrorCode.InvalidParams, `Input file must have a ${extension} extension.`);
  if (!(await fs.stat(resolved).catch(() => null))?.isFile())
    throw new McpError(ErrorCode.InvalidParams, `Input file not found: ${resolved}`);
  return resolved;
}

function response(payload: object, isError = false) {
  return { content: [{ type: "text" as const, text: JSON.stringify(payload) }], isError };
}

async function readDocument(args: unknown, compact?: z.infer<typeof open>) {
  const original = await inputFile(parse(readInput, args).filePath, ".docx");
  const dir = await fs.mkdtemp(path.join(os.tmpdir(), "reality-ai-read-"));
  const markdown = path.join(dir, "review.md");
  const sidecar = path.join(dir, "review.sidecar.json");
  const bookmarked = path.join(dir, "review_with_bookmarks.docx");
  try {
    await runHelper(CONVERSION_PROJECT_PATH, ["convert-md", original, markdown, sidecar, bookmarked,
      path.join(dir, "review.planned.json"), path.join(dir, "review.planned_context.json")]);
    const { index } = JSON.parse(await fs.readFile(sidecar, "utf8"));
    const coverage = { body: 0, header: 0, footer: 0, in_tables: 0 };
    for (const item of Object.values(index) as { region: "body" | "header" | "footer"; cells: unknown[] }[]) {
      coverage[item.region]++;
      if (item.cells.length) coverage.in_tables++;
    }
    if (compact) return response({coverage,...await openReview(dir,{ original_file_path: original, bookmarked_docx_path: bookmarked, sidecar_path: sidecar },compact)});
    return response({ markdown_content: await fs.readFile(markdown, "utf8"), original_file_path: original,
      artifacts: { sidecar_path: sidecar, bookmarked_docx_path: bookmarked }, coverage });
  } catch (error) {
    await fs.rm(dir, { recursive: true, force: true });
    throw error;
  }
}

const logEntry = z.object({ Index: z.number().int(), Id: z.string(), Type: z.string(),
  Status: z.enum(["applied", "would_apply", "rejected"]), Reason: z.string().optional() });

async function editDocument(args: Record<string, unknown> = {}) {
  const input = parse(editInput, { ...args, operations: Array.isArray(args.operations)
    ? args.operations.map(canonical) : args.operations });
  const original = await inputFile(input.original_file_path, ".docx");
  const bookmarked = await inputFile(input.bookmarked_docx_path, ".docx");
  const sidecar = await inputFile(input.sidecar_path, ".json");
  const preview = input.dry_run ?? false;
  const dir = await fs.mkdtemp(path.join(os.tmpdir(), "reality-ai-edits-"));
  const ops = path.join(dir, "ops.json");
  const log = path.join(dir, "operations.jsonl");
  const staged = path.join(dir, "staged.docx");
  try {
    await fs.writeFile(ops, JSON.stringify({ meta: { author: "Reality AI" }, ops: input.operations }), { mode: 0o600 });
    const summary = JSON.parse(await runHelper(APPLY_OPS_PROJECT_PATH, ["--input", bookmarked, "--source", original,
      "--sidecar", sidecar, "--ops", ops, "--log", log, ...(preview ? ["--dry-run"] : ["--out-redline", staged])]));
    const entries = (await fs.readFile(log, "utf8")).trim().split(/\r?\n/).map(line => logEntry.parse(JSON.parse(line)));
    const rejected = entries.filter(entry => entry.Status === "rejected").length;
    const accepted = entries.length - rejected;
    if (entries.length !== input.operations.length || accepted !== summary.accepted || rejected !== summary.rejected)
      throw new Error("Incomplete edit report.");
    let final: string | null = null;
    if (!preview && accepted > 0) {
      const { dir, name } = path.parse(original);
      final = path.join(dir, `${name}_transformed_${randomUUID()}.docx`);
      await fs.copyFile(staged, final, fs.constants.COPYFILE_EXCL);
    }
    return response({ status: !accepted ? "rejected" : rejected ? "partial" : preview ? "preview" : "success",
      dry_run: preview, applied: preview ? 0 : accepted, would_apply: preview ? accepted : 0, rejected,
      results: entries.map(({ Index, Id, Type, Status, Reason }) => ({ index: Index, id: Id, type: Type, status: Status, reason: Reason })),
      validation: summary.validation, final_docx_path: final, log_path: log }, !accepted);
  } catch (error) {
    await fs.rm(dir, { recursive: true, force: true });
    throw error;
  } finally {
    await fs.rm(ops, { force: true });
    await fs.rm(staged, { force: true });
  }
}

server.setRequestHandler(CallToolRequestSchema, async ({ params }) => {
  if(params.name === 'open_document') {
    const input = parse(open,params.arguments);
    return readDocument({filePath:input.filePath},input);
  }
  if(params.name === 'read_context') {
    const input = parse(read,params.arguments);
    return response(session(input.document_id).query(input));
  }
  if(params.name === 'edit_document') {
    const input = parse(compactEdit,params.arguments);
    const doc = session(input.document_id);
    return editDocument({...doc.paths,dry_run:input.dry_run, operations:input.operations.map(op=>({...op,Id:doc.resolve(op.Id)}))});
  }
  if(params.name === 'close_document') return response(await closeReview(parse(close,params.arguments).document_id));
  if (params.name === "read_docx_for_analysis") return readDocument(params.arguments);
  if (params.name === "apply_edits_to_docx") return editDocument(params.arguments);
  throw new McpError(ErrorCode.MethodNotFound, `Unknown tool: ${params.name}`);
});

if (process.argv.includes("--version")) console.log(version);
else if (process.argv.includes("--help")) console.log(`${name} ${version} — DOCX review MCP server over stdio. Requires the .NET 8 SDK.`);
else await server.connect(new StdioServerTransport());
