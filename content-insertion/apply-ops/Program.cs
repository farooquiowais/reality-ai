using System;
using System.CommandLine;
using System.Diagnostics;
using ApplyOps;
using DocumentFormat.OpenXml.Packaging;

// --- Main application logic ---

var inputOption = new Option<FileInfo>(
    aliases: new[] { "--input", "-i" },
    description: "Input DOCX file with bookmarks.")
    { IsRequired = true };

var sidecarOption = new Option<FileInfo>(
    aliases: new[] { "--sidecar", "-s" },
    description: "Input sidecar JSON file that maps bookmarks to locations.")
    { IsRequired = true };

var opsPathOption = new Option<string>(
    aliases: new[] { "--ops", "-o" },
    description: "Input ops JSON file, or a directory containing multiple ops JSON files.")
    { IsRequired = true };

var outRedlineOption = new Option<FileInfo>(
    aliases: new[] { "--out-redline", "-r" },
    description: "Output DOCX file with tracked changes.")
    { IsRequired = true };

var logOption = new Option<FileInfo?>(
    aliases: new[] { "--log", "-l" },
    description: "Path to write the JSONL log file.");

var finalizeOption = new Option<string?>(
    name: "--finalize",
    description: "Finalize the document by accepting or rejecting all changes.");
finalizeOption.FromAmong("accept", "reject");

var outFinalOption = new Option<FileInfo?>(
    aliases: new[] { "--out-final", "-f" },
    description: "Output finalized DOCX file (requires --finalize).");

var rootCommand = new RootCommand("C# OpenXML apply-ops tool");
rootCommand.AddOption(inputOption);
rootCommand.AddOption(sidecarOption);
rootCommand.AddOption(opsPathOption);
rootCommand.AddOption(outRedlineOption);
rootCommand.AddOption(logOption);
rootCommand.AddOption(finalizeOption);
rootCommand.AddOption(outFinalOption);

rootCommand.SetHandler((context) =>
{
    var stopwatch = Stopwatch.StartNew();
    var parseResult = context.ParseResult;

    var inputFile = parseResult.GetValueForOption(inputOption)!;
    var sidecarFile = parseResult.GetValueForOption(sidecarOption)!;
    var opsPath = parseResult.GetValueForOption(opsPathOption)!;
    var outRedlineFile = parseResult.GetValueForOption(outRedlineOption)!;
    var logFile = parseResult.GetValueForOption(logOption);
    var finalizeAction = parseResult.GetValueForOption(finalizeOption);
    var outFinalFile = parseResult.GetValueForOption(outFinalOption);
    
    // Use a logger that we can dispose of correctly.
    using var logger = new OperationLogger(logFile?.FullName);

    try
    {
        // --- Load Inputs ---
        var sidecar = Utilities.LoadSidecar(sidecarFile.FullName);
        var ops = Utilities.LoadOps(opsPath);

        if (sidecar == null || ops == null)
        {
             Console.Error.WriteLine("Error: Could not load sidecar or ops file(s). Check paths and file format.");
             context.ExitCode = 1;
             return;
        }

        // --- Create Redline Document ---
        Console.WriteLine($"Creating redline document: {outRedlineFile.FullName}");
        File.Copy(inputFile.FullName, outRedlineFile.FullName, true);

        using (var doc = WordprocessingDocument.Open(outRedlineFile.FullName, true))
        {
            var editor = new DocxEditor(doc, sidecar, ops, logger);
            editor.ApplyOperations();

            // +++ THIS IS THE FIX +++
            // This runs *after* all edits are done, but *before* saving.
            // It fixes all Boolean, Integer, and duplicate/missing ID errors.
            Console.WriteLine("Applying final MS Word compliance sanitization...");
            DocxSanitizer.Sanitize(doc);
        } // The document is saved here when the 'using' block ends

        // --- Finalize Document (Optional) ---
        if (!string.IsNullOrEmpty(finalizeAction))
        {
            if (outFinalFile == null)
            {
                Console.Error.WriteLine("Error: --out-final is required when using --finalize.");
                context.ExitCode = 1;
                return;
            }
            
            Console.WriteLine($"Creating finalized document: {outFinalFile.FullName}");
            File.Copy(outRedlineFile.FullName, outFinalFile.FullName, true);
            using (var doc = WordprocessingDocument.Open(outFinalFile.FullName, true))
            {
                if (finalizeAction == "accept") DocxFinalizer.AcceptAll(doc);
                else if (finalizeAction == "reject") DocxFinalizer.RejectAll(doc);
            }
        }
        
        stopwatch.Stop();
        Console.WriteLine($"\n✅ Done! Process completed in {stopwatch.Elapsed.TotalSeconds:F2} seconds.");
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine($"\n❌ An unexpected error occurred: {ex.Message}");
        // Console.Error.WriteLine(ex.StackTrace); // Uncomment for full debug info
        context.ExitCode = 3;
    }
});

return await rootCommand.InvokeAsync(args);