using WinProvision.Core.Services.Backup;
using WinProvision.Copy;
using CommunityToolkit.Mvvm.ComponentModel;

namespace WinProvision.Store.ViewModels;

[WinRT.GeneratedBindableCustomProperty]
public sealed partial class CloudBackupFileRow : ObservableObject
{
    private readonly CloudBackupFile file;
    private readonly ICopyProvider copy;
    private string title = "";
    private string location = "";
    private string details = "";
    private string description = "";

    public CloudBackupFileRow(CloudBackupFile file, ICopyProvider copy)
    {
        this.file = file;
        this.copy = copy;
        RefreshCopy();
    }

    public string FileName => file.FileName;
    public string? GistId => file.GistId;
    public string Location => location;
    public string Title => title;
    public string Description => description;
    public bool IsPrimary => file.IsPrimary;
    public bool CanImport => file.CanImport;
    public IReadOnlyList<CloudBackupCollectionRow> Collections =>
        (file.Collections ?? []).Select(collection => new CloudBackupCollectionRow(collection, copy)).ToArray();
    public string Details => details;

    public void RefreshCopy()
    {
        title = file.IsPrimary ? copy.Get(new("account.file.primary")) : file.IsCurrentDevice ? copy.Get(new("account.file.thisDevice"))
            : file.FileName.StartsWith("profile-device-", StringComparison.OrdinalIgnoreCase) ? copy.Get(new("account.file.otherDevice")) : copy.Get(new("account.file.additional"));
        location = file.FileName;
        description = file.CanImport ? file.Description : copy.Get(new("account.file.incompatible"));
        string date = file.CreatedAt is { } created ? copy.Get(new("account.file.date"), CopyArgument.Date("date", new DateTimeOffset(created.ToLocalTime()))) : copy.Get(new("account.file.unknownDate"));
        string collections = copy.Plural(new("account.file.collectionCount"), file.CollectionCount);
        string apps = copy.Plural(new("account.file.appCount"), file.AppCount);
        details = file.CanImport ? copy.Get(new("account.file.summary"), CopyArgument.Text("collections", collections), CopyArgument.Text("apps", apps), CopyArgument.Text("date", date)) : copy.Get(new("account.file.invalidDetails"));
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(Location));
        OnPropertyChanged(nameof(Details));
        OnPropertyChanged(nameof(Description));
        OnPropertyChanged(nameof(Collections));
    }
}

[WinRT.GeneratedBindableCustomProperty]
public sealed partial class CloudBackupCollectionRow
{
    private readonly CloudBackupCollection collection;
    private readonly ICopyProvider copy;
    public CloudBackupCollectionRow(CloudBackupCollection collection, ICopyProvider copy) => (this.collection, this.copy) = (collection, copy);
    public string Name => collection.Name;
    public string AppCount => copy.Plural(new("account.file.appCount"), collection.Apps.Count);
    public IReadOnlyList<CloudBackupAppRow> Apps => collection.Apps.Select(app => new CloudBackupAppRow(app)).ToArray();
}

[WinRT.GeneratedBindableCustomProperty]
public sealed partial class CloudBackupAppRow(CloudBackupApp app)
{
    public string Name => app.Name;
    public string Details => string.Empty;
}
