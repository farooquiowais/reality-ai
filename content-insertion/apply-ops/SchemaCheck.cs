using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Validation;

namespace ApplyOps;

// Compare against the input: some producers emit existing schema errors. Never
// silently "fix" unrelated field values or renumber paired revision ranges.
internal sealed class SchemaCheck
{
    private readonly record struct Finding(string? Part, string Id, string Description);
    private readonly Dictionary<Finding, int> baseline;
    public int Existing => baseline.Values.Sum();

    public SchemaCheck(string source)
    {
        using var doc = WordprocessingDocument.Open(source, false);
        baseline = Findings(doc);
    }

    private static Dictionary<Finding, int> Findings(WordprocessingDocument doc)
    {
        const int limit = 5000;
        var validator = new OpenXmlValidator(FileFormatVersions.Office2021) { MaxNumberOfErrors = limit };
        var errors = validator.Validate(doc).ToList();
        if (errors.Count >= limit) throw new InvalidDataException("Open XML validation exceeded its error limit.");
        return errors.GroupBy(e => new Finding(e.Part?.Uri.ToString(), e.Id, e.Description))
            .ToDictionary(g => g.Key, g => g.Count());
    }

    public int Verify(MemoryStream data)
    {
        data.Position = 0;
        using var doc = WordprocessingDocument.Open(data, false);
        var after = Findings(doc);
        foreach (var (finding, count) in after)
            if (count > baseline.GetValueOrDefault(finding))
                throw new InvalidDataException($"New Open XML error in {finding.Part}: {finding.Id}.");
        return after.Values.Sum();
    }
}
