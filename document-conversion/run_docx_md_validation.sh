#!/usr/bin/env bash
set -euo pipefail

# --------------------------------------------------------------------------------
# MASTER SCRIPT for the full DOCX processing pipeline.
#
# This script automates the entire workflow for a set of documents based on the
# new project structure. It finds any document in `fictional_Docs`, processes it,
# and places the final output in a clean `final_outputs` directory.
# --------------------------------------------------------------------------------

echo "==> Starting full document processing pipeline..."

# --- Configuration (Updated for New Directory Structure) ---
BASE_DIR="$HOME/reality-ai"
DOCS_DIR="$BASE_DIR/fictional_Docs"
HARNESS_DIR="$BASE_DIR/test-harness"
# New, cleaner location for the final transformed files.
OUTPUT_DIR="$BASE_DIR/final_outputs"
# Updated path to the document conversion tool.
CONVERTER_PROJ="$BASE_DIR/document-conversion/docx-md-bookmarks"
# Updated path to the operation applying tool.
APPLYOPS_PROJ="$BASE_DIR/content-insersion/apply-ops"

# Create the main output directory if it doesn't exist.
mkdir -p "$OUTPUT_DIR"

# --- Main Processing Function ---
# This function handles the entire pipeline for a single document.
process_document() {
    local DOC_NAME="$1"
    local ORIGINAL_DOCX_FILENAME="$2"
    local HARNESS_FILENAME="$3"

    echo ""
    echo "-----------------------------------------------------"
    echo "--- Processing Document: $DOC_NAME"
    echo "-----------------------------------------------------"

    # --- Setup Paths and Directories ---
    local TIMESTAMP=$(date +"%Y%m%d_%H%M%S")
    local VERSIONED_OUTPUT_DIR="$DOCS_DIR/$DOC_NAME/$TIMESTAMP"
    mkdir -p "$VERSIONED_OUTPUT_DIR"

    local CLEANED_DOCX_FILENAME=$(echo "$ORIGINAL_DOCX_FILENAME" | tr -d '[:space:]')
    local SOURCE_DOCX_PATH="$DOCS_DIR/$DOC_NAME/$ORIGINAL_DOCX_FILENAME"
    local CLEANED_DOCX_PATH="$VERSIONED_OUTPUT_DIR/$CLEANED_DOCX_FILENAME"

    echo "==> Preparing files..."
    echo "    - Creating versioned directory: $VERSIONED_OUTPUT_DIR"
    cp "$SOURCE_DOCX_PATH" "$CLEANED_DOCX_PATH"
    echo "    - Copied and cleaned DOCX to: $CLEANED_DOCX_PATH"

    # Define paths for all generated files
    local MD_PATH="$VERSIONED_OUTPUT_DIR/${DOC_NAME}.md"
    local SIDECAR_PATH="$VERSIONED_OUTPUT_DIR/${DOC_NAME}.sidecar.json"
    local BOOKMARKED_DOCX_PATH="$VERSIONED_OUTPUT_DIR/${DOC_NAME}_with_bookmarks.docx"
    local PLANNED_PATH="$VERSIONED_OUTPUT_DIR/${DOC_NAME}.planned.json"
    local ACTUAL_PATH="$VERSIONED_OUTPUT_DIR/${DOC_NAME}.actual.json"
    local HARNESS_PATH="$HARNESS_DIR/$HARNESS_FILENAME"
    local FINAL_OUTPUT_DOCX_PATH="$OUTPUT_DIR/$DOC_NAME/${DOC_NAME}_transformed_${TIMESTAMP}.docx"
    local FINAL_LOG_PATH="$OUTPUT_DIR/$DOC_NAME/${DOC_NAME}_transformed_${TIMESTAMP}.log"
    mkdir -p "$(dirname "$FINAL_OUTPUT_DOCX_PATH")"

    # --- Stage 1: Convert and Validate ---
    echo "==> Running conversion and validation tool from $CONVERTER_PROJ..."
    cd "$CONVERTER_PROJ"
    dotnet run -- convert-md "$CLEANED_DOCX_PATH" "$MD_PATH" "$SIDECAR_PATH" "$BOOKMARKED_DOCX_PATH" "$PLANNED_PATH"
    dotnet run -- extract-bookmarks "$BOOKMARKED_DOCX_PATH" "$ACTUAL_PATH"

    # Perform validation
    echo "==> Validating generated files..."
    jq -r '.Entries[].Id' "$PLANNED_PATH" | sort > /tmp/planned_ids.txt
    jq -r '.Entries[].Id' "$ACTUAL_PATH"  | sort > /tmp/actual_ids.txt
    jq -r '.Index | keys[]' "$SIDECAR_PATH" | sort > /tmp/sidecar_ids.txt
    grep -oP '\[\[\K[^]]+' "$MD_PATH" | grep '^BMK_' | sort > /tmp/md_ids.txt

    if ! diff -q /tmp/planned_ids.txt /tmp/actual_ids.txt; then
        echo "❌ VALIDATION FAILED: Mismatch between planned and actual bookmarks in DOCX!"
        exit 1
    fi
     if ! diff -q /tmp/planned_ids.txt /tmp/sidecar_ids.txt; then
        echo "❌ VALIDATION FAILED: Mismatch between planned and sidecar bookmarks!"
        exit 1
    fi
    if ! diff -q /tmp/planned_ids.txt /tmp/md_ids.txt; then
        echo "❌ VALIDATION FAILED: Mismatch between planned and markdown bookmarks!"
        exit 1
    fi
    echo "    - ✅ Validation Passed: All generated files are in sync."

    # --- Stage 2: Apply Operations ---
    echo "==> Running apply-ops tool from $APPLYOPS_PROJ..."
    cd "$APPLYOPS_PROJ"
    dotnet run -- --input "$BOOKMARKED_DOCX_PATH" \
      --sidecar "$SIDECAR_PATH" \
      --ops "$HARNESS_PATH" \
      --out-redline "$FINAL_OUTPUT_DOCX_PATH" \
      --log "$FINAL_LOG_PATH"

    echo "--- Finished Processing: $DOC_NAME ---"
}

