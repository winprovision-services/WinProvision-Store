using System.Text;
using WinProvision.Contracts.Operations;

namespace WinProvision.Core.Tools;

/// <summary>Problema achado em uma ferramenta de <c>Tools/</c>: ausente ou com hash diferente do declarado e fixado.</summary>
public sealed record ToolIntegrityIssue(string Tool, bool Corrupted, string Message);

/// <summary>Resultado da verificação: ferramentas conferidas e problemas achados.</summary>
public sealed record ToolIntegrityReport(IReadOnlyList<string> Verified, IReadOnlyList<ToolIntegrityIssue> Issues)
{
    public bool Passed => Issues.Count == 0;

    public string ToText()
    {
        var text = new StringBuilder();
        foreach (var issue in Issues)
            text.Append(issue.Corrupted ? "Alterada: " : "Ausente: ").Append(issue.Tool).Append(" — ").AppendLine(issue.Message);
        return text.ToString().TrimEnd();
    }
}

/// <summary>
/// Confere as ferramentas de <c>Tools/</c> pelo <see cref="IToolLocator"/> (binário presente, SHA-256 do
/// <c>tool.json</c> e do pin compilado). Equivale ao <c>IntegrityTester</c> do UniGetUI para o que o WinProvision empacota.
/// </summary>
public static class ToolIntegrityChecker
{
    /// <param name="expected">Ferramentas que devem existir nesta arquitetura (as que têm pin para o runtime).</param>
    public static async Task<ToolIntegrityReport> CheckAsync(
        IToolLocator tools, IEnumerable<string> expected, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(tools);
        ArgumentNullException.ThrowIfNull(expected);

        var verified = new List<string>();
        var issues = new List<ToolIntegrityIssue>();
        foreach (var name in expected)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var result = await tools.ResolveAsync(name, cancellationToken).ConfigureAwait(false);
            if (result.IsSuccess)
                verified.Add(name);
            else
                issues.Add(new ToolIntegrityIssue(name, result.ErrorCode != OperationErrorCode.ProviderUnavailable, result.Message ?? "falha sem detalhe."));
        }

        return new ToolIntegrityReport(verified, issues);
    }

    /// <summary>Ferramentas obrigatórias que têm hash fixado para a arquitetura em uso.</summary>
    public static IReadOnlyList<string> ExpectedFor(string runtimeId, IReadOnlyDictionary<string, string> pins) =>
        [.. ToolCatalog.Required.Where(name => pins.ContainsKey($"{name}/{runtimeId}"))];
}
