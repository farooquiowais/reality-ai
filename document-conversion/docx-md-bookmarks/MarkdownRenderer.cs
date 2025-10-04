using System.Text;
using ClippitDocTool.Ir;

namespace ClippitDocTool.Pipeline
{
    public static class MarkdownRenderer
    {
        public static string RenderCompact(DocumentIr ir)
        {
            var sb = new StringBuilder();

            foreach (var sec in ir.Sections)
            {
                if (sec.Heading is not null)
                {
                    var h = sec.Heading;
                    sb.Append("[[").Append(h.BookmarkId).Append("]] ").Append('#', h.Level).Append(' ').AppendLine(h.Text).AppendLine();
                }

                foreach (var b in sec.Blocks)
                {
                    if (b is ParagraphIr p)
                    {
                        sb.Append("[[").Append(p.BookmarkId).Append("]] ").AppendLine(p.Text).AppendLine();
                    }
                }
            }

            return sb.ToString();
        }
    }
}
