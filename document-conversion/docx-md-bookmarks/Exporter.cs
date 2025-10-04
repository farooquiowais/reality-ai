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

