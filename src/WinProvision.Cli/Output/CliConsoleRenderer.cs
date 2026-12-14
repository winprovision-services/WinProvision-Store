namespace WinProvision.Cli.Output;

/// <summary>Saída humana: tabela para pacotes, linhas curtas para o resto. Texto puro, sem ANSI.</summary>
public static class CliConsoleRenderer
{
    private static readonly string[] PackageHeaders = ["Provedor", "Id", "Nome", "Versão", "Disponível"];

    public static void Write(TextWriter output, TextWriter error, CliEnvelope envelope)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);
        ArgumentNullException.ThrowIfNull(envelope);

        var packages = envelope.Items.Where(item => item.Kind == "package").ToList();
        if (packages.Count > 0)
            WritePackageTable(output, packages);

        foreach (var item in envelope.Items.Where(item => item.Kind != "package"))
            output.WriteLine(Line(item));

        var succeeded = envelope.ExitCode == ExitCodes.Success;
        if (envelope.Message is { Length: > 0 } message)
            (succeeded ? output : error).WriteLine(message);

        var label = succeeded ? "aviso" : "erro";
        foreach (var failure in envelope.Failures)
            error.WriteLine($"{label}: {failure.Provider}: {failure.Message} ({failure.ErrorCode})");
    }

    private static void WritePackageTable(TextWriter output, List<CliItem> packages)
    {
        var rows = packages
            .Select(item => new[] { item.Provider ?? string.Empty, item.Id ?? string.Empty, item.Name ?? string.Empty, item.Version ?? string.Empty, item.Available ?? string.Empty })
            .ToList();

        var widths = new int[PackageHeaders.Length];
        for (var column = 0; column < PackageHeaders.Length; column++)
        {
            var longest = rows.Count == 0 ? 0 : rows.Max(row => row[column].Length);
            widths[column] = Math.Max(PackageHeaders[column].Length, longest);
        }

        output.WriteLine(FormatRow(PackageHeaders, widths));
        foreach (var row in rows)
            output.WriteLine(FormatRow(row, widths));
    }

    private static string FormatRow(string[] cells, int[] widths)
    {
        var last = cells.Length - 1;
        var parts = new string[cells.Length];
        for (var column = 0; column < cells.Length; column++)
            parts[column] = column == last ? cells[column] : cells[column].PadRight(widths[column]);

        return string.Join("  ", parts).TrimEnd();
    }

    private static string Line(CliItem item) =>
        string.Join("  ", new[] { item.Id, item.Name, item.Version, item.Available, item.Status, item.Detail }
            .Where(value => !string.IsNullOrEmpty(value)));
}
