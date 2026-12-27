using System.Text.Json.Serialization;
using RealityAi;

namespace ClippitDocTool.Ir;

public record CommentInfo(
    [property: JsonPropertyName("comment_id")] string CommentId,
    string Author, string? Initials, string? Date, string Text,
    [property: JsonPropertyName("ref_text")] string? RefText);

public record ElemPath(string Kind, int SectionIndex, int? Level, int ParagraphIndex,
    string Part, string Region, Cell[] Cells);

public record ParagraphContext(
    [property: JsonPropertyName("id")] string BookmarkId,
    string Type, [property: JsonPropertyName("plain_text")] string PlainText,
    List<CommentInfo> Comments, ElemPath Location);

public record BookmarkEntry(string Id, string Text);
