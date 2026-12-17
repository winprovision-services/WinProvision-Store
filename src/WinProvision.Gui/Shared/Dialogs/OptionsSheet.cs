// Folha padrão de opções (cartão, ícone, título e canto direito), portada do InstallOptionsControl do UniGetUI —
// Copyright (c) 2025 Martí Climent — MIT License. Cada motor só preenche o conteúdo.
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Metadata;

namespace WinProvision.Gui.Shared.Dialogs;

public sealed class OptionsSheet : Decorator
{
    public static readonly StyledProperty<string?> TitleProperty =
        AvaloniaProperty.Register<OptionsSheet, string?>(nameof(Title));

    public static readonly StyledProperty<IImage?> IconProperty =
        AvaloniaProperty.Register<OptionsSheet, IImage?>(nameof(Icon));

    private readonly Image _icon = new() { Width = 32, Height = 32 };
    private readonly ContentControl _iconSlot = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly ContentControl _side = new();
    private readonly StackPanel _stack = new() { Spacing = 12 };
    private readonly TextBlock _title = new()
    {
        FontSize = 24,
        FontWeight = FontWeight.Bold,
        TextWrapping = TextWrapping.Wrap,
        VerticalAlignment = VerticalAlignment.Center,
    };
    private Control? _body;

    public OptionsSheet()
    {
        _iconSlot.Content = _icon;
        AutomationProperties.SetAccessibilityView(_icon, AccessibilityView.Raw);
        RenderOptions.SetBitmapInterpolationMode(_icon, BitmapInterpolationMode.HighQuality);
        Grid.SetColumn(_title, 1);
        Grid.SetColumn(_side, 2);
        _stack.Children.Add(new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"),
            ColumnSpacing = 8,
            Children = { _iconSlot, _title, _side },
        });
        var card = new Border { CornerRadius = new CornerRadius(8), Padding = new Thickness(16), Child = _stack };
        card[!Border.BackgroundProperty] = card.GetResourceObservable("InstallOptionsSectionBackground").ToBinding();
        Child = card;
    }

    public string? Title
    {
        get => GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public IImage? Icon
    {
        get => GetValue(IconProperty);
        set => SetValue(IconProperty, value);
    }

    /// <summary>Ícone vetorial, para quem não tem imagem própria.</summary>
    public Control? IconContent
    {
        get => _iconSlot.Content as Control;
        set => _iconSlot.Content = value;
    }

    public Control? HeaderSide
    {
        get => _side.Content as Control;
        set => _side.Content = value;
    }

    [Content]
    public Control? Body
    {
        get => _body;
        set
        {
            if (_body is not null)
                _stack.Children.Remove(_body);
            _body = value;
            if (value is not null)
                _stack.Children.Add(value);
        }
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == TitleProperty)
            _title.Text = Title;
        else if (change.Property == IconProperty)
            _icon.Source = Icon;
    }
}
