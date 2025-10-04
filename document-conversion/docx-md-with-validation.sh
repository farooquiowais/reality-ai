#!/usr/bin/env bash
set -euo pipefail

# ------------------------------------------------------------
# C# DOCX → Compact Markdown with Bookmarks + Validation (Ubuntu)
# - Installs .NET 8 SDK (LTS) if missing
# - Creates a console project targeting net8.0
# - Adds Open XML SDK package
# - Writes IR/Renderer/Exporter/Program files (updated to ignore tables, use Hash16, improved handling, + planned logging + extraction)
# - Writes README
# - Adds validation: planned.json vs actual extracted bookmarks vs sidecar vs md
# ------------------------------------------------------------

PROJECT_NAME="${1:-docx-md-bookmarks}"

require_cmd() {
  if ! command -v "$1" >/dev/null 2>&1; then
    return 1
  fi
  return 0
}

echo "==> Checking dependencies…"
if ! require_cmd dotnet || ! dotnet --version | grep -q "^8\."; then
  echo "==> .NET 8 SDK not found or incorrect version. Installing (requires sudo)…"
  sudo apt-get update -y
  sudo apt-get install -y wget apt-transport-https software-properties-common gnupg ca-certificates
  if [ ! -f /etc/apt/sources.list.d/microsoft-prod.list ]; then
    UB_VER="$(lsb_release -rs)"
    TMP_DEB="/tmp/packages-microsoft-prod.deb"
    echo "==> Adding Microsoft package feed for Ubuntu $UB_VER…"
    wget -qO "$TMP_DEB" "https://packages.microsoft.com/config/ubuntu/${UB_VER}/packages-microsoft-prod.deb"
    sudo dpkg -i "$TMP_DEB"
    rm -f "$TMP_DEB"
  fi
  sudo apt-get update -y
  sudo apt-get install -y dotnet-sdk-8.0
else
  echo "==> .NET SDK found: $(dotnet --version)"
fi

# Install jq for JSON processing/validation if missing
if ! require_cmd jq; then
  echo "==> Installing jq for validation…"
  sudo apt-get install -y jq
fi

echo "==> Creating project: ${PROJECT_NAME}"
mkdir -p "$PROJECT_NAME"
cd "$PROJECT_NAME"

dotnet new console --force >/dev/null

cat > "${PROJECT_NAME}.csproj" <<'EOF'
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net8.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
  </PropertyGroup>
</Project>
EOF

echo "==> Adding Open XML SDK package…"
dotnet add package DocumentFormat.OpenXml >/dev/null

echo "==> Writing source files…"

cat > IrModels.cs <<'EOF'
using System.Collections.Generic;

namespace ClippitDocTool.Ir
{
    public abstract record BlockIr(string BookmarkId);
    public sealed record HeadingIr(string BookmarkId, int Level, string Text) : BlockIr(BookmarkId);
    public sealed record ParagraphIr(string BookmarkId, string Text) : BlockIr(BookmarkId);

    public sealed record SectionIr(
        int SectionIndex,
        HeadingIr? Heading,
        List<BlockIr> Blocks
    );

    public sealed record DocumentIr(List<SectionIr> Sections);

    public sealed record ElemPath(
        string Kind,
        int SectionIndex,
        int? Level = null,
        int? ParagraphIndex = null
    );

    public sealed record SidecarIndex(Dictionary<string, ElemPath> Index);

    // New: For planned/actual bookmarks (ID + text)
    public sealed record BookmarkEntry(string Id, string Text);
    public sealed record BookmarkList(List<BookmarkEntry> Entries);
}
EOF

cat > IrBuilder.cs <<'EOF'
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using ClippitDocTool.Ir;
using DocumentFormat.OpenXml;

namespace ClippitDocTool.Pipeline
{
    public static class IrBuilder
    {
        public sealed record BuildResult(DocumentIr Document, SidecarIndex Sidecar, BookmarkList PlannedBookmarks); // Updated: Added PlannedBookmarks

