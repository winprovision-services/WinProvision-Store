using System.Globalization;

namespace WinProvision.Contracts.Packages;

/// <summary>Leitura da data de lançamento informada pelos provedores e regra da idade mínima das atualizações.</summary>
public static class ReleaseDates
{
    /// <summary>Interpreta ISO 8601 (WinGet) e data com hora (PowerShell Gallery); texto vazio ou inválido devolve nulo.</summary>
    public static DateTimeOffset? Parse(string? text) =>
        !string.IsNullOrWhiteSpace(text)
        && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed)
            ? parsed
            : null;

    /// <summary>
    /// A atualização tem a idade mínima? Sem mínimo ou sem data de lançamento, sim: o filtro só age sobre o que o
    /// provedor informa.
    /// </summary>
    public static bool IsOldEnough(DateTimeOffset? released, int minimumDays, DateTimeOffset now) =>
        minimumDays <= 0 || released is not { } date || date <= now - TimeSpan.FromDays(minimumDays);
}
