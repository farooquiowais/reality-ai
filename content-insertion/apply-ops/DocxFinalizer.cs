using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using RealityAi;

namespace ApplyOps;

public static class DocxFinalizer
{
    // Explicit CLI-only whole-document finalization, including existing simple
    // insertions/deletions. It is never invoked by the review tools.
    public static void Finish(WordprocessingDocument doc, bool accept)
    {
        var main = doc.MainDocumentPart!;
        foreach (var story in Story.All(main))
        {
            foreach (var p in story.Paragraphs.ToList())
            {
                var mark = p.ParagraphProperties?.ParagraphMarkRunProperties;
                if ((accept && mark?.Deleted != null) || (!accept && mark?.Inserted != null))
                {
                    // Word cells always need a trailing paragraph.
                    if (p.Parent is TableCell cell && cell.LastChild == p && p.PreviousSibling() is not Paragraph)
                        p.InsertAfterSelf(new Paragraph());
                    p.Remove();
                    continue;
                }
                mark?.RemoveAllChildren<Deleted>();
                mark?.RemoveAllChildren<Inserted>();
            }
            foreach (var change in story.Root.Descendants().Where(e => e is InsertedRun or DeletedRun).Reverse().ToList())
            {
                if ((change is InsertedRun) == accept)
                {
                    foreach (var t in change.Descendants<DeletedText>().ToList())
                        t.Parent!.ReplaceChild(new Text(t.Text) { Space = t.Space }, t);
                    foreach (var child in change.ChildElements.ToList()) change.InsertBeforeSelf(child.CloneNode(true));
                }
                change.Remove();
            }
            foreach (var c in story.Root.Descendants().Where(e => e is CommentRangeStart or CommentRangeEnd or CommentReference).ToList())
                c.Remove();
        }
        if (main.WordprocessingCommentsPart is { } comments) main.DeletePart(comments);
    }
}
