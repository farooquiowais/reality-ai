using System.Text.Json;
using System.Text.Json.Serialization;
using ClippitDocTool.Ir;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using RealityAi;

namespace ClippitDocTool.Pipeline;

public static class Exporter
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = true
    };

    private static void Write(string path, object data)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        using var stream = File.Create(path);
        JsonSerializer.Serialize(stream, data, Json);
    }

    public static void ExportToMarkdownAndSidecar(string source, string markdown, string sidecar,
        string bookmarked, string planned, string context)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(bookmarked))!);
        File.Copy(source, bookmarked, true);
        string sourceSha256 = Story.Digest(bookmarked);
        var (blocks, index) = IrBuilder.Build(bookmarked);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(markdown))!);
        File.WriteAllText(markdown, MarkdownRenderer.RenderCompact(blocks));
        Write(sidecar, new { index, sourceSha256, bookmarkedSha256 = Story.Digest(bookmarked) });
        Write(planned, new { entries = blocks.Select(b => new BookmarkEntry(b.BookmarkId, b.PlainText)) });
        Write(context, blocks);
    }

    public static void ExtractBookmarks(string docx, string path)
    {
        using var doc = WordprocessingDocument.Open(docx, false);
        var entries = new List<BookmarkEntry>();
        foreach (var story in Story.All(doc.MainDocumentPart!))
        {
            var ends = story.Root.Descendants<BookmarkEnd>().Select(e => e.Id?.Value).ToHashSet();
            foreach (var p in story.Paragraphs)
                foreach (var b in p.Elements<BookmarkStart>())
                    if (b.Name?.Value is string id && id.StartsWith("BMK_", StringComparison.Ordinal) && ends.Contains(b.Id?.Value))
                        entries.Add(new(id, new ReviewText(string.Concat(Story.Visible(p).Select(t => t.Text))).Value));
        }
        Write(path, new { entries });
    }

    public static void ExportAllComments(string docx, string path)
    {
        using var doc = WordprocessingDocument.Open(docx, false);
        var comments = IrBuilder.LoadComments(doc.MainDocumentPart!);
        var ids = Story.All(doc.MainDocumentPart!).SelectMany(s => s.Paragraphs)
            .SelectMany(p => p.Descendants<CommentReference>()).Select(r => r.Id?.Value).ToHashSet();
        Write(path, comments.Values.Where(c => ids.Contains(c.CommentId)));
    }
}
