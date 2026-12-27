using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using ClippitDocTool.Ir;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using RealityAi;

namespace ClippitDocTool.Pipeline;

public static class IrBuilder
{
    public static Dictionary<string, CommentInfo> LoadComments(MainDocumentPart main)
    {
        var result = new Dictionary<string, CommentInfo>();
        foreach (var c in main.WordprocessingCommentsPart?.Comments?.Elements<Comment>() ?? [])
            if (c.Id?.Value is string id)
                result[id] = new(id, c.Author?.Value ?? "Unknown", c.Initials?.Value,
                    c.Date?.Value.ToString("o"), string.Concat(c.Descendants<Text>().Select(t => t.Text)), null);
        return result;
    }

    private static List<CommentInfo> Context(Paragraph p, Dictionary<string, CommentInfo> comments)
    {
        var starts = new Dictionary<string, int>();
        var found = new Dictionary<string, CommentInfo>();
        var text = new StringBuilder();
        foreach (var node in p.Descendants())
        {
            if (node.Ancestors<Paragraph>().First() != p) continue;
            if (node is CommentRangeStart start && start.Id?.Value is string s) starts[s] = text.Length;
            if (node is Text t && !t.Ancestors<DeletedRun>().Any()) text.Append(t.Text);
            if (node is CommentRangeEnd end && end.Id?.Value is string id && starts.Remove(id, out int at)
                && comments.TryGetValue(id, out var c))
                found[id] = c with { RefText = new ReviewText(text.ToString(at, text.Length - at)).Value };
            if (node is CommentReference reference && reference.Id?.Value is string key && comments.TryGetValue(key, out var comment))
                found.TryAdd(key, comment);
        }
        return found.Values.ToList();
    }

    private static int? Heading(Paragraph p)
    {
        var style = p.ParagraphProperties?.ParagraphStyleId?.Val?.Value ?? "";
        var match = Regex.Match(style, @"^(Heading|Titre|Kop|Encabezado)\s*([1-9])$", RegexOptions.IgnoreCase);
        if (match.Success) return int.Parse(match.Groups[2].Value);
        int? level = p.ParagraphProperties?.OutlineLevel?.Val?.Value;
        return level is >= 0 and < 9 ? level + 1 : null;
    }

    private static string Name(string prefix, string key, HashSet<string> used)
    {
        for (int n = 0; ; n++)
        {
            var bytes = SHA256.HashData(Encoding.UTF8.GetBytes($"{key}\0{n}"));
            var name = prefix + Convert.ToHexString(bytes.AsSpan(0, 16)).ToLowerInvariant();
            if (used.Add(name)) return name;
        }
    }

    public static (List<ParagraphContext>, Dictionary<string, ElemPath>) Build(string output)
    {
        using var doc = WordprocessingDocument.Open(output, true);
        var main = doc.MainDocumentPart!;
        var parts = Story.All(main).ToList();
        var comments = LoadComments(main);
        var index = new Dictionary<string, ElemPath>();
        var contexts = new List<ParagraphContext>();
        var bookmarks = parts.SelectMany(s => s.Root.Descendants<BookmarkStart>()).ToList();
        var names = bookmarks.Select(b => b.Name?.Value ?? "").ToHashSet(StringComparer.OrdinalIgnoreCase);
        int next = bookmarks.Select(b => int.TryParse(b.Id?.Value, out int i) ? i : 0).DefaultIfEmpty().Max();
        foreach (var story in parts)
        {
            int section = 0, paragraph = 0;
            var occurrences = new Dictionary<string, int>();
            var cells = new Dictionary<TableCell, Cell>();
            int table = 0;
            foreach (var t in story.Root.Descendants<Table>())
            {
                ++table;
                int row = 0;
                foreach (var r in t.Elements<TableRow>())
                {
                    ++row;
                    int column = 0;
                    foreach (var c in r.Elements<TableCell>()) cells[c] = new(table, row, ++column);
                }
            }
            foreach (var p in story.Paragraphs)
            {
                var existing = p.Elements<BookmarkStart>().FirstOrDefault(b => b.Name?.Value?.StartsWith("BMK_", StringComparison.Ordinal) == true);
                var text = new ReviewText(string.Concat(Story.Visible(p).Select(t => t.Text))).Value;
                var notes = Context(p, comments);
                if (text.Length == 0 && notes.Count == 0 && existing == null) continue;
                var path = p.Ancestors<TableCell>().Reverse().Where(cells.ContainsKey).Select(c => cells[c]).ToArray();
                int? level = Heading(p);
                if (level != null && path.Length == 0) { section++; paragraph = 0; }
                string kind = level == null ? "paragraph" : "heading";
                // Reuse embedded anchors across revisions. For unmarked originals, use
                // the Word paragraph identity when present, else text + duplicate ordinal.
                string? paraId = p.GetAttributes().FirstOrDefault(a => a.LocalName == "paraId").Value;
                string seed = paraId == null ? $"text:{text}" : $"para:{paraId}";
                occurrences[seed] = occurrences.GetValueOrDefault(seed) + 1;
                var id = existing?.Name?.Value ?? Name(level == null ? "BMK_P_" : "BMK_H_",
                    $"{story.Part}\0{seed}\0{occurrences[seed]}", names);
                if (existing == null)
                {
                    var number = checked(++next).ToString();
                    p.InsertAfter(new BookmarkStart { Id = number, Name = id }, p.ParagraphProperties);
                    p.Append(new BookmarkEnd { Id = number });
                }
                var location = new ElemPath(kind, section, level, paragraph++, story.Part, story.Region, path);
                if (!index.TryAdd(id, location)) throw new InvalidDataException("Duplicate review bookmark in document.");
                contexts.Add(new(id, kind, text, notes, location));
            }
        }
        return (contexts, index);
    }
}
