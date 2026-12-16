// Formulário de opções de instalação (BLOCO-34-DETAILS), usado pela janela de detalhes e pelo diálogo de opções.
// Porte de UniGetUI.Avalonia/Views/DialogPages/InstallOptionsControl.axaml — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md.
// Não é cópia literal: o controle original depende de perfis e opções por gerenciador do UniGetUI.Core,
// que o WinProvision não modela. Aqui ficam só as opções que o motor de fato aceita (InstallRequest).
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using WinProvision.Contracts.Packages;
using WinProvision.Gui.Features.Manual;
using WinProvision.Gui.Shared.Models;

namespace WinProvision.Gui.Shared.Dialogs;

public sealed class InstallOptionsForm
{
    private readonly TextBox? _version;
    private readonly ComboBox _scope;
    private readonly CheckBox _silent;
    private readonly CheckBox _force;
    private readonly TextBox _arguments;

    public InstallOptionsForm(bool allowVersion)
    {
        var form = new StackPanel { Spacing = 10 };

        if (allowVersion)
        {
            _version = new TextBox { PlaceholderText = "Mais recente", MaxLength = 128 };
            form.Children.Add(Labeled("Versão exata", _version));
        }

        _scope = new ComboBox
        {
            ItemsSource = new[] { "Padrão do provedor", "Usuário", "Máquina (todos os usuários)" },
            SelectedIndex = 0,
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        _silent = new CheckBox { Content = "Instalação silenciosa (sem interface do instalador)", IsChecked = true };
        _force = new CheckBox { Content = "Forçar (repetir mesmo se já estiver na versão pedida)" };
        _arguments = new TextBox { PlaceholderText = "Argumentos adicionais (opcional)", MaxLength = 1024 };

        form.Children.Add(Labeled("Escopo", _scope));
        form.Children.Add(_silent);
        form.Children.Add(_force);
        form.Children.Add(Labeled("Argumentos personalizados", _arguments));

        _form = form;
        Content = form;
    }

    private readonly StackPanel _form;

    /// <summary>
    /// Prévia da linha de comando e botão de operação manual, como no diálogo de opções do UniGetUI. A prévia
    /// acompanha as opções; o botão usa as que estão na tela, salvas ou não.
    /// </summary>
    public void AddManualSection(Control anchor, PackageRow package, ManualOperationKind kind)
    {
        ArgumentNullException.ThrowIfNull(anchor);
        ArgumentNullException.ThrowIfNull(package);

        var preview = new SelectableTextBlock
        {
            FontFamily = new Avalonia.Media.FontFamily("Cascadia Mono,Consolas"),
            FontSize = 13,
            TextWrapping = Avalonia.Media.TextWrapping.Wrap,
        };
        var manual = new Button { Content = ManualOperations.Label(kind), HorizontalAlignment = HorizontalAlignment.Right };
        manual.Click += (_, _) => _ = ManualOperations.LaunchAsync(anchor, package, Read(), kind);

        var latest = 0;
        async Task RefreshAsync()
        {
            var current = ++latest;
            var command = await ManualOperations.BuildCommandAsync(package, Read(), kind);
            if (current != latest)
                return;
            preview.Text = command.Value ?? command.Message;
            manual.IsEnabled = command.Value is not null;
        }

        void Watch(Control control, AvaloniaProperty property) => control.PropertyChanged += (_, e) =>
        {
            if (e.Property == property)
                _ = RefreshAsync();
        };
        if (_version is not null)
            Watch(_version, TextBox.TextProperty);
        Watch(_scope, SelectingItemsControl.SelectedIndexProperty);
        Watch(_silent, ToggleButton.IsCheckedProperty);
        Watch(_force, ToggleButton.IsCheckedProperty);
        Watch(_arguments, TextBox.TextProperty);

        _form.Children.Add(Labeled("Linha de comando", preview));
        _form.Children.Add(manual);
        _ = RefreshAsync();
    }

    /// <summary>Controle pronto para ser colocado em qualquer janela ou expander.</summary>
    public Control Content { get; }

    /// <summary>Preenche o formulário com as opções salvas do pacote.</summary>
    public void Write(PackageInstallOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (_version is not null)
            _version.Text = options.Version;
        _scope.SelectedIndex = options.Scope switch { PackageScope.User => 1, PackageScope.Machine => 2, _ => 0 };
        _silent.IsChecked = options.Silent;
        _force.IsChecked = options.Force;
        _arguments.Text = options.CustomArguments;
    }

    /// <summary>Lê as opções escolhidas no momento (chamar na thread da interface).</summary>
    public PackageInstallOptions Read()
    {
        var version = _version?.Text?.Trim();
        return new PackageInstallOptions(
            Version: string.IsNullOrEmpty(version) ? null : version,
            Scope: _scope.SelectedIndex switch
            {
                1 => PackageScope.User,
                2 => PackageScope.Machine,
                _ => PackageScope.Default,
            },
            Silent: _silent.IsChecked == true,
            Force: _force.IsChecked == true,
            CustomArguments: _arguments.Text ?? "");
    }

    private static StackPanel Labeled(string label, Control control) => new()
    {
        Spacing = 4,
        Children =
        {
            new TextBlock { Text = label, FontSize = 12, Opacity = 0.8 },
            control,
        },
    };
}
