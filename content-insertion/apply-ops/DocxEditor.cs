using ApplyOps.Models;
using DiffPlex.DiffBuilder;
using DiffPlex.DiffBuilder.Model;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using System.Diagnostics;
using System.Text; // +++ ADD THIS +++

namespace ApplyOps;

public class DocxEditor
{
    private readonly WordprocessingDocument _doc;
    private readonly MainDocumentPart _mainPart;
    private readonly Dictionary<string, TargetLocation> _index;
    private readonly OpsFile _ops;
    private readonly OperationLogger _logger;
    private readonly Body _mainBody;
    private int _commentIdCounter;

    public DocxEditor(WordprocessingDocument doc, SidecarFile sidecar, OpsFile ops, OperationLogger logger)
    {
        _doc = doc;
        _mainPart = doc.MainDocumentPart ?? throw new ArgumentNullException(nameof(doc.MainDocumentPart));
        _mainBody = _mainPart.Document.Body ?? throw new InvalidOperationException("Document body is null.");
        _index = sidecar.Index;
        _ops = ops;
        _logger = logger;
        _commentIdCounter = GetMaxExistingCommentId() + 1;
    }

    // +++ NEW HELPER +++
    // This logic is an EXACT COPY of the ParaText method from IrBuilder.cs.
    // This ensures that the text we search in is IDENTICAL to the text
    // the AI saw when it generated the ops.json. This fixes the span match bug.
    private string GetParagraphTextForMatching(Paragraph p)
    {
        var sb = new StringBuilder();
        foreach (var t in p.Descendants<Text>())
        {
            // Do not include text that is marked for deletion
            if (t.Ancestors<DeletedRun>().Any() || t.Ancestors<DeletedText>().Any())
                continue;
            sb.Append(t.Text);
        }
        return sb.ToString();
    }
    // +++ END NEW HELPER +++

    public void ApplyOperations()
    {
        var invalidOps = _ops.Ops.Where(op => !_index.ContainsKey(op.Id)).ToList();
        foreach (var op in invalidOps)
        {
            var stopwatch = Stopwatch.StartNew();
            var logEntry = new LogEntry { Id = op.Id, Type = op.Type, Status = "rejected", Reason = "Bookmark ID not found in sidecar index." };
            _logger.Log(logEntry, stopwatch);
        }

        var validOps = _ops.Ops.Where(op => _index.ContainsKey(op.Id)).ToList();
        foreach (var op in validOps)
        {
            ProcessOperation(op);
        }
    }

    private void ProcessOperation(Operation op)
    {
        var stopwatch = Stopwatch.StartNew();
        var logEntry = new LogEntry { Id = op.Id, Type = op.Type };

        // +++ LOGGING FIX (from previous step) +++
        logEntry.ResolvedTarget = _index[op.Id];

        var p = GetParagraphByBookmark(op.Id);
        if (p == null)
        {
            logEntry.Reason = "Target paragraph with bookmark not found in the document.";
            logEntry.Status = "rejected";
            _logger.Log(logEntry, stopwatch);
            return;
        }

        bool success = op.Type switch
        {
            OperationType.DELETE_PARAGRAPH => DeleteParagraph(op, p, logEntry),
            OperationType.INSERT => InsertParagraph(op, p, logEntry),
            OperationType.REWRITE_PARAGRAPH => RewriteParagraph(op, p, logEntry),
            OperationType.COMMENT => CommentOnParagraph(op, p, logEntry),
            _ => false
        };

        if (success) logEntry.Status = "applied";
        _logger.Log(logEntry, stopwatch);
    }

    private bool DeleteParagraph(Operation op, Paragraph p, LogEntry logEntry)
    {
        var runsToPreserve = p.Elements<Run>().Select(r => r.CloneNode(true)).ToList();
        p.RemoveAllChildren<Run>();

        var deletedRun = new DeletedRun { Author = _ops.Meta?.Author, Date = DateTime.UtcNow };
        foreach (var run in runsToPreserve) deletedRun.Append(run);
        p.Append(deletedRun);

        if (!string.IsNullOrEmpty(op.Comment)) AddCommentToElement(deletedRun, op.Comment);
        return true;
    }

