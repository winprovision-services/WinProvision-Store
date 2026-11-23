using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using WinProvision.LiteralPolicy;
using WinProvision.Packages.Contracts;

namespace WinProvision.Modules.WinGet.Cli;

[DocumentedTable("https://github.com/microsoft/winget-cli/blob/v1.29.380/src/AppInstallerCLICore/Workflows/WorkflowBase.cpp#L1055-L1122")]
internal static partial class WinGetCliAmbiguousCandidates
{
    public static JsonElement? Read(string? output, PackageOperationRequest request)
    {
        string? id = request.PackageId ?? request.Options?.FirstOrDefault(option =>
            option.Name.Equals("id", StringComparison.OrdinalIgnoreCase))?.Value;
        if (string.IsNullOrWhiteSpace(output) || string.IsNullOrWhiteSpace(id))
            return null;

        // The identifier anchors the columns independently of the localized header and display width.
        var idColumn = new Regex(@"\s+" + Regex.Escape(id) + @"(?=\s|$)",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.RightToLeft);
        var candidates = new List<Candidate>();
        bool inTable = false;
        using var reader = new StringReader(output);
        while (reader.ReadLine() is { } line)
        {
            if (!inTable)
            {
                string separator = line.Trim();
                inTable = separator.Length >= 3 && separator.All(character => character == '-');
                continue;
            }

            Match match = idColumn.Match(line);
            if (!match.Success || string.IsNullOrWhiteSpace(line.AsSpan(0, match.Index).ToString()))
                break;

            string name = line[..match.Index].Trim();
            string source = line[(match.Index + match.Length)..].Trim();
            candidates.Add(new(name, match.Value.Trim(), source.Length == 0 ? request.Source : source));
        }

        return candidates.Count == 0 ? null : JsonSerializer.SerializeToElement(candidates, CandidateJson.Default.ListCandidate);
    }

    internal sealed record Candidate(string Name, string Id, string? Source);

    [JsonSerializable(typeof(List<Candidate>))]
    private sealed partial class CandidateJson : JsonSerializerContext;
}
