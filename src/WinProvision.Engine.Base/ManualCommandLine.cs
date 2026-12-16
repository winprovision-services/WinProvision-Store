using System.Text;
using WinProvision.Contracts.Operations;

namespace WinProvision.Engine.Base;

/// <summary>
/// Monta a linha de comando que o usuário roda à mão no PowerShell. Identificadores e argumentos vêm de catálogos e do
/// registro: tudo que o PowerShell interpretaria vai entre aspas simples, e caracteres de controle são recusados
/// (uma quebra de linha digitada no console executaria o comando sozinha).
/// </summary>
public static class ManualCommandLine
{
    public static OperationResult<string> Format(string program, IReadOnlyList<string> arguments)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(program);
        ArgumentNullException.ThrowIfNull(arguments);

        var line = new StringBuilder(program);
        foreach (var argument in arguments)
        {
            if (argument.Any(char.IsControl))
                return OperationResults.Fail<string>(OperationErrorCode.InvalidArgument,
                    "O comando manual não aceita quebras de linha nem outros caracteres de controle.");
            line.Append(' ').Append(Quote(argument));
        }

        return OperationResults.Ok(line.ToString());
    }

    private static string Quote(string value)
    {
        if (value.Length > 0 && value.All(c => char.IsAsciiLetterOrDigit(c) || "._-+:=/\\".Contains(c)))
            return value;

        // Aspas simples do PowerShell (inclusive as tipográficas) se escapam dobrando.
        var quoted = new StringBuilder("'");
        foreach (var c in value)
        {
            quoted.Append(c);
            if (c is '\'' or '\u2018' or '\u2019' or '\u201A' or '\u201B')
                quoted.Append(c);
        }

        return quoted.Append('\'').ToString();
    }
}
