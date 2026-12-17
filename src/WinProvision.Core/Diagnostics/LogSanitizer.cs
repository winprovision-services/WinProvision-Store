using System.Text.RegularExpressions;

namespace WinProvision.Core.Diagnostics;

/// <summary>
/// Remove credenciais e caminhos de usuário de qualquer texto antes de exibir ou exportar: atribuições do tipo
/// <c>token=…</c>/<c>password: …</c>, <c>Bearer …</c>, tokens do GitHub e <c>C:\Users\&lt;nome&gt;</c> (vira <c>%USERPROFILE%</c>).
/// Expressões compiladas na geração de código (<c>GeneratedRegex</c>), sem reflexão, compatíveis com NativeAOT.
/// </summary>
public static partial class LogSanitizer
{
    public const string Redacted = "***";
    public const string UserProfileToken = "%USERPROFILE%";

    private static volatile string? _hiddenUserName;

    /// <summary>Nome de usuário trocado por <c>****</c> (preferência <c>logs.redactUsername</c>); nulo desliga.</summary>
    public static string? HiddenUserName
    {
        get => _hiddenUserName;
        set => _hiddenUserName = string.IsNullOrWhiteSpace(value) ? null : value;
    }

    public static string Sanitize(string text)
    {
        if (string.IsNullOrEmpty(text))
            return text;

        var result = SecretAssignment().Replace(text, "$1$2" + Redacted);
        result = BearerToken().Replace(result, "Bearer " + Redacted);
        result = GitHubToken().Replace(result, Redacted);
        result = UserProfilePath().Replace(result, UserProfileToken);

        // Só o nome inteiro: um usuário "ana" não pode apagar parte de "banana".
        return HiddenUserName is { } name
            ? Regex.Replace(result, $@"(?<![\p{{L}}\p{{N}}]){Regex.Escape(name)}(?![\p{{L}}\p{{N}}])", "****",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)
            : result;
    }

    // "Authorization" fica de fora de propósito: com "Authorization: Bearer x" a regra genérica consumiria só o
    // esquema ("Bearer") e deixaria o token exposto; essa forma é tratada por BearerToken().
    [GeneratedRegex("""(?i)\b(token|password|passwd|pwd|secret|api[_-]?key|access[_-]?key|credentials?|cookie)(\s*[=:]\s*)("[^"]*"|'[^']*'|[^\s,;|"'&]+)""")]
    private static partial Regex SecretAssignment();

    [GeneratedRegex("""(?i)\bBearer\s+[A-Za-z0-9\-._~+/]+=*""")]
    private static partial Regex BearerToken();

    [GeneratedRegex("""\b(?:gh[pousr]_[A-Za-z0-9]{20,}|github_pat_[A-Za-z0-9_]{20,})\b""")]
    private static partial Regex GitHubToken();

    // Aceita uma ou duas barras: o relatório do doctor é JSON, onde cada "\" vem escapado como "\\".
    [GeneratedRegex("""(?i)[A-Za-z]:\\{1,2}Users\\{1,2}[^\\\s"'|;,]+""")]
    private static partial Regex UserProfilePath();
}
