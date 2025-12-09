using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using ClippitDocTool.Ir;

namespace ClippitDocTool.Pipeline
{
    public static class IrBuilder
    {
        public sealed record BuildResult(
            DocumentIr Document, 
            SidecarIndex Sidecar, 
            BookmarkList PlannedBookmarks,
            List<ParagraphContext> AllContexts
        );
        
        public static string ParaText(Paragraph p)
        {
            var sb = new StringBuilder();
            foreach (var t in p.Descendants<Text>())
            {
                if (t.Ancestors<DeletedRun>().Any() || t.Ancestors<DeletedText>().Any())
                    continue;
                sb.Append(t.Text);
            }
            return sb.ToString();
        }

        private class LastState
        {
            private readonly Dictionary<string, StringBuilder> _activeCommentBuilders = new();
            public List<CommentInfo> FinishedComments { get; } = new();
            private readonly Dictionary<string, CommentInfo> _commentsMap;

            public LastState(Dictionary<string, CommentInfo> commentsMap)
            {
                _commentsMap = commentsMap;
            }

            public void StartComment(string id)
            {
                _activeCommentBuilders[id] = new StringBuilder();
            }

            public void EndComment(string id)
            {
                if (_activeCommentBuilders.Remove(id, out var refTextBuilder) && 
                    _commentsMap.TryGetValue(id, out var commentTemplate))
                {
                    FinishedComments.Add(commentTemplate with 
                    { 
                        RefText = CanonText(refTextBuilder.ToString()) 
                    });
                }
            }

            public void AddParagraphComment(string id)
            {
                if (_commentsMap.TryGetValue(id, out var commentTemplate))
                {
                    if (!FinishedComments.Any(c => c.CommentId == id))
                    {
                         FinishedComments.Add(commentTemplate with 
                         { 
                            RefText = null
                         });
                    }
                }
            }

            public void AppendTextToActiveComments(string text)
            {
                foreach (var sb in _activeCommentBuilders.Values)
                {
                    sb.Append(text);
                }
            }
        }

        public static Dictionary<string, CommentInfo> LoadComments(MainDocumentPart mainPart)
        {
            var commentsMap = new Dictionary<string, CommentInfo>();
            var commentsPart = mainPart.WordprocessingCommentsPart;
            if (commentsPart?.Comments == null)
            {
                return commentsMap;
            }

            foreach (var comment in commentsPart.Comments.Elements<Comment>())
            {
                if (comment.Id?.Value == null) continue;
                
                string commentText = string.Concat(comment.Descendants<Text>().Select(t => t.Text)).Trim();
                
                commentsMap[comment.Id.Value] = new CommentInfo(
                    CommentId: comment.Id.Value,
                    Author: comment.Author?.Value ?? "Unknown",
                    Initials: comment.Initials?.Value,
                    Date: comment.Date?.Value.ToString("o"),
                    Text: commentText,
                    RefText: null 
                );
            }
            return commentsMap;
        }
        
        private static ParagraphContext ReconstructParagraphContext(Paragraph p, string bookmarkId, string type, Dictionary<string, CommentInfo> commentsMap)
        {
            var plainTextSb = new StringBuilder();
            var parserState = new LastState(commentsMap);

            foreach (var element in p.Descendants<OpenXmlElement>())
            {
                if (element is Text t)
                {
                    if (!t.Ancestors<DeletedRun>().Any() && !t.Ancestors<DeletedText>().Any())
                    {
                        plainTextSb.Append(t.Text);
                        parserState.AppendTextToActiveComments(t.Text);
                    }
                }
                else if (element is CommentRangeStart cS)
                {
                    if (cS.Id?.Value != null)
                    {
                        parserState.StartComment(cS.Id.Value);
                    }
                }
                else if (element is CommentRangeEnd cE)
                {
                    if (cE.Id?.Value != null)
                    {
                        parserState.EndComment(cE.Id.Value);
                    }
                }
                else if (element is CommentReference cR)
                {
                    if (cR.Id?.Value != null)
                    {
                        parserState.AddParagraphComment(cR.Id.Value);
                    }
                }
            }

            return new ParagraphContext(
                BookmarkId: bookmarkId,
                Type: type,
                PlainText: CanonText(plainTextSb.ToString()),
                Comments: parserState.FinishedComments
            );
        }
        