# --- Execute the pipeline for all documents ---
for DOC_DIR in "$DOCS_DIR"/*/; do
    DOC_NAME=$(basename "$DOC_DIR")
    ORIGINAL_DOCX=$(find "$DOC_DIR" -maxdepth 1 -type f -name "*.docx" ! -name "*_with_bookmarks.docx" | head -n 1)

    if [ -z "$ORIGINAL_DOCX" ]; then
        echo "⚠️  Warning: No source .docx found in $DOC_DIR. Skipping."
        continue
    fi
    
    ORIGINAL_DOCX_FILENAME=$(basename "$ORIGINAL_DOCX")
    HARNESS_FILENAME="$(echo "$DOC_NAME" | tr '[:lower:]' '[:upper:]').json"
    
    if [ ! -f "$HARNESS_DIR/$HARNESS_FILENAME" ]; then
        HARNESS_FILENAME_ALT="$(echo "$HARNESS_FILENAME" | cut -d'_' -f1)_*.json"
        HARNESS_MATCH=$(find "$HARNESS_DIR" -maxdepth 1 -type f -name "$HARNESS_FILENAME_ALT" | head -n 1)
        if [ -n "$HARNESS_MATCH" ]; then
           HARNESS_FILENAME=$(basename "$HARNESS_MATCH")
           echo "    - Info: Found harness file using partial match: $HARNESS_FILENAME"
        else
           echo "⚠️  Warning: Harness file '$HARNESS_FILENAME' not found in $HARNESS_DIR. Skipping."
           continue
        fi
    fi

    process_document "$DOC_NAME" "$ORIGINAL_DOCX_FILENAME" "$HARNESS_FILENAME"
done

echo ""
echo "✅ All documents processed successfully!"