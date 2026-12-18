// Porte adaptado de UniGetUI.Avalonia — Copyright (c) 2025 Martí Climent — MIT License.
// Cartões de Configurações (SettingsPageButton, CheckboxCard, ComboboxCard, TextboxCard, ButtonCard) reescritos com
// propriedades vinculáveis ao ViewModel no lugar do CoreSettings. Ver THIRD-PARTY-NOTICES.md (BLOCO-44).
using WinProvision.Platform.Localization;
using System.Collections;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;

namespace WinProvision.Gui.Shared.Controls.Settings;

internal static class CardText
{
    public static string Unavailable => Localizer.T("Not available yet");
}

/// <summary>Cartão que abre outra página de Configurações: ao clicar, propaga <see cref="NavigateEvent"/>.</summary>
public sealed class SettingsPageButton : SettingsCard
{
    public static readonly RoutedEvent<RoutedEventArgs> NavigateEvent =
        RoutedEvent.Register<SettingsPageButton, RoutedEventArgs>("Navigate", RoutingStrategies.Bubble);

    public SettingsPageButton()
    {
        IsClickEnabled = true;
        Click += (_, _) => RaiseEvent(new RoutedEventArgs(NavigateEvent, this));
    }

    public string Page { get; set; } = string.Empty;

    public string Text { set => Header = value; }

    public string UnderText { set => Description = value; }
}

/// <summary>Cartão com chave liga/desliga e rótulo de estado à esquerda dela.</summary>
public sealed class ToggleCard : SettingsCard
{
    public static readonly StyledProperty<bool> IsCheckedProperty =
        AvaloniaProperty.Register<ToggleCard, bool>(nameof(IsChecked), defaultBindingMode: BindingMode.TwoWay);

    private readonly ToggleSwitch _toggle = new() { OnContent = null, OffContent = null, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _state = new() { Text = Localizer.T("Off"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };

    private readonly TextBlock _title = new() { FontSize = 14, TextWrapping = TextWrapping.Wrap, Opacity = 0.7 };
    private readonly TextBlock _warning = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, IsVisible = false, Classes = { "setting-warning-text" } };

    public ToggleCard()
    {
        Header = new StackPanel { Spacing = 4, Children = { _title, _warning } };
        RightAlignWrappedContent = true;
        Content = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Children = { _state, _toggle },
        };
        _toggle.IsCheckedChanged += (_, _) =>
        {
            _state.Text = _toggle.IsChecked == true ? Localizer.T("On") : Localizer.T("Off");
            _title.Opacity = _toggle.IsChecked == true ? 1 : 0.7;
            if (_toggle.IsChecked is not { } value || value == IsChecked)
                return;

            if (Command is not { } command)
            {
                SetCurrentValue(IsCheckedProperty, value);
                return;
            }

            // Com comando, quem grava é o ViewModel; a chave só acompanha o valor vinculado.
            if (command.CanExecute(CommandParameter))
                command.Execute(CommandParameter);
        };
    }

    public bool IsChecked
    {
        get => GetValue(IsCheckedProperty);
        set => SetValue(IsCheckedProperty, value);
    }

    public string Text
    {
        set
        {
            _title.Text = value;
            AutomationProperties.SetName(this, value);
            AutomationProperties.SetName(_toggle, value);
        }
    }

    /// <summary>Aviso em âmbar abaixo do título, para opções com consequência.</summary>
    public string WarningText
    {
        set
        {
            _warning.Text = value;
            _warning.IsVisible = value.Length > 0;
            AutomationProperties.SetHelpText(_toggle, value);
        }
    }

    /// <summary>Função que ainda não existe no WinProvision: o cartão aparece, mas fica desativado.</summary>
    public bool Unavailable
    {
        set
        {
            IsEnabled = !value;
            if (value)
                Description = CardText.Unavailable;
        }
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsCheckedProperty)
            _toggle.IsChecked = IsChecked;
    }
}

