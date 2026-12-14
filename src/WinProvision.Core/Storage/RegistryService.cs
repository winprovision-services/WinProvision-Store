using Microsoft.Win32;

namespace WinProvision.Core.Storage;

/// <summary>
/// Abstraction over Windows Registry access so modules remain testable without mutating host state.
/// </summary>
public interface IRegistryService
{
    string? GetString(RegistryHive hive, string subKey, string valueName, RegistryView view = RegistryView.Default);
    void SetString(RegistryHive hive, string subKey, string valueName, string value, RegistryView view = RegistryView.Default);
    void SetDWord(RegistryHive hive, string subKey, string valueName, int value, RegistryView view = RegistryView.Default);
    IReadOnlyList<string> GetSubKeyNames(RegistryHive hive, string subKey, RegistryView view = RegistryView.Default);
}

public sealed class WindowsRegistryService : IRegistryService
{
    public string? GetString(RegistryHive hive, string subKey, string valueName, RegistryView view = RegistryView.Default)
    {
        using var baseKey = RegistryKey.OpenBaseKey(hive, view);
        using var key = baseKey.OpenSubKey(subKey, writable: false);
        return key?.GetValue(valueName)?.ToString();
    }

    public void SetString(RegistryHive hive, string subKey, string valueName, string value, RegistryView view = RegistryView.Default)
    {
        using var baseKey = RegistryKey.OpenBaseKey(hive, view);
        using var key = baseKey.CreateSubKey(subKey, writable: true)
            ?? throw new InvalidOperationException($"Unable to open or create registry key '{subKey}'.");
        key.SetValue(valueName, value, RegistryValueKind.String);
    }

    public void SetDWord(RegistryHive hive, string subKey, string valueName, int value, RegistryView view = RegistryView.Default)
    {
        using var baseKey = RegistryKey.OpenBaseKey(hive, view);
        using var key = baseKey.CreateSubKey(subKey, writable: true)
            ?? throw new InvalidOperationException($"Unable to open or create registry key '{subKey}'.");
        key.SetValue(valueName, value, RegistryValueKind.DWord);
    }

    public IReadOnlyList<string> GetSubKeyNames(RegistryHive hive, string subKey, RegistryView view = RegistryView.Default)
    {
        using var baseKey = RegistryKey.OpenBaseKey(hive, view);
        using var key = baseKey.OpenSubKey(subKey, writable: false);
        return key?.GetSubKeyNames() ?? [];
    }
}
