using System;
using System.CommandLine;
using System.Diagnostics;
using System.Text.Json;
using RealityAi;
using ApplyOps;
using DocumentFormat.OpenXml.Packaging;

// --- Main application logic ---

var inputOption = new Option<FileInfo>("--input", "-i") { Required = true, Description = "Bookmarked DOCX" };
var sidecarOption = new Option<FileInfo>("--sidecar", "-s") { Required = true, Description = "Bookmark index" };
var opsPathOption = new Option<string>("--ops", "-o") { Required = true, Description = "Operations file or directory" };
var outRedlineOption = new Option<FileInfo>("--out-redline", "-r") { Description = "New tracked DOCX" };
var dryRunOption = new Option<bool>("--dry-run") { Description = "Validate without writing a DOCX" };
var sourceOption = new Option<FileInfo?>("--source") { Description = "Original DOCX for validation" };
var logOption = new Option<FileInfo?>("--log", "-l") { Description = "JSONL log" };
var finalizeOption = new Option<string?>("--finalize") { Description = "Accept or reject revisions" };
finalizeOption.AcceptOnlyFromAmong("accept", "reject");
var outFinalOption = new Option<FileInfo?>("--out-final", "-f") { Description = "Finalized DOCX" };

var rootCommand = new RootCommand("C# OpenXML apply-ops tool");
rootCommand.Options.Add(inputOption);
rootCommand.Options.Add(sidecarOption);
rootCommand.Options.Add(opsPathOption);
rootCommand.Options.Add(outRedlineOption);
rootCommand.Options.Add(logOption);
rootCommand.Options.Add(finalizeOption);
rootCommand.Options.Add(outFinalOption);
rootCommand.Options.Add(dryRunOption);
rootCommand.Options.Add(sourceOption);

rootCommand.SetAction((ParseResult parseResult) =>
{
    var stopwatch = Stopwatch.StartNew();


    var inputFile = parseResult.GetValue(inputOption)!;
    var sidecarFile = parseResult.GetValue(sidecarOption)!;
    var opsPath = parseResult.GetValue(opsPathOption)!;
    var outRedlineFile = parseResult.GetValue(outRedlineOption);
    var dryRun = parseResult.GetValue(dryRunOption);
    var source = parseResult.GetValue(sourceOption);
    var logFile = parseResult.GetValue(logOption);
    var finalizeAction = parseResult.GetValue(finalizeOption);
    var outFinalFile = parseResult.GetValue(outFinalOption);
    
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
        return applied == 0 && logFile == null ? 2 : 0;
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine(ex.Message);
        return 3;
    }
});

return await rootCommand.Parse(args).InvokeAsync();
