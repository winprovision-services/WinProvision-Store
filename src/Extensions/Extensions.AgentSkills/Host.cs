// Adaptador: implementa, só no que o código portado usa, os serviços do UniGetUI.Core.
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using WinProvision.Core.Diagnostics;

namespace WinProvision.Extensions.AgentSkills;

internal static class Logger
{
    public static void Debug(object message) => AppLog.Debug(message.ToString() ?? "", "agent-skills");

    public static void Warn(object message) => AppLog.Warn(message.ToString() ?? "", "agent-skills");
}

internal static class CoreData
{
    public static string VersionName => typeof(CoreData).Assembly.GetName().Version?.ToString(3) ?? "1.0.0";

    public static string UserAgentString => "WinProvision/" + VersionName;

    public static string UniGetUIUserConfigurationDirectory { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WinProvision", "AgentSkills");

    public static string UniGetUICacheDirectory_Data => Path.Combine(UniGetUIUserConfigurationDirectory, "Cache");
}

internal static class SecureGHTokenManager
{
    // Fontes privadas do GitHub usam as variáveis de ambiente que o git/gh já respeitam.
    public static string? GetToken() => Environment.GetEnvironmentVariable("GITHUB_TOKEN");
}

internal static partial class CoreTools
{
    public static string Translate(string text) => Translations.GetValueOrDefault(text, text);

    public static string Translate(string text, params object?[] args) =>
        string.Format(CultureInfo.CurrentCulture, Translate(text), args);

    public static HttpClientHandler GenericHttpClientParameters => new() { AutomaticDecompression = System.Net.DecompressionMethods.All };

    public static Tuple<bool, string> Which(string command)
    {
        var path = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Select(folder => Path.Combine(folder.Trim('"'), command))
            .FirstOrDefault(File.Exists);
        return new(path is not null, path ?? "");
    }

    public static string FormatAsName(string id)
    {
        var name = id.Replace('-', ' ').Replace('_', ' ').Split('/')[^1].Split(':')[0];
        return CultureInfo.InvariantCulture.TextInfo.ToTitleCase(name);
    }
}

[JsonSerializable(typeof(Dictionary<string, string>))]
[JsonSerializable(typeof(List<string>))]
internal sealed partial class HostJsonContext : JsonSerializerContext;

/// <summary>Preferências da extensão: um arquivo por chave, como o <c>Settings</c> do UniGetUI.</summary>
internal static class Settings
{
    public enum K
    {
        SkillsSources,
        SkillsTargetAgents,
        SkillsShDiscoveryEnabled,
        SkillsNotionCliVersion,
    }

    private static readonly Lock Gate = new();

    public static string ResolveKey(K key) => key.ToString();

    private static string FileOf(string key) => Path.Combine(CoreData.UniGetUIUserConfigurationDirectory, key);

    public static bool Get(K key) => File.Exists(FileOf(ResolveKey(key)));

    public static void Set(K key, bool value) => Write(ResolveKey(key), value ? "" : null);

    public static string GetValue(K key) => Read(ResolveKey(key)) ?? "";

    public static void SetValue(K key, string value) => Write(ResolveKey(key), value.Length == 0 ? null : value);

    public static List<T>? GetList<T>(string key)
    {
        try
        {
            return Read(key) is { } json
                ? JsonSerializer.Deserialize(json, HostJsonContext.Default.ListString) as List<T>
                : null;
        }
        catch (JsonException ex)
        {
            Logger.Warn($"Preferência ilegível ({key}): {ex.Message}");
            return null;
        }
    }

    public static void SetList(string key, List<string> values) =>
        Write(key, JsonSerializer.Serialize(values, HostJsonContext.Default.ListString));

    public static void AddToList(string key, string value)
    {
        lock (Gate)
            SetList(key, [.. GetList<string>(key) ?? [], value]);
    }

    private static string? Read(string key)
    {
        lock (Gate)
            return File.Exists(FileOf(key)) ? File.ReadAllText(FileOf(key)) : null;
    }

    private static void Write(string key, string? content)
    {
        lock (Gate)
        {
            if (content is null)
            {
                File.Delete(FileOf(key));
                return;
            }

            Directory.CreateDirectory(CoreData.UniGetUIUserConfigurationDirectory);
            File.WriteAllText(FileOf(key), content);
        }
    }
}
