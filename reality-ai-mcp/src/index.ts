#!/usr/bin/env node
import { execFile } from "node:child_process";
import * as fs from "node:fs/promises";
import * as os from "node:os";
import * as path from "node:path";
import { promisify } from "node:util";
import { Server } from "@modelcontextprotocol/sdk/server/index.js";
import { StdioServerTransport } from "@modelcontextprotocol/sdk/server/stdio.js";
import {
  CallToolRequestSchema,
  ErrorCode,
  ListToolsRequestSchema,
  McpError,
} from "@modelcontextprotocol/sdk/types.js";
import { z } from "zod";
import {
  APPLY_OPS_PROJECT_PATH,
  CONVERSION_PROJECT_PATH,
  REALITY_AI_ROOT,
} from "./paths.js";

const execFileAsync = promisify(execFile);
const MAX_PROCESS_OUTPUT_BYTES = 10 * 1024 * 1024;

async function ensureDirectoryExists(dirPath: string): Promise<void> {
  await fs.mkdir(dirPath, { recursive: true });
}

function timestampForFilename(): string {
  return new Date().toISOString().replace(/[:.]/g, "-");
}

function processErrorMessage(error: unknown): string {
  if (typeof error !== "object" || error === null) return String(error);

  const processError = error as {
    message?: unknown;
    stdout?: unknown;
    stderr?: unknown;
  };
  return [processError.message, processError.stdout, processError.stderr]
    .filter((part) => typeof part === "string" && part.length > 0)
    .join("\n");
}

async function runDotnet(args: string[], action: string): Promise<void> {
  try {
    await execFileAsync("dotnet", args, {
      cwd: REALITY_AI_ROOT,
      windowsHide: true,
      maxBuffer: MAX_PROCESS_OUTPUT_BYTES,
      encoding: "utf8",
    });
  } catch (error) {
    throw new McpError(
      ErrorCode.InternalError,
      `${action}: ${processErrorMessage(error)}`,
    );
  }
}

const server = new Server(
  { name: "reality-ai-mcp", version: "0.1.0" },
  { capabilities: { tools: {} } },
);

server.setRequestHandler(ListToolsRequestSchema, async () => ({
  tools: [
    {
      name: "read_docx_for_analysis",
      description:
        "Converts a DOCX file to bookmark-annotated Markdown and returns the bookmarked DOCX and sidecar paths needed for edits.",
      inputSchema: {
        type: "object",
        properties: {
          filePath: {
            type: "string",
            description:
              "Path to a .docx file; absolute paths are recommended, and relative paths resolve from the MCP process working directory.",
          },
        },
        required: ["filePath"],
        additionalProperties: false,
      },
    },
    {
      name: "apply_edits_to_docx",
      description:
        "Applies schema-checked paragraph comments, insertions, rewrites, or deletions as tracked changes to a bookmarked DOCX.",
      inputSchema: {
        type: "object",
        properties: {
          operations: {
            type: "array",
            items: { type: "object" },
          },
          bookmarked_docx_path: { type: "string" },
          sidecar_path: { type: "string" },
          original_file_path: {
            type: "string",
            description:
              "Absolute path to the original DOCX returned by read_docx_for_analysis; the redline is saved beside it.",
          },
        },
        required: [
          "operations",
          "bookmarked_docx_path",
          "sidecar_path",
          "original_file_path",
        ],
        additionalProperties: false,
      },
    },
  ],
}));

