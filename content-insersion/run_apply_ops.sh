#!/usr/bin/env bash
set -euo pipefail

# --------------------------------------------------------------------------------
# APPLY-OPS SCRIPT (Content Insertion)
#
# This script is responsible ONLY for the second stage of the pipeline:
# 1. It ensures the C# application is clean and freshly built.
# 2. It takes three inputs: a bookmarked DOCX, its sidecar JSON, and an ops JSON file.
# 3. It runs the content insertion tool.
# 4. It saves the final transformed DOCX and its log file into a new,
#    timestamped folder in the 'transformed_outputs' directory.
#
# USAGE:
#   ./run_apply_ops.sh <path_to_bookmarked.docx> <path_to.sidecar.json> <path_to_ops_the_test_harness.json>
# --------------------------------------------------------------------------------

# --- Configuration ---
# The C# project directory
APPLYOPS_PROJ="$HOME/reality-ai/content-insersion/apply-ops"
# The final output directory, now located one level up from the C# project
FINAL_OUTPUT_DIR="$HOME/reality-ai/content-insersion/transformed_outputs"

# --- Validate Inputs ---
if [ "$#" -ne 3 ]; then
    echo "❌ Error: Invalid number of arguments."
    echo "Usage: $0 <path_to_bookmarked.docx> <path_to.sidecar.json> <path_to_ops.json>"
    exit 1
fi

BOOKMARKED_DOCX_PATH="$1"
SIDECAR_PATH="$2"
OPS_PATH="$3"

if [ ! -f "$BOOKMARKED_DOCX_PATH" ]; then
    echo "❌ Error: Bookmarked DOCX file not found at '$BOOKMARKED_DOCX_PATH'"
    exit 1
fi
if [ ! -f "$SIDECAR_PATH" ]; then
    echo "❌ Error: Sidecar JSON file not found at '$SIDECAR_PATH'"
    exit 1
fi
if [ ! -f "$OPS_PATH" ]; then
    echo "❌ Error: Ops JSON file not found at '$OPS_PATH'"
    exit 1
fi

echo "==> Starting content insertion process..."

# --- Stage 1: Build the C# Application ---
echo "==> Cleaning and building the 'apply-ops' project..."
cd "$APPLYOPS_PROJ"
dotnet clean > /dev/null
dotnet restore > /dev/null
dotnet build -c Release > /dev/null
echo "    - Build complete."

# --- Stage 2: Prepare Output Paths ---
# Get a clean base name from the input docx, removing "_with_bookmarks"
FILENAME_ONLY=$(basename "$BOOKMARKED_DOCX_PATH")
BASENAME_NO_EXT="${FILENAME_ONLY%_with_bookmarks.docx}"
TIMESTAMP=$(date +"%Y%m%d_%H%M%S")

# Create the versioned output directory
VERSIONED_FINAL_DIR="$FINAL_OUTPUT_DIR/$BASENAME_NO_EXT/$TIMESTAMP"
mkdir -p "$VERSIONED_FINAL_DIR"
echo "==> Preparing output directory: $VERSIONED_FINAL_DIR"

# Define final output paths
FINAL_OUTPUT_DOCX_PATH="$VERSIONED_FINAL_DIR/${BASENAME_NO_EXT}_transformed.docx"
FINAL_LOG_PATH="$VERSIONED_FINAL_DIR/${BASENAME_NO_EXT}.log"

# --- Stage 3: Run the Content Insertion Tool ---
echo "==> Applying operations from '$(basename "$OPS_PATH")'..."
# Note: We use the '--project' flag to ensure it runs without ambiguity
dotnet run --project . -- --input "$BOOKMARKED_DOCX_PATH" \
  --sidecar "$SIDECAR_PATH" \
  --ops "$OPS_PATH" \
  --out-redline "$FINAL_OUTPUT_DOCX_PATH" \
  --log "$FINAL_LOG_PATH"

echo ""
echo "✅✅✅ Process complete! ✅✅✅"
echo "Final transformed document: $FINAL_OUTPUT_DOCX_PATH"
echo "Log file: $FINAL_LOG_PATH"

