using System.Globalization;
using WinProvision.Core.Models;
using WinProvision.Core.Services;

namespace WinProvision.Store.Services;

internal sealed class ManualWinGetOffers
{
    private static readonly object Gate = new();
    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "WinProvisionStore", "manual-winget-offers.tsv");

    public int? Find(UpgradablePackage package)
    {
        lock (Gate)
        {
            var rows = Read();
            int? code = null;
            int removed = rows.RemoveAll(row =>
            {
                if (!MatchesPackage(row, package)) return false;
                if (row[3] != package.AvailableVersion) return true;
                if (row[2] == package.CurrentVersion
                    && int.TryParse(row[4], CultureInfo.InvariantCulture, out int parsed))
                    code = parsed;
                return false;
            });
            if (removed > 0) Write(rows);
            return code;
        }
    }

    public void Record(UpgradablePackage package, int code)
    {
        if (string.IsNullOrWhiteSpace(package.CurrentVersion) || string.IsNullOrWhiteSpace(package.AvailableVersion))
            return;
        lock (Gate)
        {
            var rows = Read();
            string[] entry = [package.Source, package.Id, package.CurrentVersion, package.AvailableVersion,
                code.ToString(CultureInfo.InvariantCulture)];
            if (entry.Any(field => field.IndexOfAny(['\t', '\r', '\n']) >= 0)) return;
            if (rows.Any(row => row.SequenceEqual(entry, StringComparer.OrdinalIgnoreCase))) return;
            rows.RemoveAll(row => MatchesPackage(row, package) && row[3] != package.AvailableVersion);
            rows.Add(entry);
            Write(rows);
        }
    }

    public static string Describe(UpgradablePackage package, int code) =>
        $"{package.Name}: {(unchecked((uint)code) == 0x8A150114u
            ? "o instalador não aceita atualização pelo WinGet" : "o WinGet rejeitou a oferta")} (0x{unchecked((uint)code):X8})";

    private static bool MatchesPackage(string[] row, UpgradablePackage package) =>
        string.Equals(row[0], package.Source, StringComparison.OrdinalIgnoreCase)
        && string.Equals(row[1], package.Id, StringComparison.OrdinalIgnoreCase);

    private static List<string[]> Read()
    {
        try
        {
            return File.ReadAllLines(FilePath).Select(line => line.Split('\t')).Where(row => row.Length == 5).ToList();
        }
        catch (FileNotFoundException) { return []; }
        catch (DirectoryNotFoundException) { return []; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            WinProvisionLog.Write($"Falha ao ler ofertas manuais WinGet: {ex.Message}");
            return [];
        }
    }

    private static void Write(List<string[]> rows)
    {
        string temporary = FilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllLines(temporary, rows.Select(row => string.Join('\t', row)));
            File.Move(temporary, FilePath, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            WinProvisionLog.Write($"Falha ao salvar ofertas manuais WinGet: {ex.Message}");
        }
        finally
        {
            try { File.Delete(temporary); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                WinProvisionLog.Write($"Falha ao limpar ofertas manuais WinGet: {ex.Message}");
            }
        }
    }
}
