using System.Collections.Generic;

namespace ClippitDocTool.Ir
{
    public abstract record BlockIr(string BookmarkId);
    public sealed record HeadingIr(string BookmarkId, int Level, string Text) : BlockIr(BookmarkId);
    public sealed record ParagraphIr(string BookmarkId, string Text) : BlockIr(BookmarkId);

    public sealed record SectionIr(
        int SectionIndex,
        HeadingIr? Heading,
        List<BlockIr> Blocks
    );

    public sealed record DocumentIr(List<SectionIr> Sections);

    public sealed record ElemPath(
        string Kind,
        int SectionIndex,
        int? Level = null,
        int? ParagraphIndex = null
    );

    public sealed record SidecarIndex(Dictionary<string, ElemPath> Index);

    // New: For planned/actual bookmarks (ID + text)
    public sealed record BookmarkEntry(string Id, string Text);
    public sealed record BookmarkList(List<BookmarkEntry> Entries);
}