        public static BuildResult Build(string docxPath, string outputDocxPath)
        {
            System.IO.File.Copy(docxPath, outputDocxPath, true);
            using var doc = WordprocessingDocument.Open(outputDocxPath, true);
            var body = doc.MainDocumentPart!.Document.Body!;

            var sections = new List<SectionIr>();
            var sidecar = new Dictionary<string, ElemPath>();
            var plannedBookmarks = new List<BookmarkEntry>(); // New: Collect planned bookmarks here

            int sectionIdx = 0;
            int paraIdxInSection = 0;

            SectionIr NewSection(HeadingIr? heading)
            {
                var s = new SectionIr(sectionIdx, heading, new List<BlockIr>());
                sections.Add(s);
                paraIdxInSection = 0;
                return s;
            }

            var currentSection = NewSection(null);

            foreach (var node in body.ChildElements.ToList())
            {
                if (node is Paragraph p)
                {
                    if (TryGetHeadingLevel(p, out int level))
                    {
                        var hText = CanonText(ParaText(p));
                        if (string.IsNullOrEmpty(hText)) continue;

                        var hBookmarkId = $"BMK_H_sec{sectionIdx}-{level}_{Hash16(hText)}";

                        plannedBookmarks.Add(new BookmarkEntry(hBookmarkId, hText)); // New: Plan/log before insert
                        InsertBookmark(p, hBookmarkId);

                        var heading = new HeadingIr(hBookmarkId, level, hText);
                        sidecar[hBookmarkId] = new ElemPath("heading", sectionIdx, Level: level);

                        sectionIdx++;
                        currentSection = NewSection(heading);
                        continue;
                    }

                    var text = CanonText(ParaText(p));
                    if (string.IsNullOrEmpty(text)) continue;

                    var pBookmarkId = $"BMK_P_sec{sectionIdx}-{paraIdxInSection}_{Hash16(text)}";

                    plannedBookmarks.Add(new BookmarkEntry(pBookmarkId, text)); // New: Plan/log before insert
                    InsertBookmark(p, pBookmarkId);

                    sidecar[pBookmarkId] = new ElemPath("paragraph", sectionIdx, ParagraphIndex: paraIdxInSection);
                    currentSection.Blocks.Add(new ParagraphIr(pBookmarkId, text));
                    paraIdxInSection++;
                }
                else {
                    // Console.WriteLine($"Ignoring node type: {node.GetType().Name}"); // Uncomment for debug
                }
            }

            doc.Save();

            return new BuildResult(new DocumentIr(sections), new SidecarIndex(sidecar), new BookmarkList(plannedBookmarks)); // Updated: Return planned
        }

        private static void InsertBookmark(Paragraph p, string bookmarkId)
        {
            var firstChild = p.FirstChild;
            if (firstChild == null) return;

            var bookmarkStart = new BookmarkStart { Name = bookmarkId, Id = new StringValue(bookmarkId) };
            var bookmarkEnd = new BookmarkEnd { Id = new StringValue(bookmarkId) };

            p.PrependChild(bookmarkStart);
            p.AppendChild(bookmarkEnd);
        }

        private static bool TryGetHeadingLevel(Paragraph p, out int level)
        {
            level = 0;
            var pPr = p.GetFirstChild<ParagraphProperties>();
            var styleId = pPr?.ParagraphStyleId?.Val?.Value;
            if (string.IsNullOrEmpty(styleId))
            {
                // Use OutlineLevel (correct property) and read its numeric value
                var outlineVal = pPr?.OutlineLevel?.Val?.Value;
                if (outlineVal.HasValue)
                {
                    level = (int)outlineVal.Value;
                    if (level > 0) return true;   // treat 1..9 as headings
                }
                return false;
            }

            var m = Regex.Match(styleId!, @"([Hh]eading|Titre|Kop|Encabezado)\s*([1-9])");
            if (m.Success && int.TryParse(m.Groups[2].Value, out level)) return true;

            m = Regex.Match(styleId!, @"[Hh]eading([1-9])");
            if (m.Success && int.TryParse(m.Groups[1].Value, out level)) return true;

            return false;
        }

