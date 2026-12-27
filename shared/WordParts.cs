using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;

namespace RealityAi;

public record Cell(int Table, int Row, int CellIndex);

public record Story(string Part, string Region, OpenXmlElement Root)
{
    // A shared header or footer has a single part, regardless of how many sections use it.
    public static IEnumerable<Story> All(MainDocumentPart main)
    {
        yield return new(main.Uri.ToString(), "body", main.Document?.Body ?? throw new InvalidDataException("Missing document body."));
        foreach (var part in main.HeaderParts.OrderBy(p => p.Uri.ToString(), StringComparer.Ordinal))
            yield return new(part.Uri.ToString(), "header", part.Header ?? throw new InvalidDataException("Missing header."));
        foreach (var part in main.FooterParts.OrderBy(p => p.Uri.ToString(), StringComparer.Ordinal))
            yield return new(part.Uri.ToString(), "footer", part.Footer ?? throw new InvalidDataException("Missing footer."));
    }

    public IEnumerable<Paragraph> Paragraphs => Root.Descendants<Paragraph>()
        .Where(p => !p.Ancestors<TextBoxContent>().Any());

    public static IEnumerable<Text> Visible(Paragraph p) => p.Descendants<Text>()
        .Where(t => !t.Ancestors<DeletedRun>().Any() && t.Ancestors<Paragraph>().First() == p);

    public static string Digest(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }
}

// Both Markdown and span matching use this projection. Each UTF-16 position points
// back to a whole source grapheme (or a group of collapsed whitespace characters).
public sealed class ReviewText
{
    private readonly List<(int Start, int End)> offsets = new();
    public string Value { get; }

    public ReviewText(string source)
    {
        var text = new StringBuilder();
        var elements = StringInfo.GetTextElementEnumerator(source);
        int? space = null;
        while (elements.MoveNext())
        {
            var raw = elements.GetTextElement();
            var start = elements.ElementIndex;
            if (string.IsNullOrWhiteSpace(raw))
            {
                if (text.Length > 0) space ??= start;
                continue;
            }
            if (space is int index)
            {
                text.Append(' ');
                offsets.Add((index, start));
                space = null;
            }
            var normalized = raw switch
            {
                "–" or "—" => "-",
                "‘" or "’" => "'",
                "“" or "”" => "\"",
                _ => raw.Normalize(NormalizationForm.FormC)
            };
            text.Append(normalized);
            for (var i = 0; i < normalized.Length; i++) offsets.Add((start, start + raw.Length));
        }
        Value = text.ToString();
    }

    public (int Start, int End)? Find(string phrase, int occurrence)
    {
        string needle = new ReviewText(phrase).Value;
        if (needle.Length == 0 || occurrence < 1) return null;
        int at = 0;
        for (int i = 0; i < occurrence; i++)
        {
            at = Value.IndexOf(needle, at, StringComparison.Ordinal);
            if (at < 0) return null;
            at += needle.Length;
        }
        int from = at - needle.Length;
        if (from > 0 && offsets[from] == offsets[from - 1] || at < offsets.Count && offsets[at] == offsets[at - 1]) return null;
        return (offsets[from].Start, offsets[at - 1].End);
    }
}
