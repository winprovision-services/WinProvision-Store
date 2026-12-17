// Porte adaptado de UniGetUI.Avalonia (ManagersHomepage, PackageManagerPage, SourceManagerCard) — Copyright (c) 2025
// Martí Climent — MIT License. Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md (BLOCO-45).
using WinProvision.Gui.Shared;
using WinProvision.Gui.Shared.Search;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using WinProvision.Contracts.Packages;
using WinProvision.Contracts.Providers;
using WinProvision.Gui.Features.Settings;
using WinProvision.Gui.Shared.Controls;
using WinProvision.Gui.Shared.Controls.Settings;
using WinProvision.Gui.Shared.Models;
using WinProvision.Orchestration;

namespace WinProvision.Gui.Features.Managers;

/// <summary>Página Gerenciadores: lista com chave e estado, e uma página de preferências por gerenciador.</summary>
public partial class ManagersView : UserControl
{
    private ViewSearch.Panels? _search;

    public ISearchBoxPage Search => _search ??= new ViewSearch.Panels("Pesquisar gerenciadores", () => [Body]);

    private const string Icons = "avares://WinProvision.Gui/Assets/Icons/fluent/";
    private ManagerHealthRow? _open;
    private Action? _refreshOpen;

    public ManagersView()
    {
        InitializeComponent();
        BackButton.Click += (_, _) =>
        {
            if (_open is null)
                BackRequested?.Invoke();
            else
                ShowHome();
        };
        DataContextChanged += (_, _) => ShowHome();
    }

    /// <summary>Voltar a partir da lista de gerenciadores.</summary>
    public event Action? BackRequested;

    private ManagersViewModel? Model => DataContext as ManagersViewModel;

    /// <summary>Lista de gerenciadores (chamada também ao entrar na página).</summary>
    public void ShowHome()
    {
        if (Model is not { } model)
            return;

        _open = null;
        _refreshOpen = null;
        TitleText.Text = "Preferências dos gerenciadores de pacotes";
        Body.Children.Clear();

        for (var i = 0; i < model.Managers.Count; i++)
        {
            var row = model.Managers[i];
            var badge = new StatusBadge { HorizontalAlignment = HorizontalAlignment.Right };
            var toggle = new ToggleSwitch
            {
                OnContent = "",
                OffContent = "",
                IsChecked = row.IsEnabled,
                HorizontalAlignment = HorizontalAlignment.Right,
            };

            void Apply()
            {
                (badge.Text, badge.Severity) = row.Badge;
                AutomationProperties.SetName(toggle, $"{row.DisplayName}, {badge.Text}");
            }

            Apply();
            row.PropertyChanged += (_, _) => Apply();
            toggle.IsCheckedChanged += (_, _) =>
            {
                model.SetEnabled(row, toggle.IsChecked == true);
                Apply();
            };

            var card = Card(row.DisplayName, Description(row.ProviderId),
                new StackPanel { Spacing = 4, Children = { toggle, badge } }, i, model.Managers.Count);
            card.HeaderIcon = Icon("mcp/" + IconName(row.ProviderId), 24);
            card.IsClickEnabled = true;
            card.Click += (_, _) => Open(row);
            Body.Children.Add(card);
        }

        _search?.Refresh();
    }

    /// <summary>Abre as preferências de um gerenciador pelo id do provedor.</summary>
    public void OpenManager(string providerId)
    {
        if (Model?.Managers.FirstOrDefault(row => row.ProviderId == providerId) is { } found)
            Open(found);
    }

