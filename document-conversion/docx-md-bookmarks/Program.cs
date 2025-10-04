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
                    if (args.Length != 6)
                    {
                        Console.Error.WriteLine("Usage: convert-md <input.docx> <output.md> <output.sidecar.json> <output.with_bookmarks.docx> <output.planned.json>");
                        Environment.Exit(2);
                    }

                    var input = args[1];
                    var outMd = args[2];
                    var outSidecar = args[3];
                    var outBookmarkedDocx = args[4];
                    var outPlanned = args[5];

                    try
                    {
                        Exporter.ExportToMarkdownAndSidecar(input, outMd, outSidecar, outBookmarkedDocx, outPlanned);
                        Console.WriteLine($"Wrote Markdown: {outMd}");
                        Console.WriteLine($"Wrote Sidecar: {outSidecar}");
                        Console.WriteLine($"Wrote Bookmarked DOCX: {outBookmarkedDocx}");
                        Console.WriteLine($"Wrote Planned: {outPlanned}");
                        return;
                    }
                    catch (Exception ex)
                    {
                        Console.Error.WriteLine("Conversion failed:");
                        Console.Error.WriteLine(ex.ToString());
                        Environment.Exit(1);
                    }
                }
                else if (string.Equals(args[0], "extract-bookmarks", StringComparison.OrdinalIgnoreCase))
                {
                    if (args.Length != 3)
                    {
                        Console.Error.WriteLine("Usage: extract-bookmarks <input_bookmarked.docx> <output_actual.json>");
                        Environment.Exit(2);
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
                        Environment.Exit(1);
                    }
                }
            }

            Console.Error.WriteLine("No command provided. Commands: convert-md ... or extract-bookmarks ...");
            Environment.Exit(2);
        }
    }
}
