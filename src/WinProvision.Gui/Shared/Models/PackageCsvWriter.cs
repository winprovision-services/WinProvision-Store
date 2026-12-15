// Exportação CSV da lista de pacotes (BLOCO-33). Escrito para o WinProvision.
using System.Text;

namespace WinProvision.Gui.Shared.Models;

public static class PackageCsvWriter
{
    private const string Header = "Nome,ID,Versão,Nova versão,Fonte,Provedor";

    /// <summary>Monta o CSV (cabeçalho e uma linha por pacote). Campos com vírgula, aspas ou quebra de linha são escapados.</summary>
    public static string Build(IEnumerable<PackageRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);

        var builder = new StringBuilder(Header).Append("\r\n");
        foreach (var row in rows)
        {
            builder
                .Append(Field(row.Name)).Append(',')
                .Append(Field(row.Id)).Append(',')
                .Append(Field(row.Version)).Append(',')
                .Append(Field(row.NewVersionString)).Append(',')
                .Append(Field(row.Source.Name)).Append(',')
                .Append(Field(row.Identity.ProviderId))
                .Append("\r\n");
        }

        return builder.ToString();
    }

    private static string Field(string value)
    {
        // Texto de feeds é não confiável: valores que começam com fórmula ganham apóstrofo para não executar no Excel.
        if (value.Length > 0 && "=+-@\t\r".Contains(value[0], StringComparison.Ordinal))
            value = "'" + value;

        if (value.IndexOfAny([',', '"', '\r', '\n']) < 0)
            return value;

        return "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
    }
}
