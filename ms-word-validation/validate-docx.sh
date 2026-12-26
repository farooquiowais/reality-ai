#!/bin/bash

# -------------------------------------------------------------
#  Ultimate DOCX Validator v3.8 (Fixed C# Compile Errors)
#  Fixes:
#    - C#: Added 'using DocumentFormat.OpenXml;' (Fixes CS0103)
#    - C#: Fixed 'e.Part?.Uri?.ToString()' (Fixes CS0019)
#    - Build: Retains fixes for MSB1011 (clean scaffold)
#
#  Requirements: unzip, xmllint, dotnet-sdk (6+)
# -------------------------------------------------------------

set -euo pipefail  # Strict mode for better error handling

RED="\033[1;31m"
GREEN="\033[1;32m"
YELLOW="\033[1;33m"
BLUE="\033[1;34m"
NC="\033[0m" # No Color

# ---------- Usage and basic checks ----------
if [ -z "${1:-}" ];
then
  echo -e "${RED}Usage: $0 <file.docx> | <folder/> [batch mode]${NC}"
  echo -e "${YELLOW}Batch mode: Validates all .docx in the folder.${NC}"
  exit 1
fi

INPUT="$1"
BATCH_MODE=false
if [ -d "$INPUT" ];
then
  BATCH_MODE=true
  echo -e "${YELLOW}[*] Batch mode: Scanning $INPUT for .docx files...${NC}"
fi

REQUIRED_CMDS=("unzip" "xmllint" "dotnet")
for cmd in "${REQUIRED_CMDS[@]}";
do
  if ! command -v "$cmd" >/dev/null 2>&1; then
    echo -e "${RED}[!] Required command '$cmd' not found in PATH.${NC}"
    exit 1
  fi
done

# Check .NET version (6+ required for modern OpenXML)
DOTNET_VER=$(dotnet --version 2>/dev/null | cut -d. -f1)
if [ -z "$DOTNET_VER" ] || [ "$DOTNET_VER" -lt 6 ]; then
  echo -e "${RED}[!] .NET SDK 6+ required for OpenXML validation. Install from https://dotnet.microsoft.com/download${NC}"
  exit 1
fi
echo -e "${GREEN}[OK] .NET SDK detected: $(dotnet --version)${NC}"

# ---------- Prepare workspace (absolute path) ----------
TS=$(date +%s)
WORKDIR="$(pwd)/docx_validation_$TS"

mkdir -p "$WORKDIR"

echo "[LOG] Batch Validation Log v3.8" > "$WORKDIR/batch.log"
echo "[LOG] Timestamp: $(date)" >> "$WORKDIR/batch.log"
echo "[LOG] .NET Version: $(dotnet --version)" >> "$WORKDIR/batch.log"
echo "" >> "$WORKDIR/batch.log"

INDEX_HTML="$WORKDIR/index.html"  # For batch mode

