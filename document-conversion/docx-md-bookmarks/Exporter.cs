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
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        };

        public static void ExportToMarkdownAndSidecar(
            string docxPath,
            string outMarkdownPath,
            string outSidecarPath,
            string outBookmarkedDocxPath,
            string outPlannedPath,
            string outPlannedContextPath // This is the 5th output path
            )
        {
            var (document, sidecar, planned, allContexts) = IrBuilder.Build(docxPath, outBookmarkedDocxPath);

            var md = MarkdownRenderer.RenderCompact(document);

            EnsureParentDir(outMarkdownPath);
            EnsureParentDir(outSidecarPath);
            EnsureParentDir(outBookmarkedDocxPath);
            EnsureParentDir(outPlannedPath);
            EnsureParentDir(outPlannedContextPath); 

            File.WriteAllText(outMarkdownPath, md);
            File.WriteAllText(outSidecarPath, JsonSerializer.Serialize(sidecar, JsonOpts));
            File.WriteAllText(outPlannedPath, JsonSerializer.Serialize(planned, JsonOpts));
            
            // Write the planned context file for comment validation
            File.WriteAllText(outPlannedContextPath, JsonSerializer.Serialize(allContexts, JsonOpts));
        }

        public static void ExtractBookmarks(string docxPath, string outActualPath)
        {
            using var doc = WordprocessingDocument.Open(docxPath, false);
            var body = doc.MainDocumentPart!.Document.Body!;

            var actualBookmarks = new List<BookmarkEntry>();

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
                    text = IrBuilder.CanonText(IrBuilder.ParaText(par));
                }
                else
                {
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
                            {
                                if (t.Ancestors<DeletedRun>().Any() || t.Ancestors<DeletedText>().Any())
                                    continue;
                                sb.Append(t.Text);
                            }
                        }
                    }
                    text = IrBuilder.CanonText(sb.ToString());
                }
                actualBookmarks.Add(new BookmarkEntry(start.Name!.Value!, text));
            }

            EnsureParentDir(outActualPath);
            File.WriteAllText(outActualPath, JsonSerializer.Serialize(new BookmarkList(actualBookmarks), JsonOpts));
        }

        public static void ExportAllComments(string docxPath, string outExpectedCommentsPath)
        {
            using var doc = WordprocessingDocument.Open(docxPath, false);
            var mainPart = doc.MainDocumentPart;
            
            // +++ THIS IS THE FIX +++
            // Changed 'mainMainDocumentPart' to 'mainPart'
            if (mainPart == null || mainPart.Document?.Body == null)
            {
                File.WriteAllText(outExpectedCommentsPath, "[]");
                return;
            }
            // +++ END FIX +++

            var allCommentsMap = IrBuilder.LoadComments(mainPart);
            if (!allCommentsMap.Any())
            {
                File.WriteAllText(outExpectedCommentsPath, "[]");
                return;
            }

            var visibleCommentIds = new HashSet<string>();
            
            // This logic *mirrors* IrBuilder.Build
            var allParagraphs = mainPart.Document.Body.Descendants<Paragraph>().ToList();

            foreach (var p in allParagraphs)
            {
                // *Skip* any paragraph inside a table
                if (p.Ancestors<Table>().Any())
                {
                    continue;
                }
                
                foreach (var element in p.Descendants<OpenXmlElement>())
                {
                    if (element is CommentRangeStart cS && cS.Id?.Value != null)
                    {
                        visibleCommentIds.Add(cS.Id.Value);
                    }
                    else if (element is CommentReference cR && cR.Id?.Value != null)
                    {
                        visibleCommentIds.Add(cR.Id.Value);
                    }
                }
            }

            var visibleComments = allCommentsMap.Values
                .Where(comment => visibleCommentIds.Contains(comment.CommentId))
                .ToList();
                
            EnsureParentDir(outExpectedCommentsPath);
            File.WriteAllText(outExpectedCommentsPath, JsonSerializer.Serialize(visibleComments, JsonOpts));
        }

        private static void EnsureParentDir(string path)
        {
            var dir = Path.GetDirectoryName(Path.GetFullPath(path));
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);
        }
    }
}