using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WinProvision.Contracts.Gist;
using WinProvision.Contracts.Operations;
using WinProvision.Platform.Localization;

namespace WinProvision.Gui.Features.Settings;

/// <summary>Uma linha da lista de backups, com as ações do próprio slot.</summary>
public sealed class GistSlotRow(GistBackupSlot slot, Func<GistBackupSlot, Task> update,
    Func<GistBackupSlot, Task> restore, Func<GistBackupSlot, Task> delete)
{
    public string Title { get; } = slot.SlotNumber + ". " + slot.Name;

    public string Details { get; } = string.Join(" · ",
        GistBackupViewModel.KindLabel(slot.Kind),
        slot.UpdatedAt == DateTimeOffset.MinValue ? "?" : slot.UpdatedAt.ToLocalTime().ToString("g"),
        $"{Math.Max(1, slot.SizeBytes / 1024)} KB");

    public IAsyncRelayCommand UpdateCommand { get; } = new AsyncRelayCommand(() => update(slot));

    public IAsyncRelayCommand RestoreCommand { get; } = new AsyncRelayCommand(() => restore(slot));

    public IAsyncRelayCommand DeleteCommand { get; } = new AsyncRelayCommand(() => delete(slot));
}

/// <summary>Os até três backups em Gist secreto. Só fala com <see cref="IGistBackupService"/>; nunca vê o token.</summary>
public sealed partial class GistBackupViewModel : ObservableObject
{
    private readonly IGistBackupService _service;
    private readonly Func<string, Task<bool>> _confirm;
    private readonly Func<Task> _beforeAction;
    private readonly Func<GistBackupPayload, Task> _restored;
    private readonly Action<string> _status;

    public GistBackupViewModel(IGistBackupService service, Func<string, Task<bool>> confirm, Func<Task> beforeAction,
        Func<GistBackupPayload, Task> restored, Action<string> status)
    {
        _service = service;
        _confirm = confirm;
        _beforeAction = beforeAction;
        _restored = restored;
        _status = status;
        KindOptions =
        [
            new(nameof(GistBackupKind.Full), KindLabel(GistBackupKind.Full)),
            new(nameof(GistBackupKind.Settings), KindLabel(GistBackupKind.Settings)),
            new(nameof(GistBackupKind.Collections), KindLabel(GistBackupKind.Collections)),
        ];
        _selectedKind = KindOptions[0];
        CreateCommand = new AsyncRelayCommand(CreateAsync, () => CanCreate);
        RefreshCommand = new AsyncRelayCommand(RefreshAsync, () => !IsBusy);
    }

    public ObservableCollection<GistSlotRow> Slots { get; } = [];

    public IReadOnlyList<SettingsChoice> KindOptions { get; }

    public IAsyncRelayCommand CreateCommand { get; }

    public IAsyncRelayCommand RefreshCommand { get; }

    [ObservableProperty]
    private SettingsChoice _selectedKind;

    [ObservableProperty]
    private string _newName = "";

    [ObservableProperty]
    private string _usageText = "";

    [ObservableProperty]
    private bool _isBusy;

    /// <summary>A lista foi lida: sem isso não se sabe quantos slots estão livres.</summary>
    private bool _loaded;

    public bool CanCreate => _loaded && !IsBusy && Slots.Count < GistBackupLimits.MaxGistBackupSlots;

    public static string KindLabel(GistBackupKind kind) => kind switch
    {
        GistBackupKind.Settings => Localizer.T("Settings only"),
        GistBackupKind.Collections => Localizer.T("Package collection only"),
        _ => Localizer.T("Settings and package collection"),
    };

    partial void OnIsBusyChanged(bool value) => NotifyState();

    public void Clear()
    {
        _loaded = false;
        Slots.Clear();
        UsageText = "";
        NotifyState();
    }

    public Task RefreshAsync() => RunAsync(ReloadAsync);

    private Task CreateAsync() => RunAsync(async () =>
    {
        var created = await _service.CreateBackupAsync(NewName, Enum.Parse<GistBackupKind>(SelectedKind.Value));
        Report(created, Localizer.T("Backup sent."));
        if (created.IsSuccess)
            NewName = "";
        await ReloadAsync();
    });

    private Task UpdateAsync(GistBackupSlot slot) => RunAsync(async () =>
    {
        Report(await _service.UpdateSlotAsync(slot.SlotNumber), Localizer.T("Backup sent."));
        await ReloadAsync();
    });

    private Task RestoreAsync(GistBackupSlot slot) => RunAsync(async () =>
    {
        if (!await _confirm(string.Format(
                Localizer.T("Restore the backup \"{0}\"? Saved settings in it replace the current ones."), slot.Name)))
            return;

        var restored = await _service.RestoreSlotAsync(slot.SlotNumber);
        if (!restored.IsSuccess || restored.Value is null)
        {
            _status(restored.Message ?? Localizer.T("Could not download the backup."));
            return;
        }

        await _restored(restored.Value);
        _status(string.Format(Localizer.T("Backup of {0} loaded."), slot.Name));
    });

    private Task DeleteAsync(GistBackupSlot slot) => RunAsync(async () =>
    {
        if (!await _confirm(string.Format(
                Localizer.T("Delete the backup \"{0}\"? Its Gist is removed from your GitHub account."), slot.Name)))
            return;

        Report(await _service.DeleteSlotAsync(slot.SlotNumber), Localizer.T("Backup deleted."));
        await ReloadAsync();
    });

    private async Task ReloadAsync()
    {
        var listed = await _service.ListSlotsAsync();
        Slots.Clear();
        _loaded = listed.IsSuccess && listed.Value is not null;
        if (!_loaded)
        {
            UsageText = listed.Message ?? Localizer.T("Could not list the backups.");
            return;
        }

        foreach (var slot in listed.Value!)
            Slots.Add(new GistSlotRow(slot, UpdateAsync, RestoreAsync, DeleteAsync));
        UsageText = string.Format(Localizer.T("{0} of {1} slots used"), Slots.Count, GistBackupLimits.MaxGistBackupSlots);
    }

    /// <summary>Uma ação por vez; cliques durante outra são ignorados.</summary>
    private async Task RunAsync(Func<Task> action)
    {
        if (IsBusy)
            return;

        IsBusy = true;
        try
        {
            await _beforeAction();
            await action();
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void Report(OperationResult result, string success) =>
        _status(result.IsSuccess ? success : result.Message ?? Localizer.T("Could not send the backup."));

    private void NotifyState()
    {
        OnPropertyChanged(nameof(CanCreate));
        CreateCommand.NotifyCanExecuteChanged();
        RefreshCommand.NotifyCanExecuteChanged();
    }
}