/// <summary>Cartão com lista suspensa.</summary>
public sealed class ComboCard : SettingsCard
{
    public static readonly StyledProperty<IEnumerable?> ItemsSourceProperty =
        AvaloniaProperty.Register<ComboCard, IEnumerable?>(nameof(ItemsSource));

    public static readonly StyledProperty<object?> SelectedItemProperty =
        AvaloniaProperty.Register<ComboCard, object?>(nameof(SelectedItem), defaultBindingMode: BindingMode.TwoWay);

    private readonly ComboBox _combo = new() { MinWidth = 200 };

    public ComboCard()
    {
        Content = _combo;
        // A lista pode limpar a seleção ao sair da tela; o valor gravado não muda por isso.
        _combo.SelectionChanged += (_, _) =>
        {
            if (_combo.SelectedItem is { } item && !Equals(item, SelectedItem))
                SetCurrentValue(SelectedItemProperty, item);
        };
    }

    public IEnumerable? ItemsSource
    {
        get => GetValue(ItemsSourceProperty);
        set => SetValue(ItemsSourceProperty, value);
    }

    public object? SelectedItem
    {
        get => GetValue(SelectedItemProperty);
        set => SetValue(SelectedItemProperty, value);
    }

    public string Text
    {
        set
        {
            Header = value;
            AutomationProperties.SetName(_combo, value);
        }
    }

    /// <summary>Lista de uma função que ainda não existe: mostra o valor padrão, desativada.</summary>
    public string UnavailableValue
    {
        set
        {
            ItemsSource = new[] { value };
            SelectedItem = value;
            IsEnabled = false;
            Description = CardText.Unavailable;
        }
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ItemsSourceProperty)
            _combo.ItemsSource = ItemsSource;
        if (change.Property == ItemsSourceProperty || change.Property == SelectedItemProperty)
            _combo.SelectedItem = SelectedItem;
    }
}

/// <summary>Cartão com campo de texto; o valor é aplicado ao sair do campo ou com Enter.</summary>
public sealed class TextCard : SettingsCard
{
    public static readonly StyledProperty<string?> ValueProperty =
        AvaloniaProperty.Register<TextCard, string?>(nameof(Value), defaultBindingMode: BindingMode.TwoWay);

    private readonly TextBox _box = new() { MinWidth = 200, MaxWidth = 300, Classes = { "search-field-standalone" } };

    public TextCard()
    {
        Content = _box;
        _box.LostFocus += (_, _) => Commit();
        _box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
                Commit();
        };
    }

    public string? Value
    {
        get => GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public string Text
    {
        set
        {
            Header = value;
            AutomationProperties.SetName(_box, value);
        }
    }

    public string Placeholder { set => _box.PlaceholderText = value; }

    /// <summary>Esconde o que é digitado (senhas).</summary>
    public bool IsPassword { set => _box.PasswordChar = value ? '•' : '\0'; }

    public bool Unavailable
    {
        set
        {
            IsEnabled = !value;
            if (value)
                Description = CardText.Unavailable;
        }
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ValueProperty && _box.Text != Value)
            _box.Text = Value;
    }

    private void Commit()
    {
        var text = _box.Text ?? string.Empty;
        if (text != (Value ?? string.Empty))
            SetCurrentValue(ValueProperty, text);
    }
}

/// <summary>Cartão com um botão de ação.</summary>
public sealed class ButtonCard : SettingsCard
{
    private readonly Button _button = new() { MinWidth = 200, HorizontalContentAlignment = HorizontalAlignment.Center, Classes = { "secondary-action" } };

    public ButtonCard()
    {
        Content = _button;
        _button.Click += (_, e) => ButtonClick?.Invoke(this, e);
    }

    public event EventHandler<RoutedEventArgs>? ButtonClick;

    public string Text { set => Header = value; }

    public string ButtonText { set => _button.Content = value; }

    public bool Unavailable
    {
        set
        {
            IsEnabled = !value;
            if (value)
                Description = CardText.Unavailable;
        }
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == CommandProperty)
            _button.Command = Command;
    }
}
