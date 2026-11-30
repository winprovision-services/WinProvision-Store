using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.System;
using WinProvision.Core.Models;
using WinProvision.Core.Services;
using WinProvision.Store.Services;
using WinProvision.Store.ViewModels;

namespace WinProvision.Store.Controls;
public sealed partial class UpdatesDialogs : UserControl
{
    public UpdatesViewModel ViewModel { get; }
    private readonly IManualWinGetCommandService _manualWinGetCommand;
    private bool _loaded, _suppressToggle;
    private FrameworkElement? _previousFocus;
    public UpdatesDialogs(UpdatesViewModel model, IManualWinGetCommandService manual)
    {
        ViewModel = model; _manualWinGetCommand = manual;
        InitializeComponent(); DataContext = model;
        IgnoredUpdatesModalList.ItemsSource = model.IgnoredPackages;
        Loaded += (_, _) => { _loaded = true; ViewModel.CopyProvider.Changed += CopyProvider_Changed; ApplyCopy(); };
        Unloaded += (_, _) => { _loaded = false; ViewModel.CopyProvider.Changed -= CopyProvider_Changed; CloseModal(); };
        ApplyCopy();
    }

    private string Text(string key) => ViewModel.Text($"updates.dialog.{key}");
    private void CopyProvider_Changed(object? sender, EventArgs e)
    {
        void Refresh()
        {
            ApplyCopy();
            if (ManualUpdateOverlay.Visibility == Visibility.Visible) BuildManualOffers();
        }
        if (DispatcherQueue.HasThreadAccess) Refresh();
        else DispatcherQueue.TryEnqueue(Refresh);
    }

    private void ApplyCopy()
    {
        IgnoredUpdatesTitleText.Text = Text("ignored.title");
        IgnoredUpdatesSubtitleText.Text = Text("ignored.subtitle");
        IgnoredUpdatesEmptyModalText.Text = Text("ignored.empty");
        RestoreAllIgnoredText.Text = Text("ignored.restoreAll");
        CloseIgnoredFooterButton.Content = ViewModel.CopyProvider.Get(new("common.close"));
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(CloseIgnoredButton, ViewModel.CopyProvider.Get(new("common.close")));
        ManualUpdateTitleText.Text = Text("manual.title");
        ManualUpdateSubtitleText.Text = Text("manual.subtitle");
        ManualPackageIdBox.PlaceholderText = Text("manual.packagePlaceholder");
        CancelManualButton.Content = ViewModel.CopyProvider.Get(new("common.cancel"));
        ManualExecuteButton.Content = Text("manual.execute");
        UpdateOptionsTitleText.Text = Text("options.title");
        AutomaticUpdatesTitleText.Text = Text("options.autoTitle");
        AutomaticUpdatesDescriptionText.Text = Text("options.autoDescription");
        ScheduleTitleText.Text = Text("options.schedule");
        UpdateScheduleIntervalText.Text = Text("options.intervalDescription");
        UpdateScheduleTimeBox.PlaceholderText = Text("options.timePlaceholder");
        ToolTipService.SetToolTip(UpdateScheduleTimeBox, Text("options.timeHint"));
        AutomationActionTitleText.Text = Text("options.actionTitle");
        SelectAllDefaultTitleText.Text = Text("options.selectAllTitle");
        SelectAllDefaultDescriptionText.Text = Text("options.selectAllDescription");
        CloseOptionsButton.Content = ViewModel.CopyProvider.Get(new("common.close"));
        ApplyOptionsButton.Content = Text("apply");
        SetComboLabels(UpdateScheduleComboBox, new Dictionary<string, string>
        {
            ["AtLogon"] = Text("schedule.logon"), ["Interval"] = Text("schedule.interval"),
            ["Daily"] = Text("schedule.daily"), ["Weekly"] = Text("schedule.weekly")
        });
        SetComboLabels(UpdateScheduleDayComboBox, new Dictionary<string, string>
        {
            ["Sunday"] = Text("day.sunday"), ["Monday"] = Text("day.monday"), ["Tuesday"] = Text("day.tuesday"),
            ["Wednesday"] = Text("day.wednesday"), ["Thursday"] = Text("day.thursday"),
            ["Friday"] = Text("day.friday"), ["Saturday"] = Text("day.saturday")
        });
        SetComboLabels(UpdateAutomationModeComboBox, new Dictionary<string, string>
        {
            ["InstallAutomatically"] = Text("mode.install"), ["NotifyOnly"] = Text("mode.notify")
        });
        SetComboLabels(UpdateAutomationScopeComboBox, new Dictionary<string, string>
        {
            ["AllSupportedPackages"] = Text("scope.all"), ["SelectedPackagesOnly"] = Text("scope.selected")
        });
    }

