using System.Text.Json.Serialization;

namespace ApplyOps.Models;

// --- Main File Structures ---
public class SidecarFile
{
    public required Dictionary<string, TargetLocation> Index { get; set; }
    public string? BookmarkedSha256 { get; set; }
    public string? SourceSha256 { get; set; }
}
public class OpsFile { public List<Operation> Ops { get; set; } = new(); public OpMeta? Meta { get; set; } }

// --- Operation Details ---
public class Operation
{
    public required string Id { get; set; }
    public required OperationType Type { get; set; }
    public string? NewText { get; set; }
    public string? Text { get; set; }
    public string? Comment { get; set; }
    public string? Position { get; set; }
    public CommentScope? Scope { get; set; }
    public Match? Match { get; set; }
}

public class OpMeta { public string? Author { get; set; } public string? Reason { get; set; } }
public record TargetLocation(string Kind, int SectionIndex, int ParagraphIndex,
    string? Part, string? Region, RealityAi.Cell[]? Cells);
public class Match { public required string Text { get; set; } public int Occurrence { get; set; } = 1; }

// --- Enums for Operation Types ---
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum OperationType { REWRITE_PARAGRAPH, INSERT, DELETE_PARAGRAPH, COMMENT }
public enum InsertPosition { before, after }
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum CommentScope { paragraph, span }

// --- Logging Structure ---
public class LogEntry
{
    public int Index { get; init; }
    public string Id { get; set; } = "";
    public OperationType Type { get; set; }
    public string Status { get; set; } = "rejected";
    public string? Reason { get; set; }
    public object? ResolvedTarget { get; set; }
    public object? DiffStats { get; set; }
    public long DurationMs { get; set; }
}

