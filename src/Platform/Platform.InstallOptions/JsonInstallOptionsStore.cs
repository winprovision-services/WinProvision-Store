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
            return ReadAll().GetValueOrDefault(Key(providerId, packageId)) ?? DefaultsFor(providerId);
    }

    public void Save(string providerId, string packageId, Options options)
    {
        ArgumentNullException.ThrowIfNull(options);
        lock (Gate)
        {
            var all = ReadAll();
            var key = Key(providerId, packageId);
            if (options == DefaultsFor(providerId))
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