        private static string? GetExistingBookmarkName(Paragraph p)
        {
            var bookmarkStart = p.GetFirstChild<BookmarkStart>();
            if (bookmarkStart != null && bookmarkStart.Name?.Value != null && bookmarkStart.Name.Value.StartsWith("BMK_"))
            {
                return bookmarkStart.Name.Value;
            }
            return null;
        }
        
        private static string GenerateDurableId(string prefix)
        {
            return $"{prefix}{Guid.NewGuid().ToString("N")}";
        }

        private static void SanitizeDocument(WordprocessingDocument doc)
        {
            var partsToSanitize = new List<OpenXmlPart> { doc.MainDocumentPart };
            if (doc.MainDocumentPart.StyleDefinitionsPart != null)
            {
                partsToSanitize.Add(doc.MainDocumentPart.StyleDefinitionsPart);
            }
            if (doc.MainDocumentPart.NumberingDefinitionsPart != null)
            {
                partsToSanitize.Add(doc.MainDocumentPart.NumberingDefinitionsPart);
            }

            foreach(var part in partsToSanitize.Where(p => p != null))
            {
                if (part.RootElement == null) continue;

                foreach (var el in part.RootElement.Descendants<OnOffType>())
                {
                    if (el.Val != null)
                    {
                        string valString = el.Val.InnerText;
                        if (valString == "0")
                        {
                            el.Val.Value = false; 
                        }
                        else if (valString == "1")
                        {
                            el.Val.Value = true; 
                        }
                    }
                }

                foreach (var el in part.RootElement.Descendants())
                {
                    var attributesToFix = new List<OpenXmlAttribute>();
                    
                    foreach(var attr in el.GetAttributes())
                    {
                        if (attr.LocalName == "w" || attr.LocalName == "hanging" || attr.LocalName == "val")
                        {
                            if (attr.Value != null && attr.Value.Contains(".") && double.TryParse(attr.Value, CultureInfo.InvariantCulture, out var dVal))
                            {
                                string intVal = ((long)Math.Round(dVal)).ToString();
                                if (intVal != attr.Value)
                                {
                                    attributesToFix.Add(new OpenXmlAttribute(attr.Prefix, attr.LocalName, attr.NamespaceUri, intVal));
                                }
                            }
                        }
                    }

                    foreach(var newAttr in attributesToFix)
                    {
                        el.SetAttribute(newAttr);
                    }
                }
            }
        }