server.setRequestHandler(CallToolRequestSchema, async (request) => {
  const { name, arguments: args } = request.params;

  if (name === "read_docx_for_analysis") {
    const { filePath } = z
      .object({ filePath: z.string().min(1) })
      .strict()
      .parse(args);
    const inputPath = path.resolve(filePath);

    if (path.extname(inputPath).toLowerCase() !== ".docx") {
      throw new McpError(
        ErrorCode.InvalidParams,
        "Input file must have a .docx extension.",
      );
    }

    try {
      await fs.access(inputPath);
    } catch {
      throw new McpError(
        ErrorCode.InvalidParams,
        `Input file not found: ${inputPath}`,
      );
    }

    const filename = path.basename(inputPath, path.extname(inputPath));
    const outputDir = path.join(
      os.tmpdir(),
      "reality-ai-mcp",
      filename,
      timestampForFilename(),
    );
    await ensureDirectoryExists(outputDir);

    const outMarkdown = path.join(outputDir, `${filename}.md`);
    const outSidecar = path.join(outputDir, `${filename}.sidecar.json`);
    const outBookmarked = path.join(
      outputDir,
      `${filename}_with_bookmarks.docx`,
    );
    const outPlanned = path.join(outputDir, `${filename}.planned.json`);
    const outContext = path.join(
      outputDir,
      `${filename}.planned_context.json`,
    );

    await runDotnet(
      [
        "run",
        "--project",
        CONVERSION_PROJECT_PATH,
        "--",
        "convert-md",
        inputPath,
        outMarkdown,
        outSidecar,
        outBookmarked,
        outPlanned,
        outContext,
      ],
      "DOCX conversion failed",
    );

    const markdownContent = await fs.readFile(outMarkdown, "utf8");
    return {
      content: [
        {
          type: "text",
          text: JSON.stringify(
            {
              markdown_content: markdownContent,
              original_file_path: inputPath,
              artifacts: {
                sidecar_path: outSidecar,
                bookmarked_docx_path: outBookmarked,
              },
            },
            null,
            2,
          ),
        },
      ],
    };
  }

  if (name === "apply_edits_to_docx") {
    const {
      operations,
      bookmarked_docx_path,
      sidecar_path,
      original_file_path,
    } = z
      .object({
        operations: z.array(z.record(z.string(), z.unknown())),
        bookmarked_docx_path: z.string().min(1),
        sidecar_path: z.string().min(1),
        original_file_path: z.string().min(1),
      })
      .strict()
      .parse(args);

    const bookmarkedDocxPath = path.resolve(bookmarked_docx_path);
    const sidecarPath = path.resolve(sidecar_path);
    const originalFilePath = path.resolve(original_file_path);

    for (const input of [bookmarkedDocxPath, sidecarPath, originalFilePath]) {
      try {
        await fs.access(input);
      } catch {
        throw new McpError(
          ErrorCode.InvalidParams,
          `Required input file not found: ${input}`,
        );
      }
    }

    const targetDir = path.dirname(originalFilePath);
    const originalName = path.basename(
      originalFilePath,
      path.extname(originalFilePath),
    );
    const finalDocxPath = path.join(
      targetDir,
      `${originalName}_transformed_${timestampForFilename()}.docx`,
    );

    const outputDir = path.join(
      path.dirname(bookmarkedDocxPath),
      "transformed",
      timestampForFilename(),
    );
    await ensureDirectoryExists(outputDir);

    const opsFilePath = path.join(outputDir, "ops.json");
    const logPath = path.join(outputDir, "run.log");
    await fs.writeFile(
      opsFilePath,
      JSON.stringify({ meta: { author: "Reality AI" }, ops: operations }, null, 2),
      "utf8",
    );

    await runDotnet(
      [
        "run",
        "--project",
        APPLY_OPS_PROJECT_PATH,
        "--",
        "--input",
        bookmarkedDocxPath,
        "--sidecar",
        sidecarPath,
        "--ops",
        opsFilePath,
        "--out-redline",
        finalDocxPath,
        "--log",
        logPath,
      ],
      "Applying DOCX edits failed",
    );

    return {
      content: [
        {
          type: "text",
          text: JSON.stringify(
            {
              status: "success",
              final_docx_path: finalDocxPath,
              log_path: logPath,
            },
            null,
            2,
          ),
        },
      ],
    };
  }

  throw new McpError(ErrorCode.MethodNotFound, `Unknown tool: ${name}`);
});

async function main(): Promise<void> {
  const transport = new StdioServerTransport();
  await server.connect(transport);
}

main().catch((error: unknown) => {
  console.error(error);
  process.exitCode = 1;
});
