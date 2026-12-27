using System.Globalization;
using DiffPlex;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Wordprocessing;

namespace ApplyOps;

// Diff visible words, then project edits onto the original runs. Unchanged runs,
// bookmarks and paragraph properties stay in the document rather than being rebuilt.
internal static class RunText
{
    public static bool IsSimple(Run run) => run.Elements().All(n => n is Text or RunProperties);
    public static bool CanRewrite(Paragraph p) => p.Elements().All(e => e is ParagraphProperties or BookmarkStart or BookmarkEnd or ProofError
        || e is Run r && IsSimple(r)) && p.ParagraphProperties?.ParagraphMarkRunProperties?.Deleted == null
        && p.ParagraphProperties?.ParagraphMarkRunProperties?.Inserted == null;

    public static Run Make(Run? template, string value, bool deleted = false)
    {
        var run = new Run();
        if (template?.RunProperties is { } properties) run.Append(properties.CloneNode(true));
        run.Append(deleted ? new DeletedText(value) { Space = SpaceProcessingModeValues.Preserve }
            : new Text(value) { Space = SpaceProcessingModeValues.Preserve });
        return run;
    }

    public static Run Split(Run run, int index)
    {
        var text = run.InnerText;
        var right = Make(run, text[index..]);
        run.RemoveAllChildren<Text>();
        run.Append(new Text(text[..index]) { Space = SpaceProcessingModeValues.Preserve });
        return run.InsertAfterSelf(right);
    }

    private sealed class Words : IChunker
    {
        public IReadOnlyList<string> Chunk(string value)
        {
            var tokens = new List<string>();
            var chars = StringInfo.GetTextElementEnumerator(value);
            int start = 0, previous = -1;
            while (chars.MoveNext())
            {
                int i = chars.ElementIndex;
                int kind = char.IsLetterOrDigit(value, i) ? 0 : char.IsWhiteSpace(value, i) ? 1 : 2;
                if (i > 0 && (kind != previous || kind == 2)) { tokens.Add(value[start..i]); start = i; }
                previous = kind;
            }
            if (start < value.Length) tokens.Add(value[start..]);
            return tokens;
        }
    }

    public static int Rewrite(Paragraph p, string replacement, Func<Run, bool, OpenXmlElement> revision)
    {
        var runs = p.Elements<Run>().Where(r => r.InnerText.Length > 0).ToArray();
        var original = string.Concat(runs.Select(r => r.InnerText));
        if (original == replacement || runs.Length == 0) return 0;
        var diff = new Differ().CreateDiffs(original, replacement, false, false, new Words());
        var offsets = new List<int> { 0 };
        foreach (var token in diff.PiecesOld) offsets.Add(offsets[^1] + token.Length);
        var changes = diff.DiffBlocks.Select(b => (
            Start: offsets[b.DeleteStartA], End: offsets[b.DeleteStartA + b.DeleteCountA],
            Insert: string.Concat(diff.PiecesNew.Skip(b.InsertStartB).Take(b.InsertCountB)))).ToList();
        int at = 0, change = 0;
        foreach (var run in runs)
        {
            var text = run.InnerText;
            int end = at + text.Length;
            if (change >= changes.Count || changes[change].Start > end) { at = end; continue; }
            int cursor = at;
            bool touched = false;
            while (change < changes.Count && changes[change].Start <= end)
            {
                var block = changes[change];
                if (block.Start == end && end < original.Length) break;
                touched = true;
                if (cursor < block.Start)
                    run.InsertBeforeSelf(Make(run, text[(cursor - at)..(block.Start - at)]));
                int left = Math.Max(at, block.Start);
                cursor = Math.Min(end, block.End);
                if (cursor > left)
                    run.InsertBeforeSelf(revision(Make(run, text[(left - at)..(cursor - at)], true), true));
                if (block.Start >= at && block.Insert.Length > 0)
                    run.InsertBeforeSelf(revision(Make(run, block.Insert), false));
                if (block.End > end) break;
                change++;
            }
            if (touched)
            {
                if (cursor < end) run.InsertBeforeSelf(Make(run, text[(cursor - at)..]));
                run.Remove();
            }
            at = end;
        }
        return changes.Count;
    }
}