    private void Open(ManagerHealthRow row)
    {
        if (Model is not { } model)
            return;

        _open = row;
        model.SelectedManager = row;
        var id = row.ProviderId;
        var name = row.DisplayName;
        TitleText.Text = $"Configurações do {name}";
        Body.Children.Clear();

        var extras = new StackPanel { IsEnabled = row.IsEnabled };
        var enable = Toggle($"Ativar o {name}", row.IsEnabled, value =>
        {
            if (value == row.IsEnabled)
                return;

            model.SetEnabled(row, value);
            extras.IsEnabled = value;
            _refreshOpen?.Invoke();
        });
        Body.Children.Add(enable);

        // Estado
        Body.Children.Add(Heading($"Estado do {name}"));
        var statusTitle = new TextBlock { FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
        var statusMessage = new SelectableTextBlock { Opacity = 0.85, TextWrapping = TextWrapping.Wrap };
        var badge = new StatusBadge();
        var repair = new Button { Content = $"Instalar ou reparar o {name}", Command = row.RepairCommand };
        var statusCard = Card(string.Empty, null, badge, 0, 2);
        statusCard.Header = new StackPanel { Spacing = 4, Children = { statusTitle, statusMessage, repair } };
        Body.Children.Add(statusCard);

        var pathText = new SelectableTextBlock { FontFamily = new FontFamily("Cascadia Mono,Consolas"), TextWrapping = TextWrapping.Wrap };
        var copy = IconButton("owner/Copiar", "Copiar caminho");
        copy.Click += async (_, _) =>
        {
            if (row.Info.ExecutablePath is { } path && TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard)
                await clipboard.SetTextAsync(path);
        };
        var pathCard = Card("Arquivo executável atual:", null, copy, 1, 2);
        pathCard.Description = pathText;
        Body.Children.Add(pathCard);
        AddCustomPathCard(model, row, name);

        _refreshOpen = () =>
        {
            (badge.Text, badge.Severity) = row.Badge;
            (statusTitle.Text, statusMessage.Text) = badge.Text switch
            {
                "Desativado" => ($"O {name} está desativado", $"Ative-o para instalar pacotes do {name}."),
                "Pronto" => ($"O {name} está ativado e pronto para uso", $"Versão do {name}: {row.Info.Version}"),
                "Falhou" => ($"Não foi possível carregar o {name}", $"{row.StatusText} Consulte os registros para mais detalhes."),
                "Não encontrado" => ($"O {name} não foi encontrado!", $"Talvez seja preciso instalar o {name} para usá-lo no WinProvision Store."),
                _ => ("Aguarde...", string.Empty),
            };
            statusMessage.IsVisible = !string.IsNullOrEmpty(statusMessage.Text);
            repair.IsVisible = badge.Text is "Falhou" or "Não encontrado";
            pathText.Text = row.Info.ExecutablePath ?? $"O executável do {name} não foi encontrado";
        };
        _refreshOpen();
        row.PropertyChanged += (_, _) =>
        {
            if (ReferenceEquals(_open, row))
                _refreshOpen?.Invoke();
        };

        extras.Children.Add(Heading($"Opções de instalação padrão dos pacotes do {name}"));
        AddInstallDefaults(extras, id);

        extras.Children.Add(Heading($"Configurações do {name}"));
        if (id != ProviderIds.MicrosoftStore)
            extras.Children.Add(SourcesCard(model, id, name));

        extras.Children.Add(Toggle($"Ignorar pacotes do {name} ao notificar atualizações",
            ManagerPreferencesStore.Get(id).IgnoreNotifications,
            value => ManagerPreferencesStore.Update(id, p => p with { IgnoreNotifications = value })));

        if (id == ProviderIds.WinGet)
            AddWinGetOptions(extras, model, row);

        extras.Children.Add(Heading("Segurança das atualizações"));
        AddMinimumAgeCards(extras, model, id, name);
        Body.Children.Add(extras);

        Body.Children.Add(Heading("Configurações relacionadas"));
        var logs = Card($"Ver registros do {name}", null, null, 0, 1);
        logs.HeaderIcon = Icon("mcp/code_20_regular", 24);
        logs.IsClickEnabled = true;
        logs.Click += (_, _) => model.OpenLogs();
        Body.Children.Add(logs);
        _search?.Refresh();
    }

    /// <summary>Idade mínima própria do gerenciador, que vale no lugar da global. Sem data de lançamento, fica desativada.</summary>
    private static void AddMinimumAgeCards(StackPanel panel, ManagersViewModel model, string id, string name)
    {
        var support = model.GetReleaseDateSupport(id);
        var choices = ManagersViewModel.MinimumAgeChoices;
        var age = new ComboCard
        {
            Text = "Idade mínima das atualizações",
            Description = support switch
            {
                ReleaseDateSupport.No => $"O {name} não informa a data de lançamento dos pacotes, então esta opção não tem efeito",
                ReleaseDateSupport.Partial => $"O {name} só informa a data de lançamento de alguns pacotes; a idade mínima vale só para eles",
                _ => "Substitui a idade mínima global para este gerenciador",
            },
            ItemsSource = choices,
            SelectedItem = choices[0],
            IsEnabled = support != ReleaseDateSupport.No,
        };
        var days = new TextCard { Text = "Idade mínima personalizada (dias)", Placeholder = "De 0 a 365", IsVisible = false, IsEnabled = support != ReleaseDateSupport.No };
        var note = new TextBlock { TextWrapping = TextWrapping.Wrap, Opacity = 0.85, IsVisible = false };
        panel.Children.Add(age);
        panel.Children.Add(days);
        panel.Children.Add(note);

        var loading = true;
        async Task Save()
        {
            if (loading || age.SelectedItem is not SettingsChoice choice)
                return;

            days.IsVisible = choice.Value == "custom";
            var error = await model.SetMinimumUpdateAgeAsync(id, choice.Value, days.Value);
            note.Text = error ?? "Idade mínima salva.";
            note.IsVisible = true;
        }

        _ = LoadAsync();
        async Task LoadAsync()
        {
            var (saved, savedDays) = await model.GetMinimumUpdateAgeAsync(id);
            age.SelectedItem = choices.FirstOrDefault(choice => choice.Value == saved) ?? choices[0];
            days.Value = savedDays;
            days.IsVisible = saved == "custom";
            loading = false;
        }

        age.PropertyChanged += (_, e) =>
        {
            if (e.Property == ComboCard.SelectedItemProperty)
                _ = Save();
        };
        days.PropertyChanged += (_, e) =>
        {
            if (e.Property == TextCard.ValueProperty)
                _ = Save();
        };
    }

    private static void AddInstallDefaults(StackPanel panel, string id)
    {
        InstallOptions Current() => ManagerPreferencesStore.Get(id).InstallDefaults ?? InstallOptions.Default;
        void Save(Func<InstallOptions, InstallOptions> change)
        {
            var next = change(Current());
            ManagerPreferencesStore.Update(id, p => p with { InstallDefaults = next == InstallOptions.Default ? null : next });
        }

        panel.Children.Add(Toggle("Instalação interativa", !Current().Silent, v => Save(o => o with { Silent = !v })));
        panel.Children.Add(Toggle("Forçar a instalação", Current().Force, v => Save(o => o with { Force = v })));

        string[] scopes = ["Padrão", "Usuário atual", "Toda a máquina"];
        var scope = new ComboCard
        {
            Text = "Escopo de instalação",
            ItemsSource = scopes,
            SelectedItem = scopes[Current().Scope switch { PackageScope.User => 1, PackageScope.Machine => 2, _ => 0 }],
        };
        scope.PropertyChanged += (_, e) =>
        {
            if (e.Property == ComboCard.SelectedItemProperty && Array.IndexOf(scopes, scope.SelectedItem) is var i and >= 0)
                Save(o => o with { Scope = i switch { 1 => PackageScope.User, 2 => PackageScope.Machine, _ => PackageScope.Default } });
        };
        panel.Children.Add(scope);

        var arguments = new TextCard { Text = "Argumentos personalizados", Value = Current().CustomArguments };
        arguments.PropertyChanged += (_, e) =>
        {
            if (e.Property == TextCard.ValueProperty)
                Save(o => o with { CustomArguments = string.IsNullOrWhiteSpace(arguments.Value) ? null : arguments.Value.Trim() });
        };
        panel.Children.Add(arguments);
    }

    /// <summary>Caminho personalizado do executável; só aparece quando a permissão dos Direitos de administrador está ligada.</summary>
    private void AddCustomPathCard(ManagersViewModel model, ManagerHealthRow row, string name)
    {
        if (row.ProviderId == ProviderIds.MicrosoftStore)
            return;

        var note = new TextBlock { TextWrapping = TextWrapping.Wrap, Opacity = 0.85, IsVisible = false };
        var card = new TextCard { Text = $"Caminho personalizado do executável do {name}", Placeholder = "C:\\...\\executável.exe", IsVisible = false };
        var pick = new ButtonCard { Text = $"Escolher o executável do {name}", ButtonText = "Selecionar", IsVisible = false };
        var reset = new ButtonCard { Text = "Voltar ao executável padrão", ButtonText = "Restaurar", IsVisible = false };
        Body.Children.Add(card);
        Body.Children.Add(pick);
        Body.Children.Add(reset);
        Body.Children.Add(note);

        async Task Apply(string? path)
        {
            var error = await model.SetCustomPathAsync(row.ProviderId, path);
            note.Text = error ?? (string.IsNullOrEmpty(path) ? "Usando o executável padrão." : "Caminho salvo.");
            note.IsVisible = true;
            await Load();
        }

        async Task Load()
        {
            var (allowed, current) = await model.GetCustomPathAsync(row.ProviderId);
            card.IsVisible = pick.IsVisible = reset.IsVisible = allowed;
            if (allowed && card.Value != current)
                card.Value = current;
        }

        card.PropertyChanged += async (_, e) =>
        {
            if (e.Property == TextCard.ValueProperty && card.IsVisible)
            {
                var (_, saved) = await model.GetCustomPathAsync(row.ProviderId);
                if ((card.Value ?? string.Empty) != saved)
                    await Apply(card.Value);
            }
        };
        pick.ButtonClick += async (_, _) =>
        {
            if (TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage)
                return;

            var files = await storage.OpenFilePickerAsync(new Avalonia.Platform.Storage.FilePickerOpenOptions
            {
                Title = $"Escolher o executável do {name}",
                AllowMultiple = false,
                FileTypeFilter = [new Avalonia.Platform.Storage.FilePickerFileType("Executáveis") { Patterns = ["*.exe"] }],
            });
            if (files.Count > 0 && files[0].TryGetLocalPath() is { } path)
                await Apply(path);
        };
        reset.ButtonClick += async (_, _) => await Apply(null);
        _ = Load();
    }

    private static void AddWinGetOptions(StackPanel panel, ManagersViewModel model, ManagerHealthRow row)
    {
        string[] tools = ["Padrão", "Pinget"];
        var tool = new ComboCard
        {
            Text = "Ferramenta de linha de comando do WinGet",
            ItemsSource = tools,
            SelectedItem = tools[ManagerPreferencesStore.Get(row.ProviderId).UsePinget ? 1 : 0],
        };
        tool.PropertyChanged += async (_, e) =>
        {
            if (e.Property != ComboCard.SelectedItemProperty)
                return;

            ManagerPreferencesStore.Update(row.ProviderId, p => p with { UsePinget = Equals(tool.SelectedItem, "Pinget") });
            await model.RefreshAsync();
            model.NotifyManagersChanged();
        };
        panel.Children.Add(tool);
        panel.Children.Add(new ComboCard { Text = "API COM do WinGet", UnavailableValue = "Padrão" });
        panel.Children.Add(new ButtonCard
        {
            Text = "Redefinir o WinGet (pode ajudar se nenhum pacote for listado)",
            ButtonText = "Redefinir",
            Command = row.RepairCommand,
        });
        panel.Children.Add(new ToggleCard { Text = "Forçar o local de instalação ao atualizar pacotes com local personalizado", Unavailable = true });
        panel.Children.Add(new ToggleCard { Text = "Baixar o manifesto completo do pacote junto com o instalador", Unavailable = true });
        panel.Children.Add(new TextCard { Text = "Parar de oferecer uma atualização que nunca se aplica após este número de tentativas", Placeholder = "3", Unavailable = true });
    }

    private static SettingsCard SourcesCard(ManagersViewModel model, string id, string name)
    {
        var list = new ItemsControl
        {
            ItemsSource = model.Sources,
            ItemTemplate = new FuncDataTemplate<SourceRow>((source, _) =>
            {
                var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("160,*,Auto"), MinHeight = 32 };
                if (source is null)
                    return grid;

                var delete = IconButton("owner/Lixeira", "Remover fonte");
                delete.Click += async (_, _) => await model.RemoveSourceAsync(source);
                grid.Children.Add(new TextBlock { Text = source.Name, VerticalAlignment = VerticalAlignment.Center });
                var address = new SelectableTextBlock { Text = source.Url, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
                Grid.SetColumn(address, 1);
                grid.Children.Add(address);
                Grid.SetColumn(delete, 2);
                grid.Children.Add(delete);
                return grid;
            }),
        };

        (string Name, string Url)[] known = id == ProviderIds.WinGet
            ? [("winget", "https://cdn.winget.microsoft.com/cache"), ("msstore", "https://storeedgefd.dsp.mp.microsoft.com/v9.0")]
            : id == ProviderIds.Chocolatey ? [("chocolatey", "https://community.chocolatey.org/api/v2/")]
            : [("PoshTestGallery", "https://www.poshtestgallery.com/api/v2")];
        var sourceName = new TextBox { PlaceholderText = "Nome da fonte" };
        var sourceUrl = new TextBox { PlaceholderText = "URL da fonte" };
        var choice = new ComboBox
        {
            ItemsSource = new[] { "Outra" }.Concat(known.Select(k => k.Name)).ToList(),
            SelectedIndex = 0,
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        choice.SelectionChanged += (_, _) =>
        {
            var index = choice.SelectedIndex - 1;
            (sourceName.Text, sourceUrl.Text) = index >= 0 ? (known[index].Name, known[index].Url) : (string.Empty, string.Empty);
            sourceName.IsEnabled = sourceUrl.IsEnabled = index < 0;
        };
        var error = new TextBlock { TextWrapping = TextWrapping.Wrap, IsVisible = false };
        var confirm = new Button { Content = "Adicionar", Classes = { "accent" } };
        var cancel = new Button { Content = "Cancelar" };
        var form = new StackPanel
        {
            Spacing = 8,
            IsVisible = false,
            Children =
            {
                choice, sourceName, sourceUrl, error,
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, HorizontalAlignment = HorizontalAlignment.Right, Children = { cancel, confirm } },
            },
        };
        var addButton = new Button { Content = "Adicionar fonte" };
        var reload = IconButton("mcp/arrow_sync_20_regular", "Recarregar fontes");
        reload.Command = model.LoadSourcesCommand;
        addButton.Click += (_, _) => form.IsVisible = true;
        cancel.Click += (_, _) =>
        {
            form.IsVisible = false;
            choice.SelectedIndex = 0;
        };
        confirm.Click += async (_, _) =>
        {
            var newName = sourceName.Text?.Trim() ?? string.Empty;
            var address = sourceUrl.Text?.Trim() ?? string.Empty;
            error.Text = newName.Length == 0 ? "Informe um nome para a nova fonte"
                : !Uri.TryCreate(address, UriKind.Absolute, out _) ? "Informe a URL completa da fonte, incluindo o protocolo (por exemplo https://)"
                : null;
            error.IsVisible = error.Text is not null;
            if (error.IsVisible)
                return;

            form.IsVisible = false;
            choice.SelectedIndex = 0;
            await model.AddSourceAsync(newName, address);
        };

        _ = model.LoadSourcesAsync();
        var header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Children = { addButton, reload } };
        var card = Card($"Gerenciar fontes do {name}", null, header, 0, 1);
        card.Description = new StackPanel { Spacing = 8, Margin = new Thickness(0, 8, 0, 0), Children = { list, form } };
        card.Margin = new Thickness(0, 0, 0, 16);
        return card;
    }