    private static void SetComboLabels(ComboBox combo, IReadOnlyDictionary<string, string> labels)
    {
        foreach (ComboBoxItem item in combo.Items.OfType<ComboBoxItem>())
            if (item.Tag is string key && labels.TryGetValue(key, out string? value)) item.Content = value;
    }
    internal void ShowModal(string modal)
    {
        CloseModal();
        _previousFocus = FocusManager.GetFocusedElement(XamlRoot) as FrameworkElement;
        if (modal == "showIgnored") modal = "ignored";
        if (modal == "manualUpdate") modal = "manual";
        if (modal == "updateOptions") modal = "options";
        if (modal == "ignored")
        {
            ViewModel.RefreshIgnoredUpdates();
            IgnoredUpdatesOverlay.Visibility = Visibility.Visible;
        }
        else if (modal == "manual")
        {
            ViewModel.SelectedPackage = ViewModel.Packages.FirstOrDefault(package => package.IsSelectedForUpdate)
                ?? ViewModel.Packages.FirstOrDefault();
            ManualPackageIdBox.Text = ViewModel.SelectedPackage?.Id ?? string.Empty;
            BuildManualOffers();
            ManualUpdateOverlay.Visibility = Visibility.Visible;
            ManualPackageIdBox.Focus(FocusState.Programmatic);
        }
        else if (modal == "options")
        {
            LoadOptions();
            OptionsOverlay.Visibility = Visibility.Visible;
            UpdateScheduleComboBox.Focus(FocusState.Programmatic);
        }
    }

    private void BuildManualOffers()
    {
        ManualOffersPanel.Children.Clear();
        foreach (var offer in ViewModel.ManualOffers)
        {
            var row = new StackPanel { Spacing = 4 };
            row.Children.Add(new TextBlock { Text = Text("manual.offerGeneric"), TextWrapping = TextWrapping.Wrap });
            var ignore = new Button { Content = Text("ignored.ignoreVersion") };
            ignore.Click += (_, _) =>
            {
                ViewModel.Ignore(new[] { offer.Key });
                ManualOffersPanel.Children.Remove(row);
            };
            row.Children.Add(ignore);
            ManualOffersPanel.Children.Add(row);
        }
    }

    internal bool CloseModal()
    {
        bool wasOpen = IgnoredUpdatesOverlay.Visibility == Visibility.Visible
            || ManualUpdateOverlay.Visibility == Visibility.Visible || OptionsOverlay.Visibility == Visibility.Visible;
        IgnoredUpdatesOverlay.Visibility = ManualUpdateOverlay.Visibility = OptionsOverlay.Visibility = Visibility.Collapsed;
        if (wasOpen) _previousFocus?.Focus(FocusState.Programmatic);
        return wasOpen;
    }

