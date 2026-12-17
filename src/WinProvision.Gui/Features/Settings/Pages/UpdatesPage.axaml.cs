using Avalonia.Controls;

using WinProvision.Gui.Shared.Controls.Settings;

namespace WinProvision.Gui.Features.Settings.Pages;

public partial class UpdatesPage : SettingsLayout
{
    public UpdatesPage()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => BuildReleaseDateSupportTable();
    }

    /// <summary>Tabela de compatibilidade: uma linha por gerenciador, dizendo se ele informa a data de lançamento.</summary>
    private void BuildReleaseDateSupportTable()
    {
        // O título é o primeiro filho da seção; os cartões vêm depois.
        while (ReleaseDateSupportSection.Children.Count > 1)
            ReleaseDateSupportSection.Children.RemoveAt(ReleaseDateSupportSection.Children.Count - 1);

        var rows = (DataContext as SettingsViewModel)?.ReleaseDateSupportRows ?? [];
        ReleaseDateSupportSection.IsVisible = rows.Count > 0;
        foreach (var row in rows)
            ReleaseDateSupportSection.Children.Add(new SettingsCard { Header = row.Name, Content = row.StatusText });
    }
}
