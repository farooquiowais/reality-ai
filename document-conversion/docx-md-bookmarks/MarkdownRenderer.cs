using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using ClippitDocTool.Ir;

namespace ClippitDocTool.Pipeline
{
    public static class MarkdownRenderer
    {
        private static readonly JsonSerializerOptions JsonOpts = new()
        {
            WriteIndented = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        };
        
        public static string RenderCompact(DocumentIr ir)
        {
            var sb = new StringBuilder();

            foreach (var sec in ir.Sections)
            {
                if (sec.Heading is not null)
                {
                    RenderBlock(sec.Heading, sb, isHeading: true);
                }

                foreach (var b in sec.Blocks)
                {
                    if (b is ParagraphIr p)
                    {
                        RenderBlock(p, sb, isHeading: false);
                    }
                }
            }

            return sb.ToString();
        }

        private static void RenderBlock(BlockIr block, StringBuilder sb, bool isHeading)
        {
            sb.Append("[[").Append(block.BookmarkId).Append("]]");

            bool hasContext = block.Context.Comments.Any();

            if (hasContext)
            {
                sb.AppendLine();
                sb.AppendLine("<!--");
                sb.AppendLine("CONTEXT: {");
                
                var contextJson = JsonSerializer.Serialize(new 
                {
                    block.Context.BookmarkId,
                    block.Context.Type,
                    block.Context.Comments
                }, JsonOpts);
                sb.AppendLine(contextJson);
                
                sb.AppendLine("}");
                sb.AppendLine("-->");
            }
            else
            {
                sb.AppendLine();
                sb.AppendLine("<!-- CONTEXT: null -->");
            }

            if (isHeading && block is HeadingIr h)
            {
                sb.Append(' ', 1).Append('#', h.Level).Append(' '); 
            }

            // We *always* render the clean "PlainText"
            sb.AppendLine(block.Context.PlainText);
            sb.AppendLine(); 
        }
    }
}