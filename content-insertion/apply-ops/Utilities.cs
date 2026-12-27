using ApplyOps.Models;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ApplyOps;

public static class Utilities
{
    private static readonly JsonSerializerOptions _jsonOptions = new() { PropertyNameCaseInsensitive = true, AllowTrailingCommas = true, ReadCommentHandling = JsonCommentHandling.Skip, Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) } };

    public static SidecarFile LoadSidecar(string path)
    {
        var content = File.ReadAllText(path);
        return JsonSerializer.Deserialize<SidecarFile>(content, _jsonOptions) ?? throw new InvalidOperationException($"Failed to deserialize sidecar file: {path}");
    }
    
    public static OpsFile LoadOps(string path)
    {
        if (File.Exists(path)) return LoadOpsFromFile(path);
        if (Directory.Exists(path)) return LoadOpsFromDirectory(path);
        throw new FileNotFoundException($"Ops path not found: {path}");
    }

    private static OpsFile LoadOpsFromFile(string filePath)
    {
        var content = File.ReadAllText(filePath);
        return JsonSerializer.Deserialize<OpsFile>(content, _jsonOptions) ?? throw new InvalidOperationException($"Failed to deserialize ops file: {filePath}");
    }

    private static OpsFile LoadOpsFromDirectory(string directoryPath)
    {
        Console.WriteLine($"Loading all ops files from directory: {directoryPath}");
        var allOps = new List<Operation>();
        OpMeta? meta = null;
        var jsonFiles = Directory.GetFiles(directoryPath, "*.json").OrderBy(f => f).ToList();

        if (!jsonFiles.Any()) throw new InvalidOperationException($"No .json files found in directory {directoryPath}");

        foreach (var file in jsonFiles)
        {
            var singleOpsFile = LoadOpsFromFile(file);
            if (singleOpsFile?.Ops != null)
            {
                allOps.AddRange(singleOpsFile.Ops);
                if (meta == null && singleOpsFile.Meta != null) meta = singleOpsFile.Meta;
            }
        }
        return new OpsFile { Ops = allOps, Meta = meta };
    }
}

public class OperationLogger
{
    public List<LogEntry> Entries { get; } = new();

    public void Log(LogEntry entry, System.Diagnostics.Stopwatch stopwatch)
    {
        entry.DurationMs = stopwatch.ElapsedMilliseconds;
        Entries.Add(entry);
    }

    public void WriteLog(string? path)
    {
        if (string.IsNullOrEmpty(path)) return;
        var options = new JsonSerializerOptions { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };
        using var log = new StreamWriter(File.Open(path, FileMode.CreateNew, FileAccess.Write));
        foreach (var entry in Entries) log.WriteLine(JsonSerializer.Serialize(entry, options));
    }
}

