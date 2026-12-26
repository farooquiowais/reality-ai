#!/usr/bin/env bash
set -euo pipefail

# Backward-compatible alias for the checked-in conversion and validation tool.
# Requires Bash, the .NET 8 SDK, and jq; on Windows use Git Bash or WSL.
SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
exec "$SCRIPT_DIR/run_docx_md_validation.sh" "$@"
