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
#!/usr/bin/env bash
set -euo pipefail

# --------------------------------------------------------------------------------
# DOCUMENT CONVERSION & VALIDATION SCRIPT
#
# This script is the FIRST stage of the pipeline. Its only job is to:
# 1. Take a source DOCX file as input.
# 2. Run the C# conversion tool to generate the bookmarked DOCX, MD, sidecar, etc.
# 3. Save these intermediate files into a new, timestamped folder.
# 4. Run a 2-STAGE validation to ensure all files are consistent.
# 5. Save all terminal output to a log file in that folder.
# --------------------------------------------------------------------------------

# --- Configuration ---
SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/.." && pwd)"
CONVERSION_PROJ="$SCRIPT_DIR/docx-md-bookmarks"
OUTPUT_DIR="$SCRIPT_DIR/outputs"
EXAMPLES_DIR="$REPO_ROOT/examples"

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
    local basename_no_spaces="${basename_no_ext// /_}"
    
    # --- Prepare Paths ---
    local timestamp
    timestamp=$(date +"%Y%m%d_%H%M%S")
    local versioned_out_dir="$OUTPUT_DIR/$basename_no_spaces/$timestamp"
    mkdir -p "$versioned_out_dir"
    
    local log_file="$versioned_out_dir/all_validation_logs.txt"

    # Wrap the entire execution in { ... } to pipe to tee
    (
        exec > >(tee "$log_file") 2>&1

        echo "================================================================="
        echo "==> Processing document: $filename_only"
        echo "    - Output will be saved in: $versioned_out_dir"
        echo "    - Log file will be: $log_file"
        
        local out_md="$versioned_out_dir/${basename_no_spaces}.md"
        local out_sidecar="$versioned_out_dir/${basename_no_spaces}.sidecar.json"
        local out_bookmarked_docx="$versioned_out_dir/${basename_no_spaces}_with_bookmarks.docx"
        local out_planned="$versioned_out_dir/${basename_no_spaces}.planned.json"
        local out_actual="$versioned_out_dir/${basename_no_spaces}.actual.json"
        
        local out_planned_context="$versioned_out_dir/${basename_no_spaces}.planned_context.json"
        local out_expected_comments="$versioned_out_dir/${basename_no_spaces}.expected_comments.json"

        # --- Run Conversion ---
        echo "==> Running conversion..."
        dotnet run --project "$CONVERSION_PROJ/docx-md-bookmarks.csproj" -- convert-md "$docx_path" "$out_md" "$out_sidecar" "$out_bookmarked_docx" "$out_planned" "$out_planned_context"

        # --- Run Extraction for Validation ---
        echo "==> Extracting actual bookmarks for validation..."
        dotnet run --project "$CONVERSION_PROJ/docx-md-bookmarks.csproj" -- extract-bookmarks "$out_bookmarked_docx" "$out_actual"

        # --- Run Comment Extraction for Validation ---
        echo "==> Extracting expected comments for validation..."
        dotnet run --project "$CONVERSION_PROJ/docx-md-bookmarks.csproj" -- extract-comments "$docx_path" "$out_expected_comments"


        # --- Run Validation (Stage 1: Bookmarks) ---
        echo "==> Validating file consistency (Stage 1: Bookmarks)..."
        (
            cd "$versioned_out_dir"
            
            if [ ! -f "$out_planned" ] || [ ! -f "$out_actual" ] || [ ! -f "$out_sidecar" ] || [ ! -f "$out_md" ]; then
                echo "❌ VALIDATION FAILED: One or more output files were not created."
                ls -l
                exit 1
            fi

            jq -r '.entries[].id' ./*.planned.json | sort > planned_ids.txt
            jq -r '.entries[].id' ./*.actual.json | sort > actual_ids.txt
            jq -r '.index | keys[]' ./*.sidecar.json | sort > sidecar_ids.txt
            sed -n 's/.*\[\[\([^]]*\)\]\].*/\1/p' "$out_md" | grep '^BMK_' | sort > md_ids.txt

            check_diff() {
                if ! diff -q "$1" "$2" >/dev/null; then
                    echo "❌ VALIDATION FAILED: Mismatch between $1 and $2!"
                    diff -u "$1" "$2"
                    exit 1
                fi
            }

            check_diff planned_ids.txt actual_ids.txt
            check_diff planned_ids.txt sidecar_ids.txt
            check_diff planned_ids.txt md_ids.txt
            
            jq -r '.entries | sort_by(.id) | .[].text' ./*.planned.json > planned_texts.txt
            jq -r '.entries | sort_by(.id) | .[].text' ./*.actual.json > actual_texts.txt
            check_diff planned_texts.txt actual_texts.txt

            rm planned_ids.txt actual_ids.txt sidecar_ids.txt md_ids.txt planned_texts.txt actual_texts.txt
        )
        echo "✅ Validation Stage 1 (Bookmarks) passed!"

        # --- Run Validation (Stage 2: Comments) ---
        echo "==> Validating file consistency (Stage 2: Comments)..."
        (
            cd "$versioned_out_dir"

            if [ ! -f "$out_expected_comments" ] || [ ! -f "$out_planned_context" ]; then
                echo "❌ VALIDATION FAILED: Comment validation files were not created."
                ls -l
                exit 1
            fi

            local expected_count
            expected_count=$(jq 'length' ./*.expected_comments.json)

            # +++ JQ FIX: This is a simpler, more robust query +++
            # It maps each item in the array to the length of its .comments array,
            # then adds those lengths together.
            local actual_count
            actual_count=$(jq '[.[].comments[].comment_id] | unique | length' ./*.planned_context.json)
            # +++ END JQ FIX +++

            echo "    - Expected comments (from docx): $expected_count"
            echo "    - Found comments (from IrBuilder): $actual_count"

            if [ "$expected_count" -ne "$actual_count" ]; then
                echo "❌ VALIDATION FAILED: Comment count mismatch!"
                echo "    - IrBuilder found $actual_count comments, but the document contains $expected_count."
                echo "    - This means the IrBuilder.ReconstructParagraphContext logic is buggy."
                exit 1
            fi
        )
        echo "✅ Validation Stage 2 (Comments) passed!"
        echo "--- Finished Processing: $filename_only ---"
        echo ""

    )
}

# --- Script Entry Point ---
if [ "$#" -gt 0 ]; then
    for doc_path in "$@"; do
        process_document "$doc_path"
    done
else
    echo "==> No input files provided. Auto-discovering .docx files in '$EXAMPLES_DIR'..."
    find "$EXAMPLES_DIR" -type f -name "*.docx" -print0 | while IFS= read -r -d '' doc_file; do
        process_document "$doc_file"
    done
fi

echo "🎉 All processing complete."
