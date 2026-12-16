// Opções de instalação salvas por pacote (equivalente enxuto ao InstallOptionsFactory do UniGetUI, MIT — Martí Climent).
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WinProvision.Gui.Shared.Models;

[JsonSerializable(typeof(Dictionary<string, PackageInstallOptions>))]
internal sealed partial class InstallOptionsJsonContext : JsonSerializerContext;

public static class InstallOptionsStore
{
    private static readonly object Sync = new();

    /// <summary>Arquivo de opções; os testes podem apontar para outro lugar.</summary>
    public static string FilePath { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WinProvision", "install-options.json");

    public static PackageInstallOptions Load(PackageRow package)
    {
        ArgumentNullException.ThrowIfNull(package);
        lock (Sync)
            return ReadAll().GetValueOrDefault(Key(package)) ?? DefaultsFor(package);
    }

    /// <summary>Grava as opções do pacote; as padrão removem a entrada. Administrador e remover dados não são salvos.</summary>
    public static void Save(PackageRow package, PackageInstallOptions options)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(options);
        lock (Sync)
        {
            var all = ReadAll();
            var stored = options with { RunElevated = false, RemoveData = false };
            if (stored == DefaultsFor(package))
            {
                if (!all.Remove(Key(package)))
                    return;
            }
            else
            {
                all[Key(package)] = stored;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(all, InstallOptionsJsonContext.Default.DictionaryStringPackageInstallOptions));
        }
    }

    private static PackageInstallOptions DefaultsFor(PackageRow package) =>
        ManagerPreferencesStore.Get(package.Identity.ProviderId).InstallDefaults ?? PackageInstallOptions.Default;

    private static string Key(PackageRow package) => package.Identity.ProviderId + "|" + package.Id;

    private static Dictionary<string, PackageInstallOptions> ReadAll()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize(File.ReadAllText(FilePath), InstallOptionsJsonContext.Default.DictionaryStringPackageInstallOptions) ?? [];
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
        }

        return [];
    }
}
