// Layout padrão das páginas de Configurações: a página declara título, seções e cartões; margens, cantos e
// bordas dos grupos são resolvidos aqui.
using WinProvision.Platform.Localization;
using System.Collections.Specialized;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace WinProvision.Gui.Shared.Controls.Settings;

/// <summary>Raiz de uma página de Configurações. Os filhos são seções e avisos, na ordem de exibição.</summary>
public class SettingsLayout : StackPanel
{
    public SettingsLayout() => Margin = new Thickness(0, 0, 0, 24);

    /// <summary>Título mostrado no cabeçalho de Configurações.</summary>
    public string Title { get; set; } = Localizer.T("WinProvision Store settings");

    /// <summary>Painéis que a pesquisa filtra: a própria página e cada uma das seções.</summary>
    public IEnumerable<Panel> SearchPanels => Children.OfType<SettingsSection>().Prepend<Panel>(this);
}

/// <summary>
/// Grupo de cartões, com título opcional. Cartões vizinhos se unem (cantos arredondados só nas pontas do grupo);
/// qualquer outro controle interrompe o grupo. Cartões ocultos não contam.
/// </summary>
public sealed class SettingsSection : StackPanel
{
    private const double Radius = 8;

    private TextBlock? _title;

    public SettingsSection()
    {
        Margin = new Thickness(0, 16, 0, 0);
        Children.CollectionChanged += OnChildrenChanged;
    }

    /// <summary>Destaca o título (seções que dividem a página, como no backup).</summary>
    public bool IsMajor
    {
        set
        {
            if (value && _title is not null)
                _title.FontSize = 16;
        }
    }

    public string Title
    {
        get => _title?.Text ?? string.Empty;
        set
        {
            if (_title is null)
            {
                _title = new TextBlock
                {
                    FontSize = 14,
                    FontWeight = FontWeight.SemiBold,
                    Margin = new Thickness(44, 0, 4, 8),
                };
                Margin = new Thickness(0, 32, 0, 0);
                Children.Insert(0, _title);
            }

            _title.Text = value;
        }
    }

    private void OnChildrenChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        foreach (var added in e.NewItems?.OfType<SettingsCard>() ?? [])
            added.PropertyChanged += OnCardChanged;
        foreach (var removed in e.OldItems?.OfType<SettingsCard>() ?? [])
            removed.PropertyChanged -= OnCardChanged;
        Arrange();
    }

    private void OnCardChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == IsVisibleProperty)
            Arrange();
    }

    private void Arrange()
    {
        var group = new List<SettingsCard>();
        foreach (var child in Children)
        {
            if (child is SettingsCard card)
            {
                if (card.IsVisible)
                    group.Add(card);
            }
            else if (child.IsVisible)
            {
                Shape(group);
                group.Clear();
            }
        }

        Shape(group);
    }

    private static void Shape(List<SettingsCard> group)
    {
        for (var i = 0; i < group.Count; i++)
        {
            var top = i == 0 ? Radius : 0;
            var bottom = i == group.Count - 1 ? Radius : 0;
            group[i].CornerRadius = new CornerRadius(top, top, bottom, bottom);
            group[i].BorderThickness = new Thickness(1, i == 0 ? 1 : 0, 1, 1);
        }
    }
}
