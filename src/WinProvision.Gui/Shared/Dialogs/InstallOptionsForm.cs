// Formulário de opções de instalação, usado pela janela de detalhes e pelo diálogo de opções.
// Porte de UniGetUI.Avalonia/Views/DialogPages/InstallOptionsControl.axaml — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md.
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
    private static readonly string[] Architectures = ["Padrão", "x86", "x64", "arm64"];

    private readonly StackPanel _form = new() { Spacing = 10 };
    private readonly List<(Control Control, AvaloniaProperty Property)> _watched = [];
    private readonly List<Action<InstallOptions>> _writers = [];
    private readonly List<Func<InstallOptions, InstallOptions>> _readers = [];
    private InstallOptions _current = InstallOptions.Default;

    public InstallOptionsForm(bool allowVersion)
    {
        if (allowVersion)
            Text(_form, "Versão exata", "Mais recente", o => o.Version, (o, v) => o with { Version = v });

        Choice(_form, "Escopo", ["Padrão do provedor", "Usuário", "Máquina (todos os usuários)"],
            o => o.Scope switch { PackageScope.User => 1, PackageScope.Machine => 2, _ => 0 },
            (o, i) => o with { Scope = i switch { 1 => PackageScope.User, 2 => PackageScope.Machine, _ => PackageScope.Default } });
        Check(_form, "Instalação silenciosa (sem interface do instalador)", o => o.Silent, (o, v) => o with { Silent = v });
        Check(_form, "Executar como administrador", o => o.RunElevated, (o, v) => o with { RunElevated = v });
        Check(_form, "Forçar (repetir mesmo se já estiver na versão pedida)", o => o.Force, (o, v) => o with { Force = v });
        Text(_form, "Argumentos para o instalador", "Opcional", o => o.CustomArguments, (o, v) => o with { CustomArguments = v });

        var install = Section("Instalação");
        Choice(install, "Arquitetura (WinGet; x86 no Chocolatey)", Architectures,
            o => Math.Max(0, Array.IndexOf(Architectures, o.Architecture)),
            (o, i) => o with { Architecture = i <= 0 ? null : Architectures[i] });
        Text(install, "Pasta de instalação (WinGet)", "Aceita %PACKAGE% e %NAME%", o => o.InstallLocation, (o, v) => o with { InstallLocation = v });
        Check(install, "Ignorar verificação de integridade", o => o.SkipHashCheck, (o, v) => o with { SkipHashCheck = v });
        Check(install, "Aceitar pré-lançamentos (Chocolatey e PowerShell)", o => o.PreRelease, (o, v) => o with { PreRelease = v });
        Check(install, "Desinstalar antes de atualizar", o => o.UninstallBeforeUpdate, (o, v) => o with { UninstallBeforeUpdate = v });
        Check(install, "Remover dados ao desinstalar (WinGet)", o => o.RemoveData, (o, v) => o with { RemoveData = v });

        var arguments = Section("Linha de comando do gerenciador");
        arguments.Children.Add(Note("Só valem se \"Permitir argumentos personalizados\" estiver ligado em Configurações > Administrador."));
        Text(arguments, "Ao instalar", "", o => o.InstallParameters, (o, v) => o with { InstallParameters = v });
        Text(arguments, "Ao atualizar", "", o => o.UpdateParameters, (o, v) => o with { UpdateParameters = v });
        Text(arguments, "Ao desinstalar", "", o => o.UninstallParameters, (o, v) => o with { UninstallParameters = v });

        var commands = Section("Antes e depois da operação");
        commands.Children.Add(Note("Os comandos só rodam se \"Permitir comandos antes e depois\" estiver ligado em Configurações > Administrador."));
        Text(commands, "Processos a encerrar (separados por vírgula)", "app.exe, outro.exe", o => o.KillBeforeOperation, (o, v) => o with { KillBeforeOperation = v });
        Text(commands, "Antes de instalar", "", o => o.PreInstallCommand, (o, v) => o with { PreInstallCommand = v });
        Check(commands, "Cancelar a instalação se falhar", o => o.AbortOnPreInstallFail, (o, v) => o with { AbortOnPreInstallFail = v });
        Text(commands, "Depois de instalar", "", o => o.PostInstallCommand, (o, v) => o with { PostInstallCommand = v });
        Text(commands, "Antes de atualizar", "", o => o.PreUpdateCommand, (o, v) => o with { PreUpdateCommand = v });
        Check(commands, "Cancelar a atualização se falhar", o => o.AbortOnPreUpdateFail, (o, v) => o with { AbortOnPreUpdateFail = v });
        Text(commands, "Depois de atualizar", "", o => o.PostUpdateCommand, (o, v) => o with { PostUpdateCommand = v });
        Text(commands, "Antes de desinstalar", "", o => o.PreUninstallCommand, (o, v) => o with { PreUninstallCommand = v });
        Check(commands, "Cancelar a desinstalação se falhar", o => o.AbortOnPreUninstallFail, (o, v) => o with { AbortOnPreUninstallFail = v });
        Text(commands, "Depois de desinstalar", "", o => o.PostUninstallCommand, (o, v) => o with { PostUninstallCommand = v });

        Content = new ScrollViewer { Content = _form, MaxHeight = 460 };
        Write(InstallOptions.Default);
    }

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

        foreach (var (control, property) in _watched)
        {
            control.PropertyChanged += (_, e) =>
            {
                if (e.Property == property)
                    _ = RefreshAsync();
            };
        }

        _form.Children.Add(Labeled("Linha de comando", preview));
        _form.Children.Add(manual);
        _ = RefreshAsync();
    }

    /// <summary>Controle pronto para ser colocado em qualquer janela ou expander.</summary>
    public Control Content { get; }

    /// <summary>Preenche o formulário com as opções salvas do pacote.</summary>
    public void Write(InstallOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _current = options;
        foreach (var write in _writers)
            write(options);
    }

    /// <summary>Lê as opções escolhidas no momento (chamar na thread da interface).</summary>
    public InstallOptions Read() => _readers.Aggregate(_current, (options, read) => read(options));

    private StackPanel Section(string title)
    {
        var panel = new StackPanel { Spacing = 10 };
        _form.Children.Add(new Expander { Header = title, Content = panel, HorizontalAlignment = HorizontalAlignment.Stretch });
        return panel;
    }

    private void Text(StackPanel panel, string label, string placeholder, Func<InstallOptions, string?> get,
        Func<InstallOptions, string?, InstallOptions> set)
    {
        var box = new TextBox { PlaceholderText = placeholder, MaxLength = 1024 };
        panel.Children.Add(Labeled(label, box));
        _watched.Add((box, TextBox.TextProperty));
        _writers.Add(o => box.Text = get(o));
        _readers.Add(o => set(o, string.IsNullOrWhiteSpace(box.Text) ? null : box.Text.Trim()));
    }

    private void Check(StackPanel panel, string label, Func<InstallOptions, bool> get, Func<InstallOptions, bool, InstallOptions> set)
    {
        var box = new CheckBox { Content = label };
        panel.Children.Add(box);
        _watched.Add((box, ToggleButton.IsCheckedProperty));
        _writers.Add(o => box.IsChecked = get(o));
        _readers.Add(o => set(o, box.IsChecked == true));
    }

    private void Choice(StackPanel panel, string label, string[] items, Func<InstallOptions, int> get,
        Func<InstallOptions, int, InstallOptions> set)
    {
        var combo = new ComboBox { ItemsSource = items, HorizontalAlignment = HorizontalAlignment.Stretch };
        panel.Children.Add(Labeled(label, combo));
        _watched.Add((combo, SelectingItemsControl.SelectedIndexProperty));
        _writers.Add(o => combo.SelectedIndex = get(o));
        _readers.Add(o => set(o, combo.SelectedIndex));
    }

    private static TextBlock Note(string text) =>
        new() { Text = text, FontSize = 12, Opacity = 0.8, TextWrapping = Avalonia.Media.TextWrapping.Wrap };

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
