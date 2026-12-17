// Armazenamento e herança portados de UniGetUI InstallOptionsFactory — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md.
using System.Text.Json;
using System.Text.Json.Serialization;
using WinProvision.Contracts.Packages;

namespace WinProvision.Platform.InstallOptions;

using Options = WinProvision.Contracts.Packages.InstallOptions;

internal sealed record ManagerEntry(Options? InstallDefaults);

[JsonSerializable(typeof(Dictionary<string, Options>))]
[JsonSerializable(typeof(Dictionary<string, ManagerEntry>))]
internal sealed partial class InstallOptionsJsonContext : JsonSerializerContext;

/// <summary>
/// Opções por pacote num JSON único (<c>provedor|id</c>); o padrão de cada gerenciador é lido, sem escrita, do
/// arquivo de preferências dos gerenciadores (<c>InstallDefaults</c>). Os caminhos são funções para os testes da GUI
/// poderem redirecioná-los.
/// </summary>
public sealed class JsonInstallOptionsStore(Func<string> filePath, Func<string> managerDefaultsPath) : IInstallOptionsStore
{
    private static readonly Lock Gate = new();

    public Options Load(string providerId, string packageId)
    {
        lock (Gate)
        {
            var own = ReadAll().GetValueOrDefault(Key(providerId, packageId));
            if (own is null)
                return DefaultsFor(providerId);

            // Seguindo o padrão, só o que é próprio do pacote (atualizações) continua valendo.
            return own.FollowDefaults != true ? own : DefaultsFor(providerId) with
            {
                FollowDefaults = true,
                AutoUpdate = own.AutoUpdate,
                SkipMinorUpdates = own.SkipMinorUpdates,
                SkipMinorUpdatesLevel = own.SkipMinorUpdatesLevel,
                SkipMajorUpdates = own.SkipMajorUpdates,
            };
        }
    }

    /// <summary>As opções gravadas do pacote, mesmo que ele siga o padrão; nulo sem entrada.</summary>
    public Options? LoadOwn(string providerId, string packageId)
    {
        lock (Gate)
            return ReadAll().GetValueOrDefault(Key(providerId, packageId));
    }

    /// <summary>O padrão do gerenciador.</summary>
    public Options LoadDefaults(string providerId)
    {
        lock (Gate)
            return DefaultsFor(providerId);
    }

    /// <summary>Pacotes marcados para atualização automática.</summary>
    public IReadOnlyList<(string ProviderId, string PackageId)> ListAutoUpdate()
    {
        lock (Gate)
        {
            return ReadAll()
                .Where(pair => pair.Value.AutoUpdate && pair.Key.Contains('|', StringComparison.Ordinal))
                .Select(pair => pair.Key.Split('|', 2))
                .Select(parts => (parts[0], parts[1]))
                .ToList();
        }
    }

    /// <summary>Tira a marca de atualização automática, mantendo as demais opções do pacote.</summary>
    public void Unmark(string providerId, string packageId)
    {
        if (LoadOwn(providerId, packageId) is { } own)
            Save(providerId, packageId, own with { AutoUpdate = false });
    }

    public void Save(string providerId, string packageId, Options options)
    {
        ArgumentNullException.ThrowIfNull(options);
        lock (Gate)
        {
            var all = ReadAll();
            var key = Key(providerId, packageId);
            var defaults = DefaultsFor(providerId);
            if (options.FollowDefaults == true ? options with { FollowDefaults = defaults.FollowDefaults } == defaults : options == defaults)
            {
                if (!all.Remove(key))
                    return;
            }
            else
            {
                all[key] = options;
            }

            var path = filePath();
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, JsonSerializer.Serialize(all, InstallOptionsJsonContext.Default.DictionaryStringInstallOptions));
        }
    }

    private static string Key(string providerId, string packageId) => providerId + "|" + packageId;

    private Options DefaultsFor(string providerId)
    {
        var managers = Read(managerDefaultsPath(), InstallOptionsJsonContext.Default.DictionaryStringManagerEntry);
        var entry = managers?.FirstOrDefault(pair => string.Equals(pair.Key, providerId, StringComparison.OrdinalIgnoreCase)).Value;
        return entry?.InstallDefaults ?? Options.Default;
    }

    private Dictionary<string, Options> ReadAll() =>
        Read(filePath(), InstallOptionsJsonContext.Default.DictionaryStringInstallOptions) ?? [];

    private static T? Read<T>(string path, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> type) where T : class
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize(File.ReadAllText(path), type) : null;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