    private async void RestoreIgnoredUpdate_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: IgnoredUpdateEntry entry })
            await ViewModel.RestoreAsync(new[] { entry });
    }

    private async void RestoreAllIgnored_Click(object sender, RoutedEventArgs e)
    {
        CloseModal();
        await ViewModel.RestoreAsync(ViewModel.IgnoredPackages.ToArray());
    }

    private void ExecuteManualUpdate_Click(object sender, RoutedEventArgs e)
    {
        string command;
        try { command = ManualWinGetCommandService.BuildUpgradeCommand(ManualPackageIdBox.Text); }
        catch (ArgumentException)
        {
            ViewModel.StatusText = Text("manual.invalidId");
            ManualPackageIdBox.Focus(FocusState.Programmatic);
            return;
        }
        CloseModal();
        bool launched = _manualWinGetCommand.TryOpenInTerminal(command, out _);
        ViewModel.StatusText = Text(launched ? "manual.opened" : "manual.failed");
    }

    private void LoadOptions()
    {
        _suppressToggle = true;
        AutoUpdateSwitch.IsOn = ViewModel.AutoUpdateEnabled;
        SelectAllByDefaultSwitch.IsOn = ViewModel.SelectAllByDefault;
        _suppressToggle = false;
        UpdateScheduleComboBox.SelectedValue = ViewModel.AutomationSchedule;
        UpdateAutomationModeComboBox.SelectedValue = ViewModel.AutomationMode;
        UpdateAutomationScopeComboBox.SelectedValue = ViewModel.AutomationScope;
        UpdateScheduleDayComboBox.SelectedValue = ViewModel.AutomationDay;
        UpdateScheduleTimeBox.Text = ViewModel.AutomationTime;
        AutoUpdatePackageSelectionText.Text = ViewModel.AutomationSelectionText;
    }

    private void UpdateScheduleComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        string? schedule = UpdateScheduleComboBox.SelectedValue as string;
        UpdateScheduleDayComboBox.Visibility = schedule == "Weekly" ? Visibility.Visible : Visibility.Collapsed;
        UpdateScheduleDetailsPanel.Visibility = schedule is "Daily" or "Weekly" ? Visibility.Visible : Visibility.Collapsed;
        UpdateScheduleIntervalText.Visibility = schedule == "Interval" ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void ApplyAutomationOptions_Click(object sender, RoutedEventArgs e)
    {
        if (await ViewModel.ApplyAutomationOptionsAsync(UpdateScheduleComboBox.SelectedValue as string ?? string.Empty,
            UpdateAutomationModeComboBox.SelectedValue as string ?? string.Empty,
            UpdateAutomationScopeComboBox.SelectedValue as string ?? string.Empty,
            UpdateScheduleDayComboBox.SelectedValue as string ?? string.Empty, UpdateScheduleTimeBox.Text)) CloseModal();
    }

    private async void AutoUpdateSwitch_Toggled(object sender, RoutedEventArgs e)
    {
        if (!_loaded || _suppressToggle) return;
        await ViewModel.SetAutoUpdateAsync(AutoUpdateSwitch.IsOn);
        _suppressToggle = true;
        AutoUpdateSwitch.IsOn = ViewModel.AutoUpdateEnabled;
        _suppressToggle = false;
    }

    private void SelectAllByDefaultSwitch_Toggled(object sender, RoutedEventArgs e)
    {
        if (_loaded && !_suppressToggle) ViewModel.SelectAllByDefault = SelectAllByDefaultSwitch.IsOn;
    }

    private void CloseIgnoredOverlay_Click(object sender, RoutedEventArgs e) => CloseModal();
    private void CloseManualOverlay_Click(object sender, RoutedEventArgs e) => CloseModal();
    private void CloseOptionsOverlay_Click(object sender, RoutedEventArgs e) => CloseModal();
    private void DismissModalOverlay_Click(object sender, TappedRoutedEventArgs e) => CloseModal();
    private void ModalCard_Click(object sender, TappedRoutedEventArgs e) => e.Handled = true;
    private void Dialog_KeyDown(object sender, KeyRoutedEventArgs e) { if (e.Key == VirtualKey.Escape && CloseModal()) e.Handled = true; }
}
