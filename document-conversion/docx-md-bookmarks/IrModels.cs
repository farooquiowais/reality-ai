using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace ClippitDocTool.Ir
{
    // This record now correctly includes 'RefText'
    public record CommentInfo(
        [property: JsonPropertyName("comment_id")] string CommentId,
        [property: JsonPropertyName("author")] string Author,
        [property: JsonPropertyName("initials")] string? Initials,
        [property: JsonPropertyName("date")] string? Date,
        [property: JsonPropertyName("text")] string Text,
        [property: JsonPropertyName("ref_text")] string? RefText
    );

    // This record now correctly *omits* 'RenderedText' and 'Revisions'
    public record ParagraphContext(
        [property: JsonPropertyName("id")] string BookmarkId,
        [property: JsonPropertyName("type")] string Type,
        [property: JsonPropertyName("plain_text")] string PlainText,
        [property: JsonPropertyName("comments")] List<CommentInfo> Comments
    );

    // --- Models below are updated to use the new simplified context ---

    public abstract record BlockIr(
        string BookmarkId,
        ParagraphContext Context
    );
    
    public sealed record HeadingIr(
        string BookmarkId,
        int Level,
        ParagraphContext Context
    ) : BlockIr(BookmarkId, Context);

    public sealed record ParagraphIr(
        string BookmarkId,
        ParagraphContext Context
    ) : BlockIr(BookmarkId, Context);

    public sealed record SectionIr(
        int SectionIndex,
        HeadingIr? Heading,
        List<BlockIr> Blocks
    );

    public sealed record DocumentIr(List<SectionIr> Sections);

    // --- Unchanged Models Below ---

    public sealed record ElemPath(
        string Kind,
        int SectionIndex,
        int? Level = null,
        int? ParagraphIndex = null
    );

    public sealed record SidecarIndex(Dictionary<string, ElemPath> Index);
    
    public sealed record BookmarkEntry(string Id, string Text);
    public sealed record BookmarkList(List<BookmarkEntry> Entries);
}