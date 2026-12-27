using System.Diagnostics;
using ApplyOps.Models;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using RealityAi;

namespace ApplyOps;

public sealed class DocxEditor
{
    private readonly MainDocumentPart main;
    private readonly SidecarFile sidecar;
    private readonly OpsFile ops;
    private readonly OperationLogger logger;
    private readonly Dictionary<string, (string Part, Paragraph Paragraph)> targets = new();
    private readonly string author;
    private int commentId;
    private int revisionId;

    public DocxEditor(WordprocessingDocument doc, SidecarFile sidecar, OpsFile ops, OperationLogger logger)
    {
        main = doc.MainDocumentPart ?? throw new InvalidDataException("Missing main part.");
        this.sidecar = sidecar;
        this.ops = ops;
        this.logger = logger;
        author = ops.Meta?.Author ?? "Reality AI";
        commentId = main.WordprocessingCommentsPart?.Comments?.Elements<Comment>()
            .Select(c => int.TryParse(c.Id?.Value, out int n) ? n : 0).DefaultIfEmpty().Max() ?? 0;
        foreach (var story in Story.All(main))
        {
            foreach (var p in story.Paragraphs)
                foreach (var bookmark in p.Elements<BookmarkStart>())
                    if (bookmark.Name?.Value is string id && sidecar.Index.ContainsKey(id)
                        && !targets.TryAdd(id, (story.Part, p)))
                        throw new InvalidDataException("Ambiguous bookmark in input document.");

            // Leave existing IDs (including paired move ranges) intact.
            foreach (var e in story.Root.Descendants().Where(e => e.HasAttributes))
                foreach (var a in e.GetAttributes())
                    if (a.LocalName == "id" && int.TryParse(a.Value, out int n)) revisionId = Math.Max(revisionId, n);
        }
    }

    private string NextId() => checked(++revisionId).ToString();

    public void ApplyOperations()
    {
        for (int i = 0; i < ops.Ops.Count; i++)
        {
            var watch = Stopwatch.StartNew();
            var op = ops.Ops[i];
            var entry = new LogEntry { Id = op.Id, Type = op.Type, Index = i };
            if (string.IsNullOrWhiteSpace(op.Id) || !sidecar.Index.TryGetValue(op.Id, out var location))
                entry.Reason = "Bookmark ID not found in sidecar index.";
            else if (!targets.TryGetValue(op.Id, out var target) || target.Part != (location.Part ?? main.Uri.ToString()))
                entry.Reason = "Bookmark not found in the indexed document part.";
            else if (target.Part != main.Uri.ToString() && (op.Type == OperationType.COMMENT || !string.IsNullOrEmpty(op.Comment)))
                entry.Reason = "Word comments require a main-document anchor. For headers or footers use tracked edits without Comment.";
            else
            {
                entry.ResolvedTarget = location;
                entry.Reason = Apply(op, target.Paragraph, entry);
                if (entry.Reason == null) entry.Status = "applied";
            }
            logger.Log(entry, watch);
        }
    }

