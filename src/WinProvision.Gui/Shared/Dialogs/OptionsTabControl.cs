// Abas do layout padrão de opções, com setas quando não cabem. Porte de InstallOptionsControl.axaml.cs do UniGetUI —
// Copyright (c) 2025 Martí Climent — MIT License. Origem: https://github.com/Devolutions/UniGetUI.
using WinProvision.Platform.Localization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Threading;
using WinProvision.Gui.Shared.Controls;

namespace WinProvision.Gui.Shared.Dialogs;

public sealed class OptionsTabControl : TabControl
{
    private const double ScrollStep = 160d;
    private Button? _previous;
    private Button? _next;
    private ScrollViewer? _headers;
    private bool _queued;

    public OptionsTabControl() => LayoutUpdated += (_, _) => QueueScrollButtons();

    protected override Type StyleKeyOverride => typeof(TabControl);

    /// <summary>Acrescenta uma aba padrão: ícone, duas linhas de título e o conteúdo no cartão.</summary>
    public void Add(string iconPath, string line1, string line2, Control content)
    {
        var body = new Border { Padding = new Thickness(16), Child = content };
        body[!Border.BackgroundProperty] = body.GetResourceObservable("InstallOptionsTabBackground").ToBinding();

        var lines = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                new TextBlock { Text = line1, FontSize = 14 },
                new TextBlock { Text = line2, FontSize = 12, Opacity = 0.7 },
            },
        };
        var icon = new SvgIcon { Path = iconPath, Width = 20, Height = 20, VerticalAlignment = VerticalAlignment.Center };
        var tab = new TabItem
        {
            Header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { icon, lines } },
            Content = body,
        };
        AutomationProperties.SetName(tab, $"{line1} — {line2}");
        Items.Add(tab);
    }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        _previous = e.NameScope.Find<Button>("PART_Previous");
        _next = e.NameScope.Find<Button>("PART_Next");
        _headers = e.NameScope.Find<ScrollViewer>("PART_Headers");
        if (_previous is null || _next is null)
            return;

        AutomationProperties.SetName(_previous, Localizer.T("Scroll tab list backward"));
        AutomationProperties.SetName(_next, Localizer.T("Scroll tab list forward"));
        _previous.Click += (_, _) => Scroll(-ScrollStep);
        _next.Click += (_, _) => Scroll(ScrollStep);
    }

    private void Scroll(double delta)
    {
        if (_headers is null)
            return;

        var maximum = Math.Max(0d, _headers.Extent.Width - _headers.Viewport.Width);
        _headers.Offset = new Vector(Math.Clamp(_headers.Offset.X + delta, 0d, maximum), _headers.Offset.Y);
        UpdateScrollButtons();
    }

    private void QueueScrollButtons()
    {
        if (_queued)
            return;

        _queued = true;
        Dispatcher.UIThread.Post(
            () =>
            {
                _queued = false;
                UpdateScrollButtons();
            },
            DispatcherPriority.Render);
    }

    private void UpdateScrollButtons()
    {
        if (_previous is null || _next is null || _headers?.Parent is not Grid row)
            return;

        // Compara com a largura total: a área reduzida pelas setas manteria as setas sempre visíveis.
        var overflow = _headers.Extent.Width > row.Bounds.Width + 0.5;
        _previous.IsVisible = _next.IsVisible = overflow;
        if (!overflow)
        {
            if (_headers.Offset.X != 0)
                _headers.Offset = new Vector(0, _headers.Offset.Y);
            return;
        }

        _previous.IsEnabled = _headers.Offset.X > 0.5;
        _next.IsEnabled = _headers.Offset.X < _headers.Extent.Width - _headers.Viewport.Width - 0.5;
    }
}
