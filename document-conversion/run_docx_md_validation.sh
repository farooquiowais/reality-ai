#!/usr/bin/env bash
set -euo pipefail

# --------------------------------------------------------------------------------
# DOCUMENT CONVERSION & VALIDATION SCRIPT
#
# This script is the FIRST stage of the pipeline. Its only job is to:
# 1. Take a source DOCX file as input.
# 2. Run the C# conversion tool to generate the bookmarked DOCX, MD, sidecar, etc.
# 3. Save these intermediate files into a new, timestamped folder inside the
#    'document-conversion/outputs' directory.
# 4. Run a validation check to ensure all generated files are consistent.
#
# USAGE:
#   ./run_conversion_and_validation.sh <path_to_source.docx>
#   (Or run without arguments to auto-discover all DOCX files)
# --------------------------------------------------------------------------------

# --- Configuration ---
# The C# project for document conversion
CONVERSION_PROJ="$HOME/reality-ai/document-conversion/docx-md-bookmarks"
# The directory where all timestamped conversion outputs will be stored
OUTPUT_DIR="$HOME/reality-ai/document-conversion/outputs"

# --- Main Processing Function ---
process_document() {
    local docx_path="$1"
    
    if [ ! -f "$docx_path" ]; then
        echo "⚠️ Warning: Source file not found: '$docx_path'. Skipping."
        return
    fi
    
    local filename_only
    filename_only=$(basename "$docx_path")
    local basename_no_ext="${filename_only%.docx}"
    # Replace spaces with underscores for safer filenames
    local basename_no_spaces="${basename_no_ext// /_}"
    
    echo "================================================================="
    echo "==> Processing document: $filename_only"
    
    # --- Prepare Paths ---
    local timestamp
    timestamp=$(date +"%Y%m%d_%H%M%S")
    # Create the final, versioned output directory for this run
    local versioned_out_dir="$OUTPUT_DIR/$basename_no_spaces/$timestamp"
    mkdir -p "$versioned_out_dir"
    
    echo "    - Output will be saved in: $versioned_out_dir"
    
    # Define the full paths for all the output files
    local out_md="$versioned_out_dir/${basename_no_spaces}.md"
    local out_sidecar="$versioned_out_dir/${basename_no_spaces}.sidecar.json"
    local out_bookmarked_docx="$versioned_out_dir/${basename_no_spaces}_with_bookmarks.docx"
    local out_planned="$versioned_out_dir/${basename_no_spaces}.planned.json"
    local out_actual="$versioned_out_dir/${basename_no_spaces}.actual.json"

    # --- Run Conversion ---
    echo "==> Running conversion..."
    (
        cd "$CONVERSION_PROJ"
        dotnet run --project . -- convert-md "$docx_path" "$out_md" "$out_sidecar" "$out_bookmarked_docx" "$out_planned"
    )

    # --- Run Extraction for Validation ---
    echo "==> Extracting actual bookmarks for validation..."
    (
        cd "$CONVERSION_PROJ"
        dotnet run --project . -- extract-bookmarks "$out_bookmarked_docx" "$out_actual"
    )

    # --- Run Validation ---
    echo "==> Validating file consistency..."
    (
        # Create temporary files for comparison
        cd "$versioned_out_dir"
        jq -r '.Entries[].Id' ./*.planned.json | sort > planned_ids.txt
        jq -r '.Entries[].Id' ./*.actual.json | sort > actual_ids.txt
        jq -r '.Index | keys[]' ./*.sidecar.json | sort > sidecar_ids.txt
        grep -oP '\[\[\K[^]]+' ./*.md | grep '^BMK_' | sort > md_ids.txt

        # Define a helper for clear error messages
        check_diff() {
            if ! diff -q "$1" "$2" >/dev/null; then
                echo "❌ VALIDATION FAILED: Mismatch between $1 and $2!"
                diff --color=always "$1" "$2"
                exit 1
            fi
        }

        check_diff planned_ids.txt actual_ids.txt
        check_diff planned_ids.txt sidecar_ids.txt
        check_diff planned_ids.txt md_ids.txt
        
        # Also validate text content between planned and actual
        jq -r '.Entries | sort_by(.Id) | .[].Text' ./*.planned.json > planned_texts.txt
        jq -r '.Entries | sort_by(.Id) | .[].Text' ./*.actual.json > actual_texts.txt
        check_diff planned_texts.txt actual_texts.txt

        rm *.txt # Clean up temp files
    )
    
    echo "✅ Validation passed! All bookmarks and content match across all generated files."
    echo "--- Finished Processing: $filename_only ---"
    echo ""
}

# --- Script Entry Point ---
# Check if arguments are provided. If so, process them.
if [ "$#" -gt 0 ]; then
    for doc_path in "$@"; do
        process_document "$doc_path"
    done
# If no arguments, find all .docx files in the source directory.
else
    echo "==> No input files provided. Auto-discovering .docx files in '$HOME/reality-ai/fictional_Docs'..."
    find "$HOME/reality-ai/fictional_Docs" -type f -name "*.docx" -print0 | while IFS= read -r -d $'\0' doc_file; do
        process_document "$doc_file"
    done
fi

echo "🎉 All processing complete."

