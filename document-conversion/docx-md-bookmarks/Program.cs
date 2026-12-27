using System;
using ClippitDocTool.Pipeline;

namespace ClippitDocTool
{
    public static class Program
    {
        public static void Main(string[] args)
        {
            if (args.Length >= 1)
            {
                if (string.Equals(args[0], "convert-md", StringComparison.OrdinalIgnoreCase))
                {
                    // Expects 7 arguments (1 command + 6 paths)
                    if (args.Length != 7)
                    {
                        Console.Error.WriteLine("Usage: convert-md <input.docx> <output.md> <output.sidecar.json> <output.with_bookmarks.docx> <output.planned.json> <output.planned_context.json>");
                        Environment.Exit(1); 
                    }

                    var input = args[1];
                    var outMd = args[2];
                    var outSidecar = args[3];
                    var outBookmarkedDocx = args[4];
                    var outPlanned = args[5];
                    var outPlannedContext = args[6]; 

                    try
                    {
                        Exporter.ExportToMarkdownAndSidecar(input, outMd, outSidecar, outBookmarkedDocx, outPlanned, outPlannedContext); 
                        Console.WriteLine($"Wrote Markdown: {outMd}");
                        Console.WriteLine($"Wrote Sidecar: {outSidecar}");
                        Console.WriteLine($"Wrote Bookmarked DOCX: {outBookmarkedDocx}");
                        Console.WriteLine($"Wrote Planned: {outPlanned}");
                        Console.WriteLine($"Wrote Planned Context: {outPlannedContext}");
                        Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new { peakBytes = System.Diagnostics.Process.GetCurrentProcess().PeakWorkingSet64 }));
                        return;
                    }
                    catch (Exception ex)
                    {
                        Console.Error.WriteLine("Conversion failed:");
                        Console.Error.WriteLine(ex.ToString());
                        Environment.Exit(2); 
                    }
                }
                else if (string.Equals(args[0], "extract-bookmarks", StringComparison.OrdinalIgnoreCase))
                {
                    if (args.Length != 3)
                    {
                        Console.Error.WriteLine("Usage: extract-bookmarks <input_bookmarked.docx> <output_actual.json>");
                        Environment.Exit(1);
                    }

                    var inputDocx = args[1];
                    var outActual = args[2];

                    try
                    {
                        Exporter.ExtractBookmarks(inputDocx, outActual);
                        Console.WriteLine($"Wrote Actual Bookmarks: {outActual}");
                        return;
                    }
                    catch (Exception ex)
                    {
                        Console.Error.WriteLine("Extraction failed:");
                        Console.Error.WriteLine(ex.ToString());
                        Environment.Exit(2);
                    }
                }
                else if (string.Equals(args[0], "extract-comments", StringComparison.OrdinalIgnoreCase))
                {
                    if (args.Length != 3)
                    {
                        Console.Error.WriteLine("Usage: extract-comments <input_source.docx> <output_expected_comments.json>");
                        Environment.Exit(1);
                    }

                    var inputDocx = args[1];
                    var outExpectedComments = args[2];

                    try
                    {
                        Exporter.ExportAllComments(inputDocx, outExpectedComments);
                        Console.WriteLine($"Wrote Expected Comments: {outExpectedComments}");
                        return;
                    }
                    catch (Exception ex)
                    {
                        Console.Error.WriteLine("Comment extraction failed:");
                        Console.Error.WriteLine(ex.ToString());
                        Environment.Exit(2);
                    }
                }
            }

            Console.Error.WriteLine("No command provided. Commands: convert-md | extract-bookmarks | extract-comments");
            Environment.Exit(1);
        }
    }
}
