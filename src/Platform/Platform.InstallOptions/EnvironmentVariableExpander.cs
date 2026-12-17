// Expansão de variáveis de ambiente portada de UniGetUI (InstallOptionsFactory._expandEnvironmentVariables) —
// Copyright (c) 2025 Martí Climent — MIT License. Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md.
using System.Text;

namespace WinProvision.Platform.InstallOptions;

/// <summary>
/// Expande variáveis de ambiente nos argumentos e locais personalizados. Por padrão só vale <c>&lt;VARIAVEL&gt;</c>,
/// que não existe em caminhos reais; <c>%VARIAVEL%</c> é opt-in porque pode expandir uma pasta cujo nome lembra uma variável.
/// </summary>
public static class EnvironmentVariableExpander
{
    public static string Expand(string? value, bool percentSyntax, Func<string, string?>? lookup = null)
    {
        if (string.IsNullOrEmpty(value))
            return value ?? string.Empty;

        lookup ??= Environment.GetEnvironmentVariable;
        return percentSyntax ? ExpandPercent(value, lookup) : ExpandAngle(value, lookup);
    }

    private static string ExpandPercent(string value, Func<string, string?> lookup)
    {
        if (!value.Contains('%'))
            return value;

        var result = new StringBuilder();
        var i = 0;
        while (i < value.Length)
        {
            if (value[i] == '%' && value.IndexOf('%', i + 1) is var end and > 0)
            {
                var name = value[(i + 1)..end];
                if (name.Length > 0 && lookup(name) is { } resolved)
                {
                    result.Append(resolved);
                    i = end + 1;
                    continue;
                }
            }

            result.Append(value[i]);
            i++;
        }

        return result.ToString();
    }

    private static string ExpandAngle(string value, Func<string, string?> lookup)
    {
        if (!value.Contains('<'))
            return value;

        var result = new StringBuilder();
        var i = 0;
        while (i < value.Length)
        {
            if (value[i] == '<' && value.IndexOf('>', i + 1) is var end && end > i + 1
                && lookup(value.Substring(i + 1, end - i - 1)) is { } resolved)
            {
                result.Append(resolved);
                i = end + 1;
                continue;
            }

            result.Append(value[i]);
            i++;
        }

        return result.ToString();
    }
}