        private static string ParaText(Paragraph p)
        {
            var sb = new StringBuilder();
            foreach (var t in p.Descendants<Text>())
                sb.Append(t.Text);
            return sb.ToString();
        }

        public static string CanonText(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            s = s.Replace('\u00A0', ' ').Replace('\u2013', '-').Replace('\u2014', '-').Replace('\u2018', '\'').Replace('\u2019', '\'').Replace('\u201C', '"').Replace('\u201D', '"');
            s = Regex.Replace(s, @"\s+", " ").Trim();
            return s;
        }

        private static string Hash16(string s)
        {
            var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(s));
            return Convert.ToHexString(bytes).Substring(0, 16).ToLowerInvariant();
        }
    }
}
EOF

cat > MarkdownRenderer.cs <<'EOF'
using System.Text;
using ClippitDocTool.Ir;

namespace ClippitDocTool.Pipeline
{
    public static class MarkdownRenderer
    {
        public static string RenderCompact(DocumentIr ir)
        {
            var sb = new StringBuilder();

            foreach (var sec in ir.Sections)
            {
                if (sec.Heading is not null)
                {
                    var h = sec.Heading;
                    sb.Append("[[").Append(h.BookmarkId).Append("]] ").Append('#', h.Level).Append(' ').AppendLine(h.Text).AppendLine();
                }

                foreach (var b in sec.Blocks)
                {
                    if (b is ParagraphIr p)
                    {
                        sb.Append("[[").Append(p.BookmarkId).Append("]] ").AppendLine(p.Text).AppendLine();
                    }
                }
            }

            return sb.ToString();
        }
    }
}
EOF

cat > Exporter.cs <<'EOF'
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Collections.Generic;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using DocumentFormat.OpenXml;
using ClippitDocTool.Ir;

namespace ClippitDocTool.Pipeline
{
    public static class Exporter
    {
        private static readonly JsonSerializerOptions JsonOpts = new()
        {
            WriteIndented = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
        };

        public static void ExportToMarkdownAndSidecar(
            string docxPath,
            string outMarkdownPath,
            string outSidecarPath,
            string outBookmarkedDocxPath,
            string outPlannedPath)
        {
            // Build IR + insert bookmarks into a COPY of the DOCX
            var (document, sidecar, planned) = IrBuilder.Build(docxPath, outBookmarkedDocxPath);

            // Render compact Markdown
            var md = MarkdownRenderer.RenderCompact(document);

            // Ensure output directories
            EnsureParentDir(outMarkdownPath);
            EnsureParentDir(outSidecarPath);
            EnsureParentDir(outBookmarkedDocxPath);
            EnsureParentDir(outPlannedPath);

            // Write outputs
            File.WriteAllText(outMarkdownPath, md);

            // Keep the original SidecarIndex wrapper: { "Index": { ... } }
            File.WriteAllText(outSidecarPath, JsonSerializer.Serialize(sidecar, JsonOpts));

            File.WriteAllText(outPlannedPath, JsonSerializer.Serialize(planned, JsonOpts));
        }

