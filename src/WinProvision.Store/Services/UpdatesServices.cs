using WinProvision.Core.Services;
namespace WinProvision.Store.Services;
public interface IUpdatesIgnoreStore
{
    IReadOnlyList<IgnoredUpdateEntry> GetIgnoredUpdates();
    void Ignore(string id, string version);
    void Unignore(string id);
    bool IsIgnored(string id, string version);
    void Ignore(string source, string id, string installedVersion, string availableVersion) => Ignore(id, availableVersion);
    void Unignore(IgnoredUpdateEntry entry) => Unignore(entry.AppId);
    bool IsIgnored(string source, string id, string installedVersion, string availableVersion) => IsIgnored(id, availableVersion);
}
public sealed partial class UpdatesIgnoreStore : IUpdatesIgnoreStore
{
    private readonly IgnoredUpdatesService _core = new();
    public IReadOnlyList<IgnoredUpdateEntry> GetIgnoredUpdates() => _core.GetIgnoredUpdates();
    public void Ignore(string id,string version) => _core.Ignore(id,version);
    public void Unignore(string id) => _core.Unignore(id);
    public bool IsIgnored(string id,string version) => _core.IsIgnored(id,version);
    public void Ignore(string source, string id, string installedVersion, string availableVersion) =>
        _core.Ignore(source, id, installedVersion, availableVersion);
    public void Unignore(IgnoredUpdateEntry entry) => _core.Unignore(entry);
    public bool IsIgnored(string source, string id, string installedVersion, string availableVersion) =>
        _core.IsIgnored(source, id, installedVersion, availableVersion);
}
public interface IBackgroundUpdateStartupService
{
    Task<int> RunNowAsync(CancellationToken token = default) => Task.FromResult(-1);
    bool IsEnabled { get; }
    Task<string?> MigrateLegacyTaskAsync(CancellationToken token = default);
    Task<(bool Success, string? Message)> EnableAsync(CancellationToken token = default);
    Task<(bool Success, string? Message)> DisableAsync(CancellationToken token = default);
    Task<(bool Success, string? Message)> ApplyConfiguredScheduleAsync(CancellationToken token = default);
    Task<(bool Success, string? Message)> ConfigureApplicationStartupAsync(bool enabled, CancellationToken token = default)
        => Task.FromResult((true, (string?)null));
}
