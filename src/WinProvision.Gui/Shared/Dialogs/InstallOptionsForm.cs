// Formulário de opções de instalação (BLOCO-34-DETAILS), usado pela janela de detalhes e pelo diálogo de opções.
// Porte de UniGetUI.Avalonia/Views/DialogPages/InstallOptionsControl.axaml — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md.
// Não é cópia literal: o controle original depende de perfis e opções por gerenciador do UniGetUI.Core,
// que o WinProvision não modela. Aqui ficam só as opções que o motor de fato aceita (InstallRequest).
using Avalonia.Controls;
using Avalonia.Layout;
using WinProvision.Contracts.Packages;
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

        Content = form;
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