        public static BuildResult Build(string docxPath, string outputDocxPath)
        {
            System.IO.File.Copy(docxPath, outputDocxPath, true);
            using var doc = WordprocessingDocument.Open(outputDocxPath, true);

            SanitizeDocument(doc);

            var mainPart = doc.MainDocumentPart!;
            var body = mainPart.Document.Body!;

            var commentsMap = LoadComments(mainPart);

            var sections = new List<SectionIr>();
            var sidecar = new Dictionary<string, ElemPath>();
            var plannedBookmarks = new List<BookmarkEntry>();
            var allContexts = new List<ParagraphContext>(); 

            int sectionIdx = 0;
            int paraIdxInSection = 0;
            
            int bookmarkIdCounter = body.Descendants<BookmarkStart>()
                .Select(b => int.TryParse(b.Id?.Value, out int id) ? id : 0)
                .DefaultIfEmpty(0)
                .Max() + 1;


            SectionIr NewSection(HeadingIr? heading)
            {
                var s = new SectionIr(sectionIdx, heading, new List<BlockIr>());
                sections.Add(s);
                paraIdxInSection = 0;
                return s;
            }

            var currentSection = NewSection(null);
            
            var allParagraphs = body.Descendants<Paragraph>().ToList();

            foreach (var p in allParagraphs)
            {
                if (p.Ancestors<Table>().Any())
                {
                    continue; 
                }
                
                string? existingId = GetExistingBookmarkName(p);
                
                if (TryGetHeadingLevel(p, out int level))
                {
                    string hBookmarkName; 
                    bool isNewBookmark = false;
                    if (existingId != null)
                    {
                        hBookmarkName = existingId;
                    }
                    else
                    {
                        hBookmarkName = GenerateDurableId("BMK_H_");
                        isNewBookmark = true;
                    }

                    var context = ReconstructParagraphContext(p, hBookmarkName, "heading", commentsMap);
                    bool isEmpty = string.IsNullOrEmpty(context.PlainText) && !context.Comments.Any();

                    if (isEmpty && isNewBookmark)
                    {
                        continue; 
                    }

                    if (isNewBookmark)
                    {
                        InsertBookmark(p, hBookmarkName, ref bookmarkIdCounter);
                    }

                    plannedBookmarks.Add(new BookmarkEntry(hBookmarkName, context.PlainText));
                    allContexts.Add(context); 
                    var heading = new HeadingIr(hBookmarkName, level, context);
                    sidecar[hBookmarkName] = new ElemPath("heading", sectionIdx, Level: level);

                    sectionIdx++;
                    currentSection = NewSection(heading);
                    continue;
                }

                string pBookmarkName; 
                bool isNewParaBookmark = false;
                if (existingId != null)
                {
                    pBookmarkName = existingId;
                }
                else
                {
                    pBookmarkName = GenerateDurableId("BMK_P_");
                    isNewParaBookmark = true;
                }

                var pContext = ReconstructParagraphContext(p, pBookmarkName, "paragraph", commentsMap);
                bool isParaEmpty = string.IsNullOrEmpty(pContext.PlainText) && !pContext.Comments.Any();

                if (isParaEmpty && isNewParaBookmark)
                {
                    continue; 
                }
                
                if (isNewParaBookmark)
                {
                    InsertBookmark(p, pBookmarkName, ref bookmarkIdCounter);
                }
                
                plannedBookmarks.Add(new BookmarkEntry(pBookmarkName, pContext.PlainText));
                allContexts.Add(pContext); 
                sidecar[pBookmarkName] = new ElemPath("paragraph", sectionIdx, ParagraphIndex: paraIdxInSection);
                currentSection.Blocks.Add(new ParagraphIr(pBookmarkName, pContext));
                paraIdxInSection++;
            }

            doc.Save();

            return new BuildResult(
                new DocumentIr(sections), 
                new SidecarIndex(sidecar), 
                new BookmarkList(plannedBookmarks),
                allContexts
            );
        }

        private static void InsertBookmark(Paragraph p, string bookmarkName, ref int idCounter)
        {
            if (p.Elements<BookmarkStart>().Any(b => b.Name?.Value?.StartsWith("BMK_") ?? false))
            {
                return;
            }
            
            string newId = (idCounter++).ToString();
            var bookmarkStart = new BookmarkStart { Name = bookmarkName, Id = newId };
            var bookmarkEnd = new BookmarkEnd { Id = newId };

            var firstChild = p.Elements().FirstOrDefault(e => !(e is ParagraphProperties));
            if (firstChild != null)
            {
                firstChild.InsertBeforeSelf(bookmarkStart);
            }
            else
            {
                p.Append(bookmarkStart);
            }
            p.Append(bookmarkEnd);
        }

        private static bool TryGetHeadingLevel(Paragraph p, out int level)
        {
            level = 0;
            var pPr = p.GetFirstChild<ParagraphProperties>();
            var styleId = pPr?.ParagraphStyleId?.Val?.Value;
            if (string.IsNullOrEmpty(styleId))
            {
                var outlineVal = pPr?.OutlineLevel?.Val?.Value;
                if (outlineVal.HasValue)
                {
                    level = (int)outlineVal.Value;
                    if (level >= 0 && level <= 9) return true;
                }
                return false;
            }
            
            if (styleId.StartsWith("Heading", StringComparison.OrdinalIgnoreCase))
            {
                if (int.TryParse(styleId.AsSpan(7), out level))
                {
                    return (level >= 1 && level <= 9);
                }
            }

            var m = Regex.Match(styleId!, @"([Hh]eading|Titre|Kop|Encabezado)\s*([1-9])");
            if (m.Success && int.TryParse(m.Groups[2].Value, out level)) return true;

            m = Regex.Match(styleId!, @"[Hh]eading([1-9])");
            if (m.Success && int.TryParse(m.Groups[1].Value, out level)) return true;

            return false;
        }

        public static string CanonText(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            s = s.Replace('\u00A0', ' ').Replace('\u2013', '-').Replace('\u2014', '-').Replace('\u2018', '\'').Replace('\u2019', '\'').Replace('\u201C', '"').Replace('\u201D', '"');
            s = Regex.Replace(s, @"\s+", " ").Trim();
            return s;
        }
    }
}