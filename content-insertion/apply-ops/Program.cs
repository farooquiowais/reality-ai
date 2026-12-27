using System;
using System.CommandLine;
using System.Diagnostics;
using System.Text.Json;
using RealityAi;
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
    description: "New DOCX file with tracked changes (required unless --dry-run).");

var dryRunOption = new Option<bool>("--dry-run", "Simulate edits and validate without writing a DOCX.");
var sourceOption = new Option<FileInfo?>("--source", "Original DOCX for stale-input and schema checks.");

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
rootCommand.AddOption(dryRunOption);
rootCommand.AddOption(sourceOption);

rootCommand.SetHandler((context) =>
{
    var stopwatch = Stopwatch.StartNew();
    var parseResult = context.ParseResult;

    var inputFile = parseResult.GetValueForOption(inputOption)!;
    var sidecarFile = parseResult.GetValueForOption(sidecarOption)!;
    var opsPath = parseResult.GetValueForOption(opsPathOption)!;
    var outRedlineFile = parseResult.GetValueForOption(outRedlineOption);
    var dryRun = parseResult.GetValueForOption(dryRunOption);
    var source = parseResult.GetValueForOption(sourceOption);
    var logFile = parseResult.GetValueForOption(logOption);
    var finalizeAction = parseResult.GetValueForOption(finalizeOption);
    var outFinalFile = parseResult.GetValueForOption(outFinalOption);
    
    var logger = new OperationLogger();

    try
    {
        // --- Load Inputs ---
        var sidecar = Utilities.LoadSidecar(sidecarFile.FullName);
        var ops = Utilities.LoadOps(opsPath);

        if (!dryRun && outRedlineFile == null) throw new ArgumentException("--out-redline is required.");
        if (finalizeAction != null && (outFinalFile == null || dryRun))
            throw new ArgumentException("--finalize requires --out-final and a real redline.");
        if (source != null && Story.Digest(source.FullName) != sidecar.SourceSha256)
            throw new InvalidDataException("Original has changed or sidecar is stale. Read the DOCX again.");
        if (sidecar.BookmarkedSha256 != null && Story.Digest(inputFile.FullName) != sidecar.BookmarkedSha256)
            throw new InvalidDataException("Bookmarked DOCX and sidecar do not match. Read the DOCX again.");
        if (ops.Ops.Count == 0) throw new ArgumentException("Specify at least one operation.");

        var checks = new SchemaCheck(source?.FullName ?? inputFile.FullName);
        using var staging = new MemoryStream();
        using (var input = inputFile.OpenRead()) input.CopyTo(staging);
        staging.Position = 0;
        using (var doc = WordprocessingDocument.Open(staging, true))
        {
            var editor = new DocxEditor(doc, sidecar, ops, logger);
            editor.ApplyOperations();
        }
        var outputErrors = checks.Verify(staging);
        var applied = logger.Entries.Count(e => e.Status == "applied");
        if (dryRun)
            foreach (var entry in logger.Entries.Where(e => e.Status == "applied")) entry.Status = "would_apply";
        logger.WriteLog(logFile?.FullName);
        if (!dryRun && applied > 0)
        {
            using (var output = outRedlineFile!.Open(FileMode.CreateNew, FileAccess.Write)) staging.WriteTo(output);
            if (finalizeAction != null)
            {
                staging.Position = 0;
                using (var doc = WordprocessingDocument.Open(staging, true)) DocxFinalizer.Finish(doc, finalizeAction == "accept");
                checks.Verify(staging);
                using var final = outFinalFile!.Open(FileMode.CreateNew, FileAccess.Write);
                staging.WriteTo(final);
            }
        }
        Console.WriteLine(JsonSerializer.Serialize(new {
            dryRun, accepted = applied, rejected = ops.Ops.Count - applied,
            validation = new { inputErrors = checks.Existing, outputErrors },
            elapsedMs = stopwatch.ElapsedMilliseconds, peakBytes = Process.GetCurrentProcess().PeakWorkingSet64
        }));
        if (applied == 0 && logFile == null) context.ExitCode = 2;
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine(ex.Message);
        context.ExitCode = 3;
    }
});

return await rootCommand.InvokeAsync(args);