    private static SettingsCard Card(string header, string? description, Control? content, int index, int count)
    {
        var top = index == 0 ? 8 : 0;
        var bottom = index == count - 1 ? 8 : 0;
        var card = new SettingsCard
        {
            Header = header,
            Content = content,
            CornerRadius = new CornerRadius(top, top, bottom, bottom),
            BorderThickness = new Thickness(1, index == 0 ? 1 : 0, 1, 1),
        };
        if (description is not null)
            card.Description = description;
        return card;
    }

    private static ToggleCard Toggle(string text, bool value, Action<bool> changed)
    {
        var card = new ToggleCard { Text = text, IsChecked = value };
        card.PropertyChanged += (_, e) =>
        {
            if (e.Property == ToggleCard.IsCheckedProperty)
                changed(card.IsChecked);
        };
        return card;
    }

    private static TextBlock Heading(string text) =>
        new() { Text = text, FontSize = 14, FontWeight = FontWeight.SemiBold, Margin = new Thickness(28, 24, 4, 8) };

    private static SvgIcon Icon(string name, double size) => new() { Path = Icons + name + ".svg", Width = size, Height = size };

    private static Button IconButton(string icon, string label)
    {
        var button = new Button { Content = Icon(icon, 16), Padding = new Thickness(6), Background = Brushes.Transparent, BorderThickness = new Thickness(0) };
        AutomationProperties.SetName(button, label);
        ToolTip.SetTip(button, label);
        return button;
    }

    private static string IconName(string id) => id switch
    {
        ProviderIds.WinGet => "collections_20_regular",
        ProviderIds.MicrosoftStore => "apps_20_regular",
        ProviderIds.WindowsPowerShell or ProviderIds.PowerShell7 => "mcp/code_20_regular",
        _ => "archive_20_regular",
    };

    private static string Description(string id) => id switch
    {
        ProviderIds.WinGet => "Gerenciador de pacotes oficial da Microsoft, com bibliotecas e programas conhecidos.",
        ProviderIds.MicrosoftStore => "Aplicativos da loja oficial do Windows.",
        ProviderIds.Chocolatey => "O gerenciador de pacotes clássico para Windows.",
        ProviderIds.WindowsPowerShell => "Módulos e scripts da PowerShell Gallery para o Windows PowerShell 5.x.",
        ProviderIds.PowerShell7 => "Módulos e scripts da PowerShell Gallery para o PowerShell 7.x.",
        _ => id,
    };
}
