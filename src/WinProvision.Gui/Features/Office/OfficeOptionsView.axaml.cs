using WinProvision.Platform.Localization;
using System.Linq.Expressions;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using WinProvision.Gui.Shared.Dialogs;

namespace WinProvision.Gui.Features.Office;

/// <summary>Opções do Office sobre o layout padrão: aqui só se diz quais abas e campos existem.</summary>
public partial class OfficeOptionsView : UserControl
{
    private const string Symbols = "avares://WinProvision.Gui/Assets/Icons/Symbols/";

    public OfficeOptionsView()
    {
        AvaloniaXamlLoader.Load(this);
        var tabs = this.FindControl<OptionsTabControl>("Tabs")!;
        tabs.Add(Symbols + "settings_24_regular.svg", Localizer.T("General"), Localizer.T("Product and language"), Rows(
            Combo("Produto:", Bind(m => m.Products), Bind(m => m.SelectedProduct)),
            Combo("Arquitetura:", Bind(m => m.Architectures), Bind(m => m.SelectedArchitecture)),
            Combo(Localizer.T("Update channel:"), Bind(m => m.Channels), Bind(m => m.SelectedChannel)),
            Combo("Idioma:", Bind(m => m.Languages), Bind(m => m.SelectedLanguage))));
        tabs.Add(Symbols + "clipboard_list.svg", Localizer.T("Installation"), Localizer.T("Cleanup and updates"), Rows(
            Check(Localizer.T("Remove old versions (MSI)"), Bind(m => m.RemoveMsi)),
            Check(Localizer.T("Keep Office up to date"), Bind(m => m.UpdatesEnabled))));
        tabs.Add(Symbols + "window_console_20_regular.svg", "Ferramenta", "Office Deployment Tool", Rows(
            new TextBlock { Text = Localizer.T("Required to install and download."), Opacity = 0.7, TextWrapping = TextWrapping.Wrap },
            Input(Localizer.T("Address (HTTPS):"), Bind(m => m.ToolUrl)),
            Input("SHA-256:", Bind(m => m.ToolSha256))));
    }

    private static CompiledBinding Bind<T>(Expression<Func<OfficeViewModel, T>> property) => CompiledBinding.Create(property);

    private static StackPanel Rows(params Control[] rows)
    {
        var panel = new StackPanel { Spacing = 8 };
        panel.Children.AddRange(rows);
        return panel;
    }

    private static Grid Row(string label, Control input)
    {
        var text = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center };
        input.HorizontalAlignment = HorizontalAlignment.Stretch;
        input.Classes.Add("install-option-input");
        Grid.SetColumn(input, 1);
        AutomationProperties.SetLabeledBy(input, text);
        return new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), ColumnSpacing = 8, Children = { text, input } };
    }

    private static Grid Combo(string label, CompiledBinding items, CompiledBinding selected)
    {
        var combo = new ComboBox();
        combo.Bind(ItemsControl.ItemsSourceProperty, items);
        combo.Bind(SelectingItemsControl.SelectedItemProperty, selected);
        return Row(label, combo);
    }

    private static CheckBox Check(string label, CompiledBinding property)
    {
        var check = new CheckBox { Content = label };
        check.Bind(ToggleButton.IsCheckedProperty, property);
        return check;
    }

    private static Grid Input(string label, CompiledBinding property)
    {
        var box = new TextBox();
        box.Bind(TextBox.TextProperty, property);
        return Row(label, box);
    }
}