        // Extract "actual" bookmarks from a DOCX (robust text capture)
        public static void ExtractBookmarks(string docxPath, string outActualPath)
        {
            using var doc = WordprocessingDocument.Open(docxPath, false);
            var body = doc.MainDocumentPart!.Document.Body!;

            var actualBookmarks = new List<BookmarkEntry>();

            // Only our bookmarks (prefixed with BMK_)
            var starts = body.Descendants<BookmarkStart>()
                .Where(s => s.Name?.Value is string n && n.StartsWith("BMK_", StringComparison.Ordinal))
                .ToList();

            foreach (var start in starts)
            {
                var id = start.Id?.Value;
                if (string.IsNullOrEmpty(id)) continue;

                var end = body.Descendants<BookmarkEnd>().FirstOrDefault(e => e.Id?.Value == id);
                if (end is null) continue;

                string text;

                if (start.Parent is Paragraph par)
                {
                    // Our builder inserts start at paragraph begin and end at paragraph end,
                    // so the full paragraph text equals the bookmark text.
                    var sb = new StringBuilder();
                    foreach (var t in par.Descendants<Text>())
                        sb.Append(t.Text);
                    text = IrBuilder.CanonText(sb.ToString());
                }
                else
                {
                    // Fallback: collect all Text nodes between start and end, regardless of container
                    var sb = new StringBuilder();
                    bool collecting = false;

                    foreach (var elem in start.Parent!.ChildElements)
                    {
                        if (ReferenceEquals(elem, start))
                        {
                            collecting = true;
                            continue;
                        }
                        if (ReferenceEquals(elem, end)) break;

                        if (collecting)
                        {
                            foreach (var t in elem.Descendants<Text>())
                                sb.Append(t.Text);
                        }
                    }

                    text = IrBuilder.CanonText(sb.ToString());
                }

                actualBookmarks.Add(new BookmarkEntry(start.Name!.Value!, text));
            }

            EnsureParentDir(outActualPath);
            File.WriteAllText(outActualPath, JsonSerializer.Serialize(new BookmarkList(actualBookmarks), JsonOpts));
        }

        private static void EnsureParentDir(string path)
        {
            var dir = Path.GetDirectoryName(Path.GetFullPath(path));
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);
        }
    }
}

EOF

cat > Program.cs <<'EOF'
using System;
using ClippitDocTool.Pipeline;

namespace ClippitDocTool
{
    public static class Program
    {
        public static void Main(string[] args)
        {
            if (args.Length >= 1)
            {
                if (string.Equals(args[0], "convert-md", StringComparison.OrdinalIgnoreCase))
                {
                    if (args.Length != 6)
                    {
                        Console.Error.WriteLine("Usage: convert-md <input.docx> <output.md> <output.sidecar.json> <output.with_bookmarks.docx> <output.planned.json>");
                        Environment.Exit(2);
                    }

                    var input = args[1];
                    var outMd = args[2];
                    var outSidecar = args[3];
                    var outBookmarkedDocx = args[4];
                    var outPlanned = args[5];

                    try
                    {
                        Exporter.ExportToMarkdownAndSidecar(input, outMd, outSidecar, outBookmarkedDocx, outPlanned);
                        Console.WriteLine($"Wrote Markdown: {outMd}");
                        Console.WriteLine($"Wrote Sidecar: {outSidecar}");
                        Console.WriteLine($"Wrote Bookmarked DOCX: {outBookmarkedDocx}");
                        Console.WriteLine($"Wrote Planned: {outPlanned}");
                        return;
                    }
                    catch (Exception ex)
                    {
                        Console.Error.WriteLine("Conversion failed:");
                        Console.Error.WriteLine(ex.ToString());
                        Environment.Exit(1);
                    }
                }
                else if (string.Equals(args[0], "extract-bookmarks", StringComparison.OrdinalIgnoreCase))
                {
                    if (args.Length != 3)
                    {
                        Console.Error.WriteLine("Usage: extract-bookmarks <input_bookmarked.docx> <output_actual.json>");
                        Environment.Exit(2);
                    }

                    var inputDocx = args[1];
                    var outActual = args[2];

                    try
                    {
                        Exporter.ExtractBookmarks(inputDocx, outActual);
                        Console.WriteLine($"Wrote Actual Bookmarks: {outActual}");
                        return;
                    }
                    catch (Exception ex)
                    {
                        Console.Error.WriteLine("Extraction failed:");
                        Console.Error.WriteLine(ex.ToString());
                        Environment.Exit(1);
                    }
                }
            }

            Console.Error.WriteLine("No command provided. Commands: convert-md ... or extract-bookmarks ...");
            Environment.Exit(2);
        }
    }
}
EOF

