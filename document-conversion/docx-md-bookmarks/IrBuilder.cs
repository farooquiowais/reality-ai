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
