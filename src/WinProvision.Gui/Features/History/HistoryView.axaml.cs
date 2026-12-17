// Porte adaptado de UniGetUI.Avalonia.Views.Pages.LogPages.OperationHistoryPage — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md (BLOCO-38).
using WinProvision.Platform.Localization;
using WinProvision.Gui.Shared;
using WinProvision.Gui.Shared.Search;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using WinProvision.Contracts.Operations;
using WinProvision.Gui.Shared.Dialogs;

namespace WinProvision.Gui.Features.History;

public partial class HistoryView : UserControl
{
    private ISearchBoxPage? _search;

    public ISearchBoxPage Search => _search ??= new PageSearch(Localizer.T("Search operation history"),
        query => (DataContext as HistoryViewModel)?.SetFilter(query));

    public HistoryView()
    {
        InitializeComponent();

        foreach (var column in HistoryList.Columns)
        {
            if (column.Tag is string key)
                column.CustomSortComparer = new HistoryRowComparer(key);
        }

        HistoryList.ContextRequested += OnRowContextRequested;
        HistoryList.DoubleTapped += (_, e) =>
        {
            // Um duplo clique num botão da linha não deve também abrir o log.
            if (e.Source is Visual source && source.FindAncestorOfType<Button>(includeSelf: true) is not null)
                return;
            ViewLog(SelectedRow);
        };
        // Fase de túnel: o DataGrid consumiria o Enter para ir à linha seguinte.
        HistoryList.AddHandler(KeyDownEvent, OnHistoryKeyDown, RoutingStrategies.Tunnel);
    }

    private HistoryViewModel? Model => DataContext as HistoryViewModel;

    private HistoryRowViewModel? SelectedRow => HistoryList.SelectedItem as HistoryRowViewModel;

    private void OnHistoryKeyDown(object? sender, KeyEventArgs e)
    {
        if (SelectedRow is not { } row)
            return;

        if (e.Key == Key.Enter)
        {
            ViewLog(row);
            e.Handled = true;
        }
        else if (e.Key == Key.Delete)
        {
            Model?.Remove(row);
            e.Handled = true;
        }
    }

    // As linhas são recicladas pelo DataGrid: o estado dos botões é recalculado a cada troca de linha.
    private void RowActions_Changed(object? sender, EventArgs e) => UpdateRowActions(sender);

    private void RowActions_Attached(object? sender, VisualTreeAttachmentEventArgs e) => UpdateRowActions(sender);

    private void UpdateRowActions(object? sender)
    {
        if (sender is not StackPanel { DataContext: HistoryRowViewModel row } panel || Model is not { } model)
            return;

        foreach (var button in panel.Children.OfType<Button>())
        {
            button.IsEnabled = button.Tag switch
            {
                "revert" => model.Actions.CanRevert(row.Entry),
                "rerun" => model.Actions.CanReRun(row.Entry),
                "log" => row.Entry.Output.Length > 0,
                _ => true,
            };
        }
    }

    private void RowAction_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string action, DataContext: HistoryRowViewModel row })
            return;

        switch (action)
        {
            case "revert": _ = RevertAsync(row); break;
            case "rerun": _ = ReRunAsync(row); break;
            case "log": ViewLog(row); break;
            case "remove": Model?.Remove(row); break;
        }
    }

    private void ViewLog(HistoryRowViewModel? row)
    {
        if (row is { Entry.Output.Length: > 0 } && TopLevel.GetTopLevel(this) is Window owner)
            _ = OperationLogDialog.ShowAsync(owner, row.TargetName, row.Entry.Output);
    }

    private async Task ReRunAsync(HistoryRowViewModel row)
    {
        // Repetir uma desinstalação remove um pacote: confirma antes.
        if (row.Entry.Action == "uninstall" && !await MessageDialog.ShowAsync(
                this, Localizer.T("Run again"), string.Format(Localizer.T("This will uninstall {0}. Continue?"), row.TargetName), Localizer.T("Uninstall")))
            return;

        if (Model is { } model)
            await model.Actions.ReRunAsync(row.Entry);
    }

    private async Task RevertAsync(HistoryRowViewModel row)
    {
        var question = row.Entry.Action switch
        {
            "install" => string.Format(Localizer.T("This will uninstall {0}. Continue?"), row.TargetName),
            "upgrade" => string.Format(Localizer.T("This will downgrade {0} to version {1}. Continue?"), row.TargetName, row.Entry.VersionBefore),
            _ => null,
        };
        if (question is not null && !await MessageDialog.ShowAsync(this, Localizer.T("Revert operation"), question, Localizer.T("Revert")))
            return;

        if (Model is { } model)
            await model.Actions.RevertAsync(row.Entry);
    }

    private async void Clear_Click(object? sender, RoutedEventArgs e)
    {
        if (await MessageDialog.ShowAsync(this, Localizer.T("Clear history"),
                Localizer.T("This will permanently remove all operation history. Continue?"), Localizer.T("Clear")))
            Model?.ClearConfirmed();
    }

    private void OnRowContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        if (e.Source is not Control source
            || source.FindAncestorOfType<DataGridRow>()?.DataContext is not HistoryRowViewModel row
            || Model is not { } model)
            return;

        var menu = new MenuFlyout();
        menu.Items.Add(OperationMenu.Item(Localizer.T("Revert this operation"), "arrow_undo_16_regular.svg",
            () => _ = RevertAsync(row), model.Actions.CanRevert(row.Entry)));
        menu.Items.Add(OperationMenu.Item(Localizer.T("Run this operation again"), "arrow_repeat_all_16_regular.svg",
            () => _ = ReRunAsync(row), model.Actions.CanReRun(row.Entry)));
        menu.Items.Add(OperationMenu.Item(Localizer.T("View full log"), "document_search_20_regular.svg",
            () => ViewLog(row), row.Entry.Output.Length > 0));
        menu.Items.Add(OperationMenu.Item(Localizer.T("Copy details"), "link_20_regular.svg",
            () => _ = TopLevel.GetTopLevel(this)?.Clipboard?.SetTextAsync(row.DetailsSummary)));
        if (row.Entry.Status == OperationStatus.Failed && model.Actions.CanReRun(row.Entry))
        {
            menu.Items.Add(new Separator());
            menu.Items.Add(OperationMenu.Item(Localizer.T("Try in interactive mode"), "arrow_repeat_all_16_regular.svg",
                () => _ = model.Actions.ReRunAsync(row.Entry, interactive: true)));
        }

        menu.Items.Add(new Separator());
        menu.Items.Add(OperationMenu.Item(Localizer.T("Remove from history"), "dismiss_16_regular.svg", () => model.Remove(row)));
        menu.ShowAt(source, showAtPointer: true);
        e.Handled = true;
    }
}
