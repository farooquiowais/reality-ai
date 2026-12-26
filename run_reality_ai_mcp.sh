#!/usr/bin/env bash
set -euo pipefail

# Simple launcher for the Reality AI MCP server.
SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
SERVER_ENTRY="$SCRIPT_DIR/reality-ai-mcp/dist/index.js"

if [[ ! -f "$SERVER_ENTRY" ]]; then
  echo "MCP server build not found. Run 'npm ci && npm run build' from $SCRIPT_DIR." >&2
  exit 1
fi

exec node "$SERVER_ENTRY"
