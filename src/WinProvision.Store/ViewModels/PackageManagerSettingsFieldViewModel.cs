using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WinProvision.Core.Models;

namespace WinProvision.Store.ViewModels;

[WinRT.GeneratedBindableCustomProperty]
public sealed partial class PackageManagerSettingsFieldViewModel : ObservableObject
{
    private readonly PackageManagersViewModel _owner;
    private readonly string _managerId;
    private readonly PackageManagerSettingsField _field;
    private readonly string _initialValue;
    private bool _isInitializing = true;
    public string Id { get; }
    public string Type { get; }
    public string Section { get; }
    public string Label { get; private set; }
    public string? Description { get; private set; }
    public bool HasDescription => !string.IsNullOrWhiteSpace(Description);
    public string? Placeholder { get; private set; }
    public string PathKind { get; }
    public string DefaultValue { get; }
    public IReadOnlyList<PackageManagerSettingsChoiceViewModel> Choices { get; }
    public PackageManagerSettingsChoiceViewModel? SelectedChoice
    {
        get => Choices.FirstOrDefault(choice => choice.Id == Value);
        set { if (value is not null && Value != value.Id) Value = value.Id; }
    }
    public bool IsToggle => Type == "toggle";
    public bool IsNotToggle => !IsToggle;
    public bool IsChoice => Type == "choice";
    public bool IsText => Type == "text";
    public bool IsPath => Type == "path";
    public bool IsDefault => string.Equals(Value, DefaultValue, StringComparison.Ordinal);
    public bool IsChanged => !string.Equals(Value, _initialValue, StringComparison.Ordinal);
    [ObservableProperty] public partial string Value { get; set; }
    public bool ToggleValue { get => bool.TryParse(Value, out bool value) && value; set => Value = value.ToString(); }
    public string SelectPathText => _owner.SelectPathText;
    public string ResetText => _owner.ResetText;
    public string EnabledStateText => _owner.EnabledStateText;
    public string DisabledStateText => _owner.DisabledStateText;
    public string ToggleStateText => ToggleValue ? EnabledStateText : DisabledStateText;
    public IAsyncRelayCommand SelectPathCommand { get; }
    public IRelayCommand ResetPathCommand { get; }

    public PackageManagerSettingsFieldViewModel(PackageManagersViewModel owner, string managerId, PackageManagerSettingsField field)
    {
        _owner = owner; _managerId = managerId; _field = field; Id = field.Id; Type = field.Type; Section = field.Section;
        Label = owner.GetFieldText(managerId, field.Id, "label");
        Description = string.IsNullOrWhiteSpace(field.Description) ? null : owner.GetFieldText(managerId, field.Id, "description");
        Placeholder = string.IsNullOrWhiteSpace(field.Placeholder) ? null : owner.GetFieldText(managerId, field.Id, "placeholder"); PathKind = field.PathKind ?? string.Empty;
        DefaultValue = field.DefaultValue ?? string.Empty; _initialValue = field.Value ?? DefaultValue; Value = _initialValue;
        Choices = field.Choices.Select(choice => new PackageManagerSettingsChoiceViewModel(choice, owner)).ToArray();
        SelectPathCommand = new AsyncRelayCommand(SelectPathAsync, () => IsPath);
        ResetPathCommand = new RelayCommand(() => Value = DefaultValue, () => IsPath && !IsDefault);
        _isInitializing = false;
    }
    internal void RefreshCopy()
    {
        Label = _owner.GetFieldText(_managerId, _field.Id, "label");
        Description = string.IsNullOrWhiteSpace(_field.Description) ? null : _owner.GetFieldText(_managerId, _field.Id, "description");
        Placeholder = string.IsNullOrWhiteSpace(_field.Placeholder) ? null : _owner.GetFieldText(_managerId, _field.Id, "placeholder");
        OnPropertyChanged(nameof(Label)); OnPropertyChanged(nameof(Description)); OnPropertyChanged(nameof(Placeholder));
        OnPropertyChanged(nameof(ToggleStateText)); OnPropertyChanged(nameof(EnabledStateText)); OnPropertyChanged(nameof(DisabledStateText));
        foreach (PackageManagerSettingsChoiceViewModel choice in Choices) choice.RefreshCopy();
    }
    partial void OnValueChanged(string value)
    {
        OnPropertyChanged(nameof(ToggleValue));
        OnPropertyChanged(nameof(ToggleStateText));
        OnPropertyChanged(nameof(SelectedChoice));
        OnPropertyChanged(nameof(IsDefault));
        OnPropertyChanged(nameof(IsChanged));
        if (_isInitializing) return;
        ResetPathCommand.NotifyCanExecuteChanged();
        _owner.UpdateField(_managerId, Id, value);
        _owner.NotifySettingsChanged();
    }
    private async Task SelectPathAsync(CancellationToken cancellationToken)
    {
        string? selected = await _owner.SelectPathAsync(_managerId, Id, PathKind, cancellationToken);
        if (selected is not null) Value = selected;
    }
}

[WinRT.GeneratedBindableCustomProperty]
public sealed partial class PackageManagerSettingsChoiceViewModel : ObservableObject
{
    private readonly PackageManagersViewModel _owner;
    public string Id { get; }
    public string Label { get; private set; }
    public PackageManagerSettingsChoiceViewModel(PackageManagerSettingsChoice choice, PackageManagersViewModel owner)
    { _owner = owner; Id = choice.Id; Label = owner.GetChoiceText(choice.Id); }
    internal void RefreshCopy() { Label = _owner.GetChoiceText(Id); OnPropertyChanged(nameof(Label)); }
}

[WinRT.GeneratedBindableCustomProperty]
public sealed partial class PackageManagerSettingsActionViewModel : ObservableObject
{
    private readonly PackageManagersViewModel _owner;
    public string Id { get; }
    public string Label { get; private set; }
    public string Kind { get; }
    public bool RequiresConfirmation { get; }
    public string Section { get; }
    public bool IsLink => Kind.Equals("link", StringComparison.OrdinalIgnoreCase);
    public PackageManagerSettingsActionViewModel(PackageManagerSettingsAction action, PackageManagersViewModel owner)
    { _owner = owner; Id = action.Id; Label = owner.GetActionText(action.Id); Kind = action.Kind; RequiresConfirmation = action.Confirm; Section = action.Section; }
    internal void RefreshCopy() { Label = _owner.GetActionText(Id); OnPropertyChanged(nameof(Label)); }
}