echo "==> Restoring & building…"
dotnet restore >/dev/null
dotnet build -c Release >/dev/null

echo "==> Writing README.md…"
cat > README.md <<'EOF'
# DOCX → Compact Markdown with Bookmarks + Validation (LLM-friendly)

This tool converts a .docx into compact Markdown with bookmark anchors, inserts stable bookmarks into a copy of the DOCX, generates a sidecar index and planned bookmarks JSON.

## Usage

dotnet run -- convert-md <input.docx> <output.md> <output.sidecar.json> <output.with_bookmarks.docx> <output.planned.json>

Then, extract actual: dotnet run -- extract-bookmarks <output.with_bookmarks.docx> <output.actual.json>

Validation happens in the script.
EOF

# If script is run with args (e.g., for processing), handle it
if [ $# -gt 0 ] && [ "$1" = "convert-md" ]; then
  shift
  if [ $# -ne 5 ]; then
    echo "Usage: $0 convert-md <input.docx> <output.md> <output.sidecar.json> <output.with_bookmarks.docx> <output.planned.json>"
    exit 2
  fi

  INPUT_DOCX="$1"
  OUT_MD="$2"
  OUT_SIDECAR="$3"
  OUT_BOOKMARKED="$4"
  OUT_PLANNED="$5"
  OUT_ACTUAL="$(dirname "$OUT_BOOKMARKED")/actual_bookmarks.json"

  echo "==> Running conversion…"
  dotnet run -- convert-md "$INPUT_DOCX" "$OUT_MD" "$OUT_SIDECAR" "$OUT_BOOKMARKED" "$OUT_PLANNED"

  echo "==> Extracting actual bookmarks from $OUT_BOOKMARKED…"
  dotnet run -- extract-bookmarks "$OUT_BOOKMARKED" "$OUT_ACTUAL"

  echo "==> Running validation…"
  
  # Extract IDs from planned.json
  jq '.Entries[].Id' "$OUT_PLANNED" | sort > planned_ids.txt
  
  # Extract IDs from actual.json
  jq '.Entries[].Id' "$OUT_ACTUAL" | sort > actual_ids.txt
  
  # Extract IDs from sidecar.json (keys)
  jq 'keys[]' "$OUT_SIDECAR" | sort > sidecar_ids.txt
  
  # Extract IDs from .md (e.g., [[BMK_...]])
  grep -oP '\[\[\KBMK_[^]]+' "$OUT_MD" | sort > md_ids.txt
  
  # Compare IDs
  if ! diff -q planned_ids.txt actual_ids.txt >/dev/null; then
    echo "ERROR: Planned vs Actual IDs mismatch!"
    diff planned_ids.txt actual_ids.txt
    exit 1
  fi
  if ! diff -q planned_ids.txt sidecar_ids.txt >/dev/null; then
    echo "ERROR: Planned vs Sidecar IDs mismatch!"
    diff planned_ids.txt sidecar_ids.txt
    exit 1
  fi
  if ! diff -q planned_ids.txt md_ids.txt >/dev/null; then
    echo "ERROR: Planned vs MD IDs mismatch!"
    diff planned_ids.txt md_ids.txt
    exit 1
  fi

  # Compare texts (for planned vs actual) - assumes sorted by ID
  jq '.Entries | sort_by(.Id) | .[].Text' "$OUT_PLANNED" > planned_texts.txt
  jq '.Entries | sort_by(.Id) | .[].Text' "$OUT_ACTUAL" > actual_texts.txt
  if ! diff -q planned_texts.txt actual_texts.txt >/dev/null; then
    echo "ERROR: Planned vs Actual texts mismatch!"
    diff planned_texts.txt actual_texts.txt
    exit 1
  fi

  # Clean up temp files
  rm -f planned_ids.txt actual_ids.txt sidecar_ids.txt md_ids.txt planned_texts.txt actual_texts.txt

  echo "==> Validation passed! All bookmarks match across planned, actual DOCX, sidecar, and MD."
fi