    // A rejected operation must not mutate the working copy.
    private string? Apply(Operation op, Paragraph p, LogEntry entry)
    {
        if (op.Type != OperationType.COMMENT && (op.Match != null || op.Scope == CommentScope.span))
            return "Only comments support span targeting.";
        if (op.Type == OperationType.COMMENT && op.Scope != CommentScope.span && op.Match != null)
            return "Match requires a span comment.";
        switch (op.Type)
        {
            case OperationType.COMMENT:
                if (string.IsNullOrWhiteSpace(op.Comment)) return "Comment text is required.";
                if (op.Scope != CommentScope.span) { CommentParagraph(p, op.Comment); return null; }
                if (op.Match == null || string.IsNullOrWhiteSpace(op.Match.Text) || op.Match.Occurrence < 1)
                    return "A span needs Match.Text and a positive Occurrence.";
                return CommentSpan(p, op.Match, op.Comment);

            case OperationType.INSERT:
                if (string.IsNullOrWhiteSpace(op.Text)) return "Text is required for INSERT.";
                if (!Enum.TryParse<InsertPosition>(op.Position ?? "after", true, out var position) || !Enum.IsDefined(position))
                    return "Position must be before or after.";
                var props = (ParagraphProperties?)p.ParagraphProperties?.CloneNode(true) ?? new();
                props.RemoveAllChildren<SectionProperties>();
                props.RemoveAllChildren<ParagraphPropertiesChange>();
                props.ParagraphMarkRunProperties = null;
                var inserted = new Paragraph(props, Revision(RunText.Make(p.Elements<Run>().FirstOrDefault(), op.Text), false));
                MarkParagraph(inserted, false);
                if (position == InsertPosition.before) p.InsertBeforeSelf(inserted);
                else p.InsertAfterSelf(inserted);
                p = inserted;
                break;

            case OperationType.REWRITE_PARAGRAPH:
            case OperationType.DELETE_PARAGRAPH:
                var delete = op.Type == OperationType.DELETE_PARAGRAPH;
                if (!delete && string.IsNullOrWhiteSpace(op.NewText)) return "NewText is required for REWRITE_PARAGRAPH.";
                if (delete && p.ParagraphProperties?.SectionProperties != null) return "Cannot remove a section boundary.";
                if (!RunText.CanRewrite(p)) return "Paragraph contains complex markup or revisions; use COMMENT instead.";
                var changes = RunText.Rewrite(p, delete ? "" : op.NewText!, Revision);
                if (changes == 0) return "No text change requested.";
                entry.DiffStats = new { changes };
                if (delete) MarkParagraph(p, true);
                break;

            default: return "Unsupported operation type.";
        }
        if (!string.IsNullOrWhiteSpace(op.Comment)) CommentParagraph(p, op.Comment);
        return null;
    }

    private OpenXmlElement Revision(Run run, bool remove) => remove
        ? new DeletedRun(run) { Id = NextId(), Author = author, Date = DateTime.UtcNow }
        : new InsertedRun(run) { Id = NextId(), Author = author, Date = DateTime.UtcNow };

    private void MarkParagraph(Paragraph p, bool remove)
    {
        p.ParagraphProperties ??= new();
        var mark = p.ParagraphProperties.ParagraphMarkRunProperties ??= new();
        if (remove) mark.Deleted = new Deleted { Id = NextId(), Author = author, Date = DateTime.UtcNow };
        else mark.Inserted = new Inserted { Id = NextId(), Author = author, Date = DateTime.UtcNow };
    }

    private string? CommentSpan(Paragraph p, Models.Match match, string comment)
    {
        var visible = Story.Visible(p).ToArray();
        var range = new ReviewText(string.Concat(visible.Select(t => t.Text))).Find(match.Text, match.Occurrence);
        if (range == null) return "Requested text occurrence not found.";
        var (start, end) = range.Value;
        int offset = 0;
        var runs = new List<(Run Run, int Start, int End)>();
        foreach (var group in visible.GroupBy(t => (Run)t.Parent!))
        {
            int next = offset + group.Sum(t => t.Text.Length);
            if (next > start && offset < end)
            {
                if (group.Key.Parent != p || !RunText.IsSimple(group.Key))
                    return "Span intersects fields or revisions; use a paragraph comment.";
                runs.Add((group.Key, offset, next));
            }
            offset = next;
        }
        if (runs.Count == 0) return "Span has no visible text.";
        var first = runs.First();
        var last = runs.Last();
        // End is exclusive. Split it first, keeping the left half as the last marked run.
        if (end < last.End) RunText.Split(last.Run, end - last.Start);
        var from = start == first.Start ? first.Run : RunText.Split(first.Run, start - first.Start);
        AddComment(from, first.Run == last.Run ? from : last.Run, comment);
        return null;
    }

    private void CommentParagraph(Paragraph p, string comment)
    {
        var content = p.Elements().Where(e => e is Run or InsertedRun or DeletedRun or Hyperlink).ToArray();
        if (content.Length == 0) content = [p.AppendChild(new Run())];
        AddComment(content.First(), content.Last(), comment);
    }

    private void AddComment(OpenXmlElement first, OpenXmlElement last, string text)
    {
        var id = checked(++commentId).ToString();
        first.InsertBeforeSelf(new CommentRangeStart { Id = id });
        var end = last.InsertAfterSelf(new CommentRangeEnd { Id = id });
        end.InsertAfterSelf(new Run(new CommentReference { Id = id }));
        var part = main.WordprocessingCommentsPart ?? main.AddNewPart<WordprocessingCommentsPart>();
        part.Comments ??= new Comments();
        part.Comments.Append(new Comment(new Paragraph(new Run(new Text(text))))
            { Id = id, Author = author, Date = DateTime.UtcNow });
    }
}
