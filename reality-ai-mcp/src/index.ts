#!/usr/bin/env node
import { Server } from "@modelcontextprotocol/sdk/server/index.js";
import { StdioServerTransport } from "@modelcontextprotocol/sdk/server/stdio.js";
import { CallToolRequestSchema, ListToolsRequestSchema, ErrorCode, McpError } from "@modelcontextprotocol/sdk/types.js";
import { z } from "zod";
import { execFile } from "child_process";
import { promisify } from "util";
import * as fs from "fs/promises";
import * as path from "path";
import * as os from "os";
import * as process from "process";

const execFileAsync = promisify(execFile);

// Reality AI repo root is baked in for reliability in this environment.
const REALITY_AI_ROOT = "/root/reality-ai";
const CONVERSION_PROJECT_PATH = path.join(REALITY_AI_ROOT, "document-conversion/docx-md-bookmarks");
const APPLY_OPS_PROJECT_PATH = path.join(REALITY_AI_ROOT, "content-insersion/apply-ops");

async function ensureDirectoryExists(dirPath: string) {
  try {
    await fs.access(dirPath);
  } catch {
    await fs.mkdir(dirPath, { recursive: true });
  }
}

const server = new Server(
  { name: "reality-ai-mcp", version: "1.0.0" },
  { capabilities: { tools: {} } }
);

// Tool list exposed to Claude
server.setRequestHandler(ListToolsRequestSchema, async () => {
  return {
    tools: [
      {
        name: "read_docx_for_analysis",
        description: "Converts a DOCX file to Markdown. Returns artifact paths needed for editing.",
        inputSchema: {
          type: "object",
          properties: {
            filePath: {
              type: "string",
              description: "Absolute path to a .docx file"
            }
          },
          required: ["filePath"]
        }
      },
      {
        name: "apply_edits_to_docx",
        description: "Applies edits to the DOCX using the artifacts from analysis.",
        inputSchema: {
          type: "object",
          properties: {
            operations: {
              type: "array",
              items: { type: "object" }
            },
            bookmarked_docx_path: { type: "string" },
            sidecar_path: { type: "string" }
          },
          required: ["operations", "bookmarked_docx_path", "sidecar_path"]
        }
      }
    ]
  };
});

// Main tool handler
server.setRequestHandler(CallToolRequestSchema, async (request) => {
  const { name, arguments: args } = request.params;

  // 1) Read DOCX, convert to Markdown, return artifacts
  if (name === "read_docx_for_analysis") {
    const { filePath } = z.object({ filePath: z.string() }).parse(args);

    try {
      await fs.access(filePath);
    } catch {
      throw new McpError(
        ErrorCode.InvalidParams,
        `Input file not found: ${filePath}`
      );
    }

    const filename = path.basename(filePath, path.extname(filePath));

    // Use a timestamped subfolder under /tmp to avoid collisions
    const outputDir = path.join(
      os.tmpdir(),
      "reality-ai-mcp",
      filename,
      new Date().toISOString().replace(/[:.]/g, "-")
    );
    await ensureDirectoryExists(outputDir);

    const outMd          = path.join(outputDir, `${filename}.md`);
    const outSidecar     = path.join(outputDir, `${filename}.sidecar.json`);
    const outBookmarked  = path.join(outputDir, `${filename}_with_bookmarks.docx`);
    const outPlanned     = path.join(outputDir, `${filename}.planned.json`);
    const outContext     = path.join(outputDir, `${filename}.planned_context.json`);

    try {
      await execFileAsync("dotnet", [
        "run",
        "--project", CONVERSION_PROJECT_PATH,
        "--",
        "convert-md",
        filePath,
        outMd,
        outSidecar,
        outBookmarked,
        outPlanned,
        outContext
      ]);
    } catch (e: any) {
      throw new McpError(
        ErrorCode.InternalError,
        `Conversion failed: ${e.stdout || ""} ${e.stderr || ""}`
      );
    }

    const markdownContent = await fs.readFile(outMd, "utf-8");

    return {
      content: [
        {
          type: "text",
          text: JSON.stringify(
            {
              markdown_content: markdownContent,
              artifacts: {
                sidecar_path: outSidecar,
                bookmarked_docx_path: outBookmarked
              }
            },
            null,
            2
          )
        }
      ]
    };
  }

  // 2) Apply JSON operations to the bookmarked DOCX
  if (name === "apply_edits_to_docx") {
    const { operations, bookmarked_docx_path, sidecar_path } = z.object({
      operations: z.array(z.any()),
      bookmarked_docx_path: z.string(),
      sidecar_path: z.string()
    }).parse(args);

    const inputDir = path.dirname(bookmarked_docx_path);
    const outputDir = path.join(
      inputDir,
      "transformed",
      new Date().toISOString().replace(/[:.]/g, "-")
    );
    await ensureDirectoryExists(outputDir);

    const opsFilePath   = path.join(outputDir, "ops.json");
    const finalDocxPath = path.join(outputDir, "transformed.docx");
    const logPath       = path.join(outputDir, "run.log");

    await fs.writeFile(
      opsFilePath,
      JSON.stringify({ meta: { author: "Claude" }, ops: operations }, null, 2)
    );

    try {
      await execFileAsync("dotnet", [
        "run",
        "--project", APPLY_OPS_PROJECT_PATH,
        "--",
        "--input",    bookmarked_docx_path,
        "--sidecar",  sidecar_path,
        "--ops",      opsFilePath,
        "--out-redline", finalDocxPath,
        "--log",      logPath
      ]);
    } catch (e: any) {
      throw new McpError(
        ErrorCode.InternalError,
        `Apply Ops failed: ${e.stdout || ""} ${e.stderr || ""}`
      );
    }

    return {
      content: [
        {
          type: "text",
          text: JSON.stringify(
            {
              status: "success",
              final_docx_path: finalDocxPath
            },
            null,
            2
          )
        }
      ]
    };
  }

  // Unknown tool name
  throw new McpError(
    ErrorCode.MethodNotFound,
    `Unknown tool: ${name}`
  );
});

// Standard STDIO entrypoint for MCP
async function main() {
  const transport = new StdioServerTransport();
  await server.connect(transport);
}

main().catch((error) => {
  console.error(error);
  process.exit(1);
});