    private bool InsertParagraph(Operation op, Paragraph anchorPara, LogEntry logEntry)
    {
        if (string.IsNullOrEmpty(op.Text))
        {
            logEntry.Reason = "Text is required for INSERT operation.";
            logEntry.Status = "rejected";
            return false;
        }

        InsertPosition position = InsertPosition.after; // Default
        if (!string.IsNullOrEmpty(op.Position) && !Enum.TryParse(op.Position, true, out position))
        {
             logEntry.Reason = $"Invalid insert position: '{op.Position}'. Must be 'before' or 'after'.";
             logEntry.Status = "rejected";
             return false;
        }

        var inheritedRunProps = anchorPara.Elements<Run>().FirstOrDefault()?.RunProperties?.CloneNode(true) as RunProperties;
        var inheritedParaProps = anchorPara.ParagraphProperties?.CloneNode(true) as ParagraphProperties;
        var newPara = CreateTrackedParagraph(op.Text, _ops.Meta, inheritedParaProps, inheritedRunProps);
        
        if (position == InsertPosition.before) anchorPara.InsertBeforeSelf(newPara);
        else anchorPara.InsertAfterSelf(newPara);
        
        if (!string.IsNullOrEmpty(op.Comment)) AddCommentToElement(newPara, op.Comment);
        return true;
    }

    // +++ STYLE-FLATTENING BUG FIX (from previous step) +++
    private bool RewriteParagraph(Operation op, Paragraph p, LogEntry logEntry)
    {
        if (string.IsNullOrEmpty(op.NewText))
        {
            logEntry.Reason = "newText is required for REWRITE_PARAGRAPH.";
            logEntry.Status = "rejected";
            return false;
        }

        var runProps = p.Elements<Run>().FirstOrDefault()?.RunProperties?.CloneNode(true) as RunProperties;
        var childrenToMove = p.Elements().Where(e => !(e is ParagraphProperties)).ToList();
        
        foreach (var child in childrenToMove)
        {
            child.Remove();
            var deletedRun = new DeletedRun(child.CloneNode(true)) 
            { 
                Author = _ops.Meta?.Author, 
                Date = DateTime.UtcNow 
            };
            p.Append(deletedRun);
        }

        var newRun = new Run(new Text(op.NewText) { Space = SpaceProcessingModeValues.Preserve });
        if (runProps != null)
        {
            newRun.PrependChild(runProps.CloneNode(true));
        }

        var insertedRun = new InsertedRun(newRun)
        {
            Author = _ops.Meta?.Author,
            Date = DateTime.UtcNow
        };
        p.Append(insertedRun);

        if (!string.IsNullOrEmpty(op.Comment))
        {
            AddCommentToElement(p, op.Comment);
        }

        logEntry.DiffStats = null; 
        return true;
    }
    // +++ END STYLE-FLATTENING BUG FIX +++

    private bool CommentOnParagraph(Operation op, Paragraph p, LogEntry logEntry)
    {
        if (string.IsNullOrEmpty(op.Comment))
        {
             logEntry.Reason = "Comment text is required for COMMENT operation.";
             logEntry.Status = "rejected";
             return false;
        }
        
        if (op.Scope == CommentScope.span && op.Match != null)
        {
            return ApplySpanComment(p, op.Match, op.Comment, logEntry);
        }
        
        AddCommentToElement(p, op.Comment);
        return true;
    }
    
    private bool ApplySpanComment(Paragraph p, Match match, string commentText, LogEntry logEntry)
    {
        // +++ SPAN MATCH BUG FIX +++
        // We no longer use p.InnerText. We use our new "smart" helper.
        string paragraphText = GetParagraphTextForMatching(p);
        // +++ END BUG FIX +++

        int startIndex = -1;
        for (int i = 0; i < match.Occurrence; i++)
        {
            startIndex = paragraphText.IndexOf(match.Text, startIndex + 1, StringComparison.Ordinal);
            if (startIndex == -1)
            {
                logEntry.Reason = $"Match text '{match.Text}' not found for occurrence {match.Occurrence}.";
                return false;
            }
        }
        int endIndex = startIndex + match.Text.Length;

        // +++ SPAN MATCH BUG FIX +++
        // We must filter our text nodes the same way our text getter does
        var textNodes = p.Descendants<Text>()
            .Where(t => !t.Ancestors<DeletedRun>().Any() && !t.Ancestors<DeletedText>().Any())
            .ToList();
        // +++ END BUG FIX +++
            
        int charCount = 0;
        Text? startNode = null;
        Text? endNode = null;
        int relativeStartIndex = 0;
        int relativeEndIndex = 0;

        foreach (var textNode in textNodes)
        {
            int nodeLength = textNode.Text.Length;
            if (startNode == null && charCount + nodeLength > startIndex)
            {
                startNode = textNode;
                relativeStartIndex = startIndex - charCount;
            }
            if (endNode == null && charCount + nodeLength >= endIndex)
            {
                endNode = textNode;
                relativeEndIndex = endIndex - charCount;
                break;
            }
            charCount += nodeLength;
        }

        if (startNode == null || endNode == null)
        {
            logEntry.Reason = "Could not map match text to internal document structure (spans multiple complex nodes).";
            return false;
        }

        var endRun = SplitRun(endNode, relativeEndIndex);
        var startRun = SplitRun(startNode, relativeStartIndex);

        List<Run> runsInRange = new List<Run>();
        OpenXmlElement? current = startRun;
        while (current != null && current != endRun.NextSibling())
        {
            if (current is Run run)
            {
                // We only want to add runs that are not part of a deletion
                if (!run.Ancestors<DeletedRun>().Any())
                {
                    runsInRange.Add(run);
                }
            }
            current = current.NextSibling();
        }

        if (runsInRange.Any())
        {
            string commentId = (_commentIdCounter++).ToString();
            var firstRun = runsInRange.First();
            var lastRun = runsInRange.Last();

            firstRun.InsertBeforeSelf(new CommentRangeStart() { Id = commentId });
            lastRun.InsertAfterSelf(new CommentRangeEnd() { Id = commentId });
            lastRun.InsertAfterSelf(new Run(new CommentReference() { Id = commentId }));
            
            AddCommentToPart(commentId, commentText);
            return true;
        }
        
        // This can happen if the matched text was inside a deleted run
        if (!runsInRange.Any())
        {
            logEntry.Reason = "Match text was found, but it exists inside a deleted run and cannot be commented on.";
            return false;
        }

        return false;
    }
    
