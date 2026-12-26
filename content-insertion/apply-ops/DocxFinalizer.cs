using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;

namespace ApplyOps;

public static class DocxFinalizer
{
    public static void AcceptAll(WordprocessingDocument doc)
    {
        var body = doc.MainDocumentPart?.Document.Body;
        if (body == null) return;
        foreach (var ins in body.Descendants<InsertedRun>().ToList())
        {
            var parent = ins.Parent;
            if (parent != null)
            {
                foreach (var run in ins.Elements<Run>()) parent.InsertBefore(run.CloneNode(true), ins);
                ins.Remove();
            }
        }
        foreach (var del in body.Descendants<DeletedRun>().ToList()) del.Remove();
        RemoveCommentArtifacts(doc.MainDocumentPart);
    }

    public static void RejectAll(WordprocessingDocument doc)
    {
        var body = doc.MainDocumentPart?.Document.Body;
        if (body == null) return;
        foreach (var ins in body.Descendants<InsertedRun>().ToList()) ins.Remove();
        foreach (var del in body.Descendants<DeletedRun>().ToList())
        {
             var parent = del.Parent;
            if (parent != null)
            {
                foreach (var run in del.Elements<Run>()) parent.InsertBefore(run.CloneNode(true), del);
                del.Remove();
            }
        }
        RemoveCommentArtifacts(doc.MainDocumentPart);
    }

    private static void RemoveCommentArtifacts(MainDocumentPart mainPart)
    {
        if (mainPart.WordprocessingCommentsPart != null)
        {
            mainPart.DeletePart(mainPart.WordprocessingCommentsPart);
        }
        var body = mainPart.Document?.Body;
        if (body != null)
        {
            body.Descendants<CommentReference>().ToList().ForEach(e => e.Remove());
            body.Descendants<CommentRangeStart>().ToList().ForEach(e => e.Remove());
            body.Descendants<CommentRangeEnd>().ToList().ForEach(e => e.Remove());
        }
    }
}