# ---------- Helper: HTML diff generator ----------
generate_html_diff() {
  local diff_file="$1"
  local html_file="$2"
  local title="$3"

  {
    echo "<!DOCTYPE html>"
    echo "<html><head><meta charset=\"utf-8\"/>"
    echo "<title>${title}</title>"
    cat <<'CSS'
<style>
body { background: #0a0a0a; color: #e0e0e0; font-family: 'Courier New', monospace; line-height: 1.4; padding: 20px; }
h2 { color: #ffffff; border-bottom: 1px solid #333; }
.diff { white-space: pre; font-size: 12px; }
.meta { color: #888; }
.hunk { color: #4a90e2; background: #1a1a1a; padding: 2px 4px; border-radius: 3px; }
.add { color: #27ae60; }
.del { color: #e74c3c; }
.unchanged { color: #95a5a6; }
</style>
CSS
    echo "</head><body>"
    echo "<h2>${title}</h2>"
    echo "<div class=\"diff\">"
    while IFS= read -r line;
    do
      esc=$(printf '%s\n' "$line" | sed 's/&/\&amp;/g; s/</\&lt;/g; s/>/\&gt;/g; s/"/\&quot;/g; s/'\''/\&apos;/g')
      case "$line" in
        '+++ '* | '--- '*) echo "<span class=\"meta\">$esc</span><br>" ;;
        '@@'*) echo "<span class=\"hunk\">$esc</span><br>" ;;
        +*) echo "<span class=\"add\">$esc</span><br>" ;;
        -*) echo "<span class=\"del\">$esc</span><br>" ;;
        *) echo "<span class=\"unchanged\">$esc</span><br>" ;;
      esac
    done < "$diff_file"
    echo "</div></body></html>"
  } > "$html_file"
}

# ---------- Helper: Check required DOCX structure ----------
check_structure() {
  local extract_dir="$1"
  local log_file="$2"
  local errors=0

  required_files=(
    "[Content_Types].xml"
    "_rels/.rels"
    "word/document.xml"
  )

  for file in "${required_files[@]}"; do
    if [ ! -f "$extract_dir/$file" ]; then
      echo "[STRUCTURE ERROR] Missing required file: $file" >> "$log_file"
      ((errors++))
    fi
  done

  if [ $errors -gt 0 ];
  then
    echo -e "${RED}[!] Structure errors: $errors missing files.${NC}"
  else
    echo -e "${GREEN}[OK] DOCX structure: All required files present.${NC}"
  fi

  echo "[STRUCTURE] Errors: $errors" >> "$log_file"
  return $errors
}

# ---------- Single file processor ----------
process_single_file() {
  local docx="$1"
  local subdir="$2"

  local EXTRACT_DIR="$subdir/docx"
  local DIFF_DIR="$subdir/diffs"
  local LOGFILE="$subdir/validation.log"
  local REPORT_HTML="$subdir/report.html"

  mkdir -p "$EXTRACT_DIR" "$DIFF_DIR"

  echo "[LOG] File: $docx" > "$LOGFILE"

  # Step 1: Extract
  echo -e "${YELLOW}[*] Extracting $(basename "$docx")...${NC}"
  if ! unzip -qq "$docx" -d "$EXTRACT_DIR"; then
    echo -e "${RED}[!] Failed to unzip - corrupted ZIP?${NC}"
    echo "[ERROR] Unzip failed" >> "$LOGFILE"
    return 2
  fi
  echo "[OK] Unzip complete" >> "$LOGFILE"

  # Step 1.5: Structure check
  check_structure "$EXTRACT_DIR" "$LOGFILE"
  local struct_errors=$?

  # Step 2: XML validation + diffs
  echo -e "${YELLOW}[*] XML well-formedness checks...${NC}"
  local XML_ERRORS=0
  local -a XML_ERROR_FILES=()

  while IFS= read -r xml_file;
  do
    [ -z "$xml_file" ] && continue
    if ! xmllint --noout "$xml_file" >> "$LOGFILE" 2>&1; then
      echo -e "${RED}[XML ERROR] $(basename "$xml_file")${NC}"
      echo "[XML ERROR] $xml_file" >> "$LOGFILE"
      ((XML_ERRORS++))
      XML_ERROR_FILES+=("$xml_file")

      # Recover and diff
      local base=$(basename "$xml_file")
      local recovered="$DIFF_DIR/${base}.recovered.xml"
      local difftxt="$DIFF_DIR/diff_${base}.txt"
      local diffhtml="$DIFF_DIR/diff_${base}.html"
      xmllint --recover --format "$xml_file" > "$recovered" 2>>"$LOGFILE"
      diff -u -L "Original" -L "Recovered" "$xml_file" "$recovered" > "$difftxt" 2>/dev/null || true
      if [ -s "$difftxt" ];
      then
        generate_html_diff "$difftxt" "$diffhtml" "Diff: $base (Original vs Recovered)"
      fi
    fi
  done < <(find "$EXTRACT_DIR" -type f \( -name "*.xml" -o -name "*.rels" \) 2>/dev/null)

  echo "XML ERRORS : $XML_ERRORS" >> "$LOGFILE"

  # Step 3: OpenXML Validator (robust check)
  echo -e "${YELLOW}[*] OpenXML schema validation (Office2021)...${NC}"

  local VALIDATOR_ROOT="${REALITY_AI_VALIDATOR_ROOT:-$HOME/.docx_openxml_validator_v3}"
  local VALIDATOR_LOGS="$VALIDATOR_ROOT/logs"
  mkdir -p "$VALIDATOR_LOGS"

  local bin_dir="$VALIDATOR_ROOT/bin/Release"
  local VALIDATOR_DLL=""
  if [ -d "$bin_dir" ];
  then
    VALIDATOR_DLL=$(find "$bin_dir" -name "OpenXmlValidatorRunner.dll" 2>/dev/null | head -n1)
  fi

  local needs_build=true
  if [ -n "$VALIDATOR_DLL" ] && [ -f "$VALIDATOR_DLL" ];
  then
    needs_build=false
    echo "[LOG] Using existing OpenXML validator: $VALIDATOR_DLL" >> "$LOGFILE"
  fi

  if [ "$needs_build" = true ];
  then
    echo -e "${YELLOW}[*] Building/Rebuilding OpenXML Validator...${NC}"
    # Clean partial build (expanded for MSB1011)
    rm -rf "$VALIDATOR_ROOT/bin" "$VALIDATOR_ROOT/obj" 2>/dev/null || true
    pushd "$VALIDATOR_ROOT" > /dev/null
    # Clean project files to avoid multiples
    rm -f *.csproj *.sln Program.cs 2>/dev/null || true
    dotnet new console --force > /dev/null 2>&1

    # --- THIS IS THE FIXED C# CODE (v3.8) ---
    cat > Program.cs << 'EOF'
using System;
using System.Linq;
using DocumentFormat.OpenXml; // <--- FIX for CS0103
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Validation;
using DocumentFormat.OpenXml.Wordprocessing;

class Program
{
    static int Main(string[] args)
    {
        if (args.Length == 0)
        {
            Console.Error.WriteLine("Usage: dotnet OpenXmlValidatorRunner.dll <file.docx>");
            return 1;
        }

        string path = args[0];
        var validator = new OpenXmlValidator(FileFormatVersions.Office2021) { MaxNumberOfErrors = 0 };

        using (var doc = WordprocessingDocument.Open(path, false))
        {
            var errors = validator.Validate(doc).ToList();
            if (!errors.Any())
            {
                Console.WriteLine("No OpenXML schema errors detected.");
                return 0;
            }

            Console.WriteLine("=== OpenXML Validation Errors ===");
            int count = 0;
            foreach (var e in errors)
            {
                count++;
                Console.WriteLine($"[OpenXML ERROR #{count}]");
                Console.WriteLine(" Description : " + e.Description);
                Console.WriteLine(" ErrorType   : " + e.ErrorType);
                Console.WriteLine(" Part        : " + (e.Part?.Uri?.ToString() ?? "N/A")); // <--- FIX for CS0019
                Console.WriteLine(" Path        : " + (e.Path?.XPath ?? "N/A"));
                if (e.Node != null)
                {
                    string nodeXml = e.Node.OuterXml;
                    Console.WriteLine(" Node        : " + nodeXml.Substring(0, Math.Min(200, nodeXml.Length)) + (nodeXml.Length > 200 ? "..." : ""));
                }
                Console.WriteLine(" HINT        : " + GetHint(e));
                Console.WriteLine("--------------------------------------------------");
            }

            return 2;
        }
    }

    static string GetHint(ValidationErrorInfo e)
    {
        var desc = e.Description ?? string.Empty;
        var path = e.Path?.XPath ?? string.Empty;
        var part = e.Part?.Uri?.ToString() ?? string.Empty;
        var etype = e.ErrorType.ToString();

        if (desc.Contains("commentRangeStart") || desc.Contains("commentRangeEnd") || part.Contains("comments.xml"))
        {
            return "Comments mismatch: Ensure every w:commentRangeStart has a matching w:commentRangeEnd with same w:id. Verify w:comment entries in word/comments.xml. Fix: Remove unpaired comments.";
        }

        if (desc.Contains("bookmarkStart") || desc.Contains("bookmarkEnd"))
        {
            return "Bookmarks invalid: Each w:bookmarkStart needs a w:bookmarkEnd with matching w:id. No overlapping/crossing. Fix: Use Word UI to manage bookmarks.";
        }

        if (desc.Contains("w:ins") || desc.Contains("w:del") || desc.Contains("tracked changes"))
        {
            return "Tracked changes issue: w:ins/w:del must contain inline (w:r/w:t), not blocks. Fix: Accept/reject changes in Word or simplify XML.";
        }

        if (desc.Contains("unexpected child element") || desc.Contains("is not expected") || desc.Contains("cannot be a child of") || etype.Contains("MarkupCompatibility"))
        {
            return "Nesting/order invalid (e.g., Text outside Run, Paragraph outside TableCell). Fix: Compare with clean Word DOCX XML. Ensure Run > Text, TableRow > TableCell > Paragraph.";
        }

        if (desc.Contains("attribute") && (desc.Contains("is missing") || desc.Contains("invalid value")))
        {
            return "Missing/invalid attribute (e.g., w:id, r:font). Fix: Add per OpenXML schema (e.g., w:bookmarkStart w:id='1'). See https://learn.microsoft.com/en-us/dotnet/api/documentformat.openxml.";
        }

        if (part.EndsWith("/document.xml") && (desc.Contains("text") || desc.Contains("content") || desc.Contains("w:t")))
        {
            return "Paragraph/Run structure: w:t inside w:r only. Escape & < > in text. Fix: Use xmllint --recover or edit in Word.";
        }

        if (desc.Contains("invalid characters") || desc.Contains("XML syntax"))
        {
            return "Unescaped chars (&, <, >) or malformed tags. Fix: Run xmllint --recover; edit XML to escape properly.";
        }

        if (desc.Contains("namespace") || desc.Contains("xmlns"))
        {
            return "Namespace mismatch. Fix: Ensure w: xmlns='http://schemas.openxmlformats.org/wordprocessingml/2006/main' in document.xml.";
        }

        return "General schema violation. Open part in editor, compare with valid DOCX (unzip clean file). Reference: https://learn.microsoft.com/en-us/office/open-xml/word/how-to-validate-a-word-processing-document";
    }
}
EOF
    # --- END OF C# CODE ---

    # Project file (overwrites default)
    cat > OpenXmlValidatorRunner.csproj << EOF
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net8.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="DocumentFormat.OpenXml" Version="2.20.0" />
  </ItemGroup>
</Project>
EOF

    # Use absolute paths for logs; explicit project file for restore
    local restore_log="$VALIDATOR_LOGS/dotnet_restore.log"
    local build_log="$VALIDATOR_LOGS/dotnet_build.log"
    
    if ! dotnet restore OpenXmlValidatorRunner.csproj > "$restore_log" 2>&1; then
      echo -e "${RED}[!] NuGet restore failed. Check $restore_log${NC}"
      popd > /dev/null
      return 1
    fi
    
    if ! dotnet build -c Release OpenXmlValidatorRunner.csproj > "$build_log" 2>&1; then
      echo -e "${RED}[!] Build failed. Check $build_log${NC}"
      popd > /dev/null
      return 1
    fi
    popd > /dev/null

    # Re-check DLL after build
    VALIDATOR_DLL=$(find "$bin_dir" -name "OpenXmlValidatorRunner.dll" 2>/dev/null | head -n1)
    if [ -n "$VALIDATOR_DLL" ] && [ -f "$VALIDATOR_DLL" ];
    then
      echo "[LOG] OpenXML validator built successfully: $VALIDATOR_DLL" >> "$LOGFILE"
    else
      echo -e "${RED}[!] Build succeeded but DLL missing. Check logs.${NC}"
      VALIDATOR_DLL=""
    fi
  fi

  local OPENXML_ERRORS=0
  if [ -n "$VALIDATOR_DLL" ] && [ -f "$VALIDATOR_DLL" ];
  then
    dotnet "$VALIDATOR_DLL" "$docx" | tee -a "$LOGFILE"
    local VALIDATOR_EXIT=${PIPESTATUS[0]}
    if [ $VALIDATOR_EXIT -ne 0 ];
    then
      OPENXML_ERRORS=$(grep -c '\[OpenXML ERROR' "$LOGFILE" || echo 0)
    fi
  else
    echo -e "${YELLOW}[!] Validator unavailable. Skipping schema check.${NC}"
    echo "[WARN] OpenXML validation skipped" >> "$LOGFILE"
    OPENXML_ERRORS=-1
  fi

  echo "OPENXML ERRORS : $OPENXML_ERRORS" >> "$LOGFILE"

  # Step 4: HTML Report
  echo -e "${YELLOW}[*] Generating report...${NC}"
  generate_report "$docx" "$subdir" "$struct_errors" "$XML_ERRORS" "$OPENXML_ERRORS" "${XML_ERROR_FILES[@]}"

  # Step 5: Summary
  echo "" >> "$LOGFILE"
  echo "[SUMMARY]" >> "$LOGFILE"
  echo "STRUCTURE ERRORS: $struct_errors" >> "$LOGFILE"
  echo "XML ERRORS      : $XML_ERRORS" >> "$LOGFILE"
  echo "OPENXML ERRORS  : $OPENXML_ERRORS" >> "$LOGFILE"

  local total_errors=$((struct_errors + XML_ERRORS + (OPENXML_ERRORS >= 0 ? OPENXML_ERRORS : 0)))
  if [ $total_errors -eq 0 ];
  then
    echo -e "${GREEN}✔✔✔ Validation PASS! DOCX is valid.${NC}"
  else
    echo -e "${RED}✘ Validation FAIL: $total_errors issues.${NC}"
  fi
  echo -e "${GREEN}Report:${NC} $REPORT_HTML"
  return 0  # Success for batch
}

# ---------- Generate HTML Report ----------
generate_report() {
  local docx="$1"
  local subdir="$2"
  local struct_errors="$3"
  local XML_ERRORS="$4"
  local OPENXML_ERRORS="$5"
  shift 5
  local -a XML_ERROR_FILES=("$@")
  local LOGFILE="$subdir/validation.log"
  local REPORT_HTML="$subdir/report.html"
  local EXTRACT_DIR="$subdir/docx"
  local DIFF_DIR="$subdir/diffs"

  {
    echo "<!DOCTYPE html>"
    echo "<html><head><meta charset=\"utf-8\"/>"
    echo "<title>DOCX Validation Report v3.8</title>"
    cat <<'CSS'
<style>
body { font-family: system-ui, sans-serif; background: #0b0b0b; color: #e0e0e0; margin: 0; padding: 24px; line-height: 1.5; }
h1, h2 { color: #ffffff; }
.badge-ok { background: #22c55e33; color: #22c55e; padding: 4px 12px; border-radius: 20px; font-weight: bold; }
.badge-fail { background: #ef444433; color: #ef4444; padding: 4px 12px; border-radius: 20px; font-weight: bold; }
section { margin-bottom: 32px; padding: 20px; background: #1a1a1a; border-radius: 12px; border-left: 4px solid #4a90e2; }
pre { background: #0d1117; padding: 16px; border-radius: 8px; overflow-x: auto; font-size: 13px; border: 1px solid #30363d; }
code { font-family: 'SF Mono', monospace; background: #161b22; padding: 2px 4px; border-radius: 4px; }
a { color: #58a6ff; text-decoration: none; }
a:hover { text-decoration: underline; }
ul { padding-left: 20px; }
.small { font-size: 14px; color: #8b949e; }
</style>
CSS
    echo "</head><body>"

    echo "<h1>DOCX Validation Report</h1>"
    echo "<p class=\"small\">File: <code>$(basename "$docx")</code> | Generated: $(date) | v3.8 (OpenXML 2.20.0)</p>"

    # Summary
    echo "<section>"
    echo "<h2>Summary</h2>"
    local pass=true
    [ "$struct_errors" -gt 0 ] 2>/dev/null && pass=false
    [ "$XML_ERRORS" -gt 0 ] 2>/dev/null && pass=false
    if [ "$OPENXML_ERRORS" -ge 0 ] 2>/dev/null && [ "$OPENXML_ERRORS" -gt 0 ] 2>/dev/null; then pass=false; fi
    if [ "$pass" = true ];
    then
      echo "<p><span class=\"badge-ok\">PASS</span> No critical issues detected.</p>"
    else
      echo "<p><span class=\"badge-fail\">FAIL</span> Issues found - check details below.</p>"
    fi
    echo "<ul>"
    echo "<li>Structure Errors: <strong>$struct_errors</strong></li>"
    echo "<li>XML Well-formed (xmllint): <strong>$XML_ERRORS</strong></li>"
    if [ "$OPENXML_ERRORS" -ge 0 ] 2>/dev/null;
    then
      echo "<li>OpenXML Schema (SDK): <strong>$OPENXML_ERRORS</strong></li>"
    else
      echo "<li>OpenXML Schema: <strong>Skipped (tool unavailable)</strong></li>"
    fi
    echo "<li><a href=\"validation.log\" download>Download Log</a> | Workspace: <code>$subdir</code></li>"
    echo "</ul>"
    echo "</section>"

    # Structure Errors
    if [ "$struct_errors" -gt 0 ] 2>/dev/null;
    then
      echo "<section>"
      echo "<h2>Structure Issues</h2>"
      echo "<p>Missing core files can cause full corruption. Fix: Regenerate DOCX from source.</p>"
      echo "<ul>"
      grep '\[STRUCTURE ERROR\]' "$LOGFILE" | sed 's/\[STRUCTURE ERROR\] /<li>/; s/$/<\/li>/'
      echo "</ul>"
      echo "</section>"
    fi

    # XML Errors
    if [ "$XML_ERRORS" -gt 0 ] 2>/dev/null && [ ${#XML_ERROR_FILES[@]} -gt 0 ];
    then
      echo "<section>"
      echo "<h2>XML Well-formed Errors</h2>"
      echo "<ul>"
      for xml_file in "${XML_ERROR_FILES[@]}";
      do
        local relfile="${xml_file#$EXTRACT_DIR/}"
        local base=$(basename "$xml_file")
        local diff_link="diffs/diff_${base}.html"
        if [ -f "$DIFF_DIR/diff_${base}.html" ];
        then
          echo "<li><code>$relfile</code> - <a href=\"$diff_link\" target=\"_blank\">View Diff</a></li>"
        else
          echo "<li><code>$relfile</code></li>"
        fi
      done
      echo "</ul>"
      echo "<p class=\"small\">Diffs highlight structural fixes. Common: Unclosed tags, invalid chars (&lt; &gt; &amp;).</p>"
      echo "</section>"
    fi

    # OpenXML Errors
    if [ "$OPENXML_ERRORS" -ge 0 ] 2>/dev/null && [ "$OPENXML_ERRORS" -gt 0 ] 2>/dev/null;
    then
      echo "<section>"
      echo "<h2>OpenXML Schema Errors & Repair Hints</h2>"
      echo "<p>Schema violations prevent Word from opening. Each error includes a targeted HINT.</p>"
      echo "<pre>"
      awk '/\[OpenXML ERROR/{p=1} p&&/HINT/{print; p=0} p{print}' "$LOGFILE" | sed 's/&/\&amp;/g; s/</\&lt;/g; s/>/\&gt;/g'
      echo "</pre>"
      echo "<p class=\"small\">Ref: <a href=\"https://learn.microsoft.com/en-us/office/open-xml/word/how-to-validate-a-word-processing-document\">MS Docs</a></p>"
      echo "</section>"
    fi

    # Full Log
    echo "<section>"
    echo "<h2>Full Validation Log</h2>"
    echo "<pre>$(sed 's/&/\&amp;/g; s/</\&lt;/g; s/>/\&gt;/g' "$LOGFILE")</pre>"
    echo "</section>"

    echo "</body></html>"
  } > "$REPORT_HTML"
}

# ---------- Batch processor function ----------
process_batch() {
  shopt -s nullglob
  mapfile -t docx_files < <(find "$INPUT" -maxdepth 1 -name "*.docx" 2>/dev/null | sort)
  if [ ${#docx_files[@]} -eq 0 ]; then
    echo -e "${RED}[!] No .docx files found in $INPUT${NC}"
    return 1
  fi

  {
    echo "<!DOCTYPE html><html><head><meta charset=\"utf-8\"/><title>Batch Validation Index</title>"
    echo "<style>body{font-family:sans-serif;background:#111;color:#eee;padding:20px;}table{border-collapse:collapse;width:100%;}th,td{border:1px solid #333;padding:8px;text-align:left;}th{background:#222;}.pass{color:#4CAF50;}.fail{color:#f44336;}</style></head><body>"
    echo "<h1>Batch DOCX Validation</h1>"
    echo "<table><tr><th>File</th><th>Status</th><th>Errors (XML/OpenXML)</th><th>Report</th></tr>"
  } > "$INDEX_HTML"

  local total_xml_errors=0
  local total_openxml_errors=0
  for docx in "${docx_files[@]}";
  do
    local basename_docx=$(basename "$docx")
    local subdir="$WORKDIR/${basename_docx%.*}"
    echo -e "${BLUE}[*] Validating: $basename_docx${NC}"
    if process_single_file "$docx" "$subdir";
    then
      # Parse log for summary (handle if log missing)
      if [ -f "$subdir/validation.log" ];
      then
        local xml_err=$(grep "XML ERRORS" "$subdir/validation.log" | tail -1 | awk '{print $NF}' || echo 0)
        local openxml_err=$(grep "OPENXML ERRORS" "$subdir/validation.log" | tail -1 | awk '{print $NF}' || echo -1)
        local status="FAIL"
        if [ "$xml_err" = "0" ] && { [ "$openxml_err" = "0" ] || [ "$openxml_err" = "-1" ]; }; then
          status="PASS"
        fi
        {
          echo "<tr><td><code>$basename_docx</code></td>"
          echo "<td><span class=\"${status,,}\">$status</span></td>"
          echo "<td>$xml_err / ${openxml_err:--}</td>"
          echo "<td><a href=\"${basename_docx%.*}/report.html\" target=\"_blank\">View</a></td></tr>"
        } >> "$INDEX_HTML"
        total_xml_errors=$((total_xml_errors + ${xml_err:-0}))
        if [ "${openxml_err:- -1}" != "-1" ];
        then
          total_openxml_errors=$((total_openxml_errors + ${openxml_err:-0}))
        fi
      else
        echo "<tr><td><code>$basename_docx</code></td><td>ERROR</td><td>-</td><td>-</td></tr>" >> "$INDEX_HTML"
      fi
    else
      echo "[BATCH] Skipped $basename_docx due to error" >> "$WORKDIR/batch.log"
      echo "<tr><td><code>$basename_docx</code></td><td>ERROR</td><td>-</td><td>-</td></tr>" >> "$INDEX_HTML"
    fi
  done

  {
    echo "</table>"
    echo "<p>Total: XML $total_xml_errors, OpenXML $total_openxml_errors | <a href=\"batch.log\">Batch Log</a></p>"
    echo "</body></html>"
  } >> "$INDEX_HTML"
  echo -e "${GREEN}Batch complete. Index: $INDEX_HTML${NC}"
}

# ---------- Process single or batch ----------
if [ "$BATCH_MODE" = true ];
then
  process_batch
  exit 0
else
  basename_input=$(basename "$INPUT")
  subdir="$WORKDIR/${basename_input%.*}"
  process_single_file "$INPUT" "$subdir"
fi
