// Preferências por gerenciador (equivalente aos dicionários DisabledManagers/DisabledPackageManagerNotifications e às
// opções padrão de instalação do UniGetUI, MIT — Martí Climent).
using WinProvision.Contracts.Packages;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WinProvision.Gui.Shared.Models;

public sealed record ManagerPreferences
{
    public bool Disabled { get; set; }

    public bool IgnoreNotifications { get; set; }

    /// <summary>Só para o WinGet: usar o <c>pinget.exe</c> nas operações.</summary>
    public bool UsePinget { get; set; }

    /// <summary>Opções usadas nos pacotes deste gerenciador que não têm opções próprias.</summary>
    public InstallOptions? InstallDefaults { get; set; }
}

[JsonSerializable(typeof(Dictionary<string, ManagerPreferences>))]
internal sealed partial class ManagerPreferencesJsonContext : JsonSerializerContext;

public static class ManagerPreferencesStore
{
    private static readonly object Sync = new();
    private static Dictionary<string, ManagerPreferences>? _cache;
    private static string _filePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WinProvision", "managers.json");

    /// <summary>Arquivo de preferências; os testes podem apontar para outro lugar.</summary>
    public static string FilePath
    {
        get => _filePath;
        set
        {
            lock (Sync)
            {
                _filePath = value;
                _cache = null;
            }
        }
    }

    public static ManagerPreferences Get(string providerId)
    {
        lock (Sync)
            return ReadAll().GetValueOrDefault(providerId) ?? new ManagerPreferences();
    }

    public static void Update(string providerId, Func<ManagerPreferences, ManagerPreferences> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        lock (Sync)
        {
            var all = ReadAll();
            all[providerId] = change(Get(providerId));
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
                File.WriteAllText(FilePath, JsonSerializer.Serialize(all, ManagerPreferencesJsonContext.Default.DictionaryStringManagerPreferences));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // A escolha continua valendo nesta sessão.
            }
        }
    }

    private static Dictionary<string, ManagerPreferences> ReadAll()
    {
        if (_cache is not null)
            return _cache;

        try
        {
            if (File.Exists(FilePath))
                _cache = JsonSerializer.Deserialize(File.ReadAllText(FilePath), ManagerPreferencesJsonContext.Default.DictionaryStringManagerPreferences);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
        }

        return _cache ??= new Dictionary<string, ManagerPreferences>(StringComparer.OrdinalIgnoreCase);
    }
}
