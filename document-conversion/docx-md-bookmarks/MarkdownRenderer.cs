using System.Text;
using System.Text.Json;
using ClippitDocTool.Ir;

namespace ClippitDocTool.Pipeline;

public static class MarkdownRenderer
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);
    public static string RenderCompact(IEnumerable<ParagraphContext> blocks)
    {
        var sb = new StringBuilder();
        string? previous = null;
        foreach (var block in blocks)
        {
            var loc = block.Location;
            var region = loc.Region + " " + loc.Part + string.Concat(loc.Cells.Select(c =>
                $" / table {c.Table} row {c.Row} cell {c.CellIndex}"));
            if (region != previous) sb.Append("<!-- LOCATION: ").Append(region).AppendLine(" -->");
            previous = region;
            sb.Append("[[").Append(block.BookmarkId).AppendLine("]]");
            var context = block.Comments.Count == 0 ? "null" : JsonSerializer.Serialize(
                new { block.BookmarkId, block.Type, block.Comments }, Options);
            sb.Append("<!-- CONTEXT: ").Append(context).AppendLine(" -->");
            if (loc.Level is int level) sb.Append('#', level).Append(' ');
            sb.AppendLine(block.PlainText).AppendLine();
        }
        return sb.ToString();
    }
}