    private Run SplitRun(Text textNode, int splitIndex)
    {
        if (splitIndex <= 0) return (Run)textNode.Parent!;
        if (splitIndex >= textNode.Text.Length) return (Run)textNode.Parent!;

        var parentRun = (Run)textNode.Parent!;
        var secondPartText = textNode.Text.Substring(splitIndex);
        textNode.Text = textNode.Text.Remove(splitIndex);

        // +++ SPAN COMMENT STYLING BUG FIX (from previous step) +++
        var newRun = (Run)parentRun.CloneNode(true);
        newRun.RemoveAllChildren<Text>();
        newRun.Append(new Text(secondPartText) { Space = SpaceProcessingModeValues.Preserve });
        
        parentRun.InsertAfterSelf(newRun);
        return newRun;
    }

    private void AddCommentToElement(OpenXmlCompositeElement element, string commentText)
    {
        string commentId = (_commentIdCounter++).ToString();
        var parent = element.Parent ?? throw new InvalidOperationException("Cannot add comment to an element with no parent.");
        var rangeStart = new CommentRangeStart() { Id = commentId };
        var rangeEnd = new CommentRangeEnd() { Id = commentId };
        var commentRef = new Run(new CommentReference() { Id = commentId });

        if (element is Paragraph para)
        {
            para.Append(rangeStart, rangeEnd, commentRef);
        }
        else
        {
            element.InsertBeforeSelf(rangeStart);
            element.InsertAfterSelf(rangeEnd);
            element.InsertAfterSelf(commentRef);
        }
        AddCommentToPart(commentId, commentText);
    }

    private void AddCommentToPart(string commentId, string commentText)
    {
        var commentsPart = _mainPart.WordprocessingCommentsPart ?? _mainPart.AddNewPart<WordprocessingCommentsPart>();
        if (commentsPart.Comments == null) commentsPart.Comments = new Comments();

        var newComment = new Comment() { Id = commentId, Author = _ops.Meta?.Author, Date = DateTime.UtcNow };
        newComment.Append(new Paragraph(new Run(new Text(commentText))));
        commentsPart.Comments.Append(newComment);
    }

    private Paragraph? GetParagraphByBookmark(string bookmarkId)
    {
        return _mainBody.Descendants<BookmarkStart>()
            .FirstOrDefault(b => b.Name == bookmarkId)?
            .Ancestors<Paragraph>().FirstOrDefault();
    }

    private Paragraph CreateTrackedParagraph(string text, OpMeta? meta, ParagraphProperties? paraProps, RunProperties? runProps)
    {
        var p = new Paragraph();
        if(paraProps != null) p.PrependChild(paraProps.CloneNode(true));
        var run = new Run(new Text(text));
        if (runProps != null) run.PrependChild(runProps.CloneNode(true));
        var insertedRun = new InsertedRun(run) { Author = meta?.Author, Date = DateTime.UtcNow };
        p.Append(insertedRun);
        return p;
    }

    private int GetMaxExistingCommentId()
    {
        var commentsPart = _mainPart.WordprocessingCommentsPart;
        if (commentsPart?.Comments == null) return 0;
        return commentsPart.Comments.Descendants<Comment>()
            .Select(c => int.TryParse(c.Id?.Value, out int id) ? id : 0)
            .DefaultIfEmpty(0)
            .Max();
    }
}