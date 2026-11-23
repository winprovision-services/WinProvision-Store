using System.Text.Json;

namespace WinProvision.Core.Services;

#if WINDOWS
[WinRT.GeneratedBindableCustomProperty]
#endif
public sealed partial record IgnoredUpdateEntry(string AppId, string Version)
{
    public string? Source { get; init; }
    public string? InstalledVersion { get; init; }
}

public sealed class IgnoredUpdatesService
{
    private readonly string _filePath;
    private Dictionary<string, string> _ignored = new(StringComparer.OrdinalIgnoreCase);

    public IgnoredUpdatesService() : this(DefaultFilePath())
    {
    }

    internal IgnoredUpdatesService(string filePath)
    {
        _filePath = filePath;
        Load();
    }

    private static string DefaultFilePath() => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "WinProvision", "ignored-updates.json");

    private void Load()
    {
        if (!File.Exists(_filePath))
        {
            return;
        }

        try
        {
            string json = File.ReadAllText(_filePath);
            var data = WinProvision.Core.Services.AotJson.Deserialize<Dictionary<string, string>>(json, WinProvisionJsonOptions.Compact);
            if (data is not null)
            {
                _ignored = new Dictionary<string, string>(data, StringComparer.OrdinalIgnoreCase);
            }
        }
        catch (JsonException)
        {
            // Arquivo corrompido — melhor-esforço, começa do zero sem travar a tela de Atualizações.
        }
    }

    private void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_filePath)!);
            AtomicFile.WriteAllText(_filePath, WinProvision.Core.Services.AotJson.Serialize(_ignored, WinProvisionJsonOptions.Compact));
        }
        catch (IOException)
        {
            // Melhor-esforço, mesma filosofia do resto do app
        }
    }

    public IReadOnlyList<IgnoredUpdateEntry> GetIgnoredUpdates() => _ignored
        .Select(entry =>
        {
            string[] parts = entry.Key.Split('\u001f');
            return parts.Length == 3
                ? new IgnoredUpdateEntry(parts[1], entry.Value) { Source = parts[0], InstalledVersion = parts[2] }
                : new IgnoredUpdateEntry(entry.Key, entry.Value);
        })
        .OrderBy(entry => entry.AppId, StringComparer.OrdinalIgnoreCase)
        .ToArray();

    public void Ignore(string appId, string availableVersion)
    {
        _ignored[appId] = availableVersion;
        Save();
    }

    public void Unignore(string appId)
    {
        if (_ignored.Remove(appId))
        {
            Save();
        }
    }

    public void Ignore(string source, string appId, string installedVersion, string availableVersion) =>
        Ignore(OfferKey(source, appId, installedVersion), availableVersion);

    public void Unignore(IgnoredUpdateEntry entry) =>
        Unignore(entry.Source is null ? entry.AppId : OfferKey(entry.Source, entry.AppId, entry.InstalledVersion ?? ""));

    public bool IsIgnored(string source, string appId, string installedVersion, string availableVersion)
    {
        string prefix = $"{source}\u001f{appId}\u001f";
        string[] expired = _ignored.Where(entry => entry.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            && !string.Equals(entry.Value, availableVersion, StringComparison.OrdinalIgnoreCase))
            .Select(entry => entry.Key).ToArray();
        foreach (string key in expired) _ignored.Remove(key);
        if (expired.Length > 0) Save();
        return IsIgnored(OfferKey(source, appId, installedVersion), availableVersion) || IsIgnored(appId, availableVersion);
    }

    private static string OfferKey(string source, string appId, string installedVersion) =>
        $"{source}\u001f{appId}\u001f{installedVersion}";

    public bool IsIgnored(string appId, string availableVersion) =>
        _ignored.TryGetValue(appId, out string? ignoredVersion) &&
        (ignoredVersion == "*" || string.Equals(ignoredVersion, availableVersion, StringComparison.OrdinalIgnoreCase));
}
