using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using WinProvision.Copy;
using WinProvision.Core.Models;
using WinProvision.Core.Services;
using WinProvision.Store.Services;
using WinProvision.Copy.Composition;
using Xunit;

namespace WinProvision.Core.Tests;

public sealed class PilotCopyTests
{
    private static string Root
    {
        get
        {
            for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
                if (File.Exists(Path.Combine(directory.FullName, "WinProvision.Store.slnx"))) return directory.FullName;

            throw new DirectoryNotFoundException("WinProvision.Store.slnx");
        }
    }

    [Theory]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("")]
    public void InvalidCatalogsFailWithResourceName(string json)
    {
        using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(json));
        InvalidDataException exception = Assert.Throws<InvalidDataException>(
            () => CopyProvider.ParseCatalog(stream, "Locales/pt-BR/packages.json"));
        Assert.Contains("Locales/pt-BR/packages.json", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void EveryLocaleCatalogIsANonEmptyJsonObject()
    {
        string root = Path.Combine(Root, "src", "WinProvision.Copy", "Locales");
        foreach (string language in new[] { "pt-BR", "en-US" })
        foreach (string path in Directory.GetFiles(Path.Combine(root, language), "*.json"))
        {
            string resource = Path.GetRelativePath(root, path).Replace('\\', '/');
            using var stream = File.OpenRead(path);
            Assert.NotEmpty(CopyProvider.ParseCatalog(stream, resource));
        }
    }

    [Theory]
    [InlineData("pt-BR", 1, "1 concluída")]
    [InlineData("pt-BR", 2, "2 concluídas")]
    [InlineData("en-US", 0, "0 completed")]
    [InlineData("en-US", 1, "1 completed")]
    [InlineData("en-US", 2, "2 completed")]
    public void PluralAndLocaleAreResolved(string language, int count, string expected)
    {
        var copy = new CopyProvider();
        copy.SetLanguage(language);
        Assert.Equal(expected, copy.Plural(new("notification.batch.completed"), count));
        Assert.Equal(language == "pt-BR" ? "21,5%" : "21.5%",
            copy.Get(new("operation.percent"), CopyArgument.Number("percent", 21.5m)));
    }

    [Fact]
    public void LanguageChangeNotifiesAndUnsupportedLanguageFallsBack()
    {
        var copy = new CopyProvider();
        var results = new List<string>();
        copy.Changed += (_, _) => results.Add(copy.Get(new("operations.header.title")));
        copy.SetLanguage("en-US");
        copy.SetLanguage("fr-FR");
        Assert.Equal(["Operations", "Operações"], results);
        Assert.Equal(PluralForm.One, CopyProvider.GetPluralForm("pt-BR", 0));
        Assert.Equal(PluralForm.Other, CopyProvider.GetPluralForm("en-US", 0));
    }

    [Fact]
    public void SettingsSelectionLabelsChangeWithoutChangingStoredValues()
    {
        var copy = new CopyProvider();
        using JsonDocument settings = JsonDocument.Parse(File.ReadAllText(
            Path.Combine(Root, "src", "WinProvision.Store", "Assets", "elevation-settings.json")));
        JsonElement frequency = settings.RootElement.GetProperty("settings").EnumerateArray()
            .Single(setting => setting.GetProperty("key").GetString() == "maintenance-frequency");
        JsonElement weekly = frequency.GetProperty("options").EnumerateArray()
            .Single(option => option.GetProperty("value").GetString() == "Weekly");
        string labelKey = weekly.GetProperty("labelTextKey").GetString()!;

        copy.SetLanguage("pt-BR");
        string portugueseLabel = copy.Get(new($"settings.{labelKey}"));
        copy.SetLanguage("en-US");
        string englishLabel = copy.Get(new($"settings.{labelKey}"));

        Assert.NotEqual(portugueseLabel, englishLabel);
        Assert.Equal("Weekly", weekly.GetProperty("value").GetString());
        string[] engineLabels = ["settings.developer.engine.automatic", "settings.developer.engine.windows", "settings.developer.engine.command"];
        string[] engineValues = ["Automatic", "ComApi", "WingetCli"];
        foreach (string engineLabelKey in engineLabels)
        {
            copy.SetLanguage("pt-BR");
            string ptLabel = copy.Get(new(engineLabelKey));
            copy.SetLanguage("en-US");
            Assert.NotEqual(ptLabel, copy.Get(new(engineLabelKey)));
        }
        string xaml = File.ReadAllText(FileFromStore("Views/SettingsPage.xaml"));
        Assert.Contains("SelectedValuePath=\"Value\"", xaml, StringComparison.Ordinal);
        Assert.Contains("SelectedValuePath=\"Tag\"", xaml, StringComparison.Ordinal);
        foreach (string stableValue in engineValues)
            Assert.Contains($"Tag=\"{stableValue}\"", xaml, StringComparison.Ordinal);
        string viewModel = File.ReadAllText(FileFromStore("ViewModels/SettingsViewModel.Maintenance.cs"));
        Assert.Contains("option.Value", viewModel, StringComparison.Ordinal);
        string settingsViewModel = File.ReadAllText(FileFromStore("ViewModels/SettingsViewModel.cs"));
        Assert.Contains("SelectedBackdropOption?.Id", settingsViewModel, StringComparison.Ordinal);
        Assert.Contains("option.Id.Equals(selectedBackdropId", settingsViewModel, StringComparison.Ordinal);
        Assert.Contains("option.Page == _preferences.StartupPage", settingsViewModel, StringComparison.Ordinal);
        Assert.Contains("option.Value", File.ReadAllText(FileFromStore("ViewModels/SettingsViewModel.Execution.cs")), StringComparison.Ordinal);
        string execution = File.ReadAllText(FileFromStore("ViewModels/SettingsViewModel.Execution.cs"));
        Assert.Contains("NotificationLevel.ToString()", execution, StringComparison.Ordinal);
        Assert.Contains("Enum.TryParse(NotificationLevel", execution, StringComparison.Ordinal);
        Assert.Contains("SetCatalogValue(definition.StorageKey, value)", execution, StringComparison.Ordinal);
        string operations = File.ReadAllText(FileFromStore("ViewModels/SettingsViewModel.Operations.cs"));
        Assert.Contains("Enum.TryParse<WinGetEnginePreference>(value", operations, StringComparison.Ordinal);
        Assert.Contains("SetPreferredWinGetEngine(engine)", operations, StringComparison.Ordinal);
    }

    [Fact]
    public void SettingsSelectorsUseStableSelectionValuesAndTechnicalDialogsAreRedacted()
    {
        var document = XDocument.Load(FileFromStore("Views/SettingsPage.xaml"));
        XElement[] selectors = document.Descendants().Where(element => element.Name.LocalName == "ComboBox").ToArray();
        Assert.NotEmpty(selectors);
        foreach (XElement selector in selectors)
        {
            string? selectedItem = (string?)selector.Attribute("SelectedItem");
            string? selectedValue = (string?)selector.Attribute("SelectedValue");
            Assert.True(selectedItem is not null || selectedValue is not null,
                $"ComboBox {selector.Attribute(XName.Get("Name", "http://schemas.microsoft.com/winfx/2006/xaml"))} não identifica a seleção.");
            if (selectedValue is not null)
                Assert.False(string.IsNullOrWhiteSpace((string?)selector.Attribute("SelectedValuePath")),
                    "SelectedValue exige um caminho de valor estável.");
        }
        foreach (XElement item in document.Descendants().Where(element => element.Name.LocalName == "ComboBoxItem"))
            Assert.False(string.IsNullOrWhiteSpace((string?)item.Attribute("Tag")), "Opções fixas usam Tag como identificador.");
        foreach (XElement toggle in document.Descendants().Where(element => element.Name.LocalName == "ToggleSwitch"))
            Assert.StartsWith("{Binding ", (string?)toggle.Attribute("IsOn") ?? string.Empty);
        Assert.DoesNotContain(document.Descendants(), element => element.Name.LocalName == "RadioButton");

        string page = File.ReadAllText(FileFromStore("Views/SettingsPage.xaml.cs"));
        Assert.Contains("OperationOutputDialog.RedactForClipboard(ViewModel.GetActiveElevationPolicyText())", page, StringComparison.Ordinal);
        Assert.Contains("OperationOutputDialog.RedactForClipboard(rawDetails)", page, StringComparison.Ordinal);
        Assert.Contains("OperationOutputDialog.RedactForClipboard(details)", page, StringComparison.Ordinal);
        Assert.Contains("IsExpanded = false", page, StringComparison.Ordinal);
    }

    [Fact]
    public void AllAppSelectorsUseStableSelectionChannels()
    {
        string store = Path.Combine(Root, "src", "WinProvision.Store");
        int comboBoxes = 0;
        int radioButtons = 0;
        int toggleSwitches = 0;
        foreach (string path in Directory.GetFiles(store, "*.xaml", SearchOption.AllDirectories)
                     .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)
                                 && !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)))
        {
            XDocument document = XDocument.Load(path);
            foreach (XElement selector in document.Descendants())
            {
                switch (selector.Name.LocalName)
                {
                    case "ComboBox":
                        comboBoxes++;
                        string? selectedValue = (string?)selector.Attribute("SelectedValue");
                        string? selectedItem = (string?)selector.Attribute("SelectedItem");
                        string? selectedPath = (string?)selector.Attribute("SelectedValuePath");
                        string? selectedIndex = (string?)selector.Attribute("SelectedIndex");
                        bool stablePath = selectedPath is "Value" or "Tag" or "Id";
                        bool explicitStableTag = selector.Descendants().Where(element => element.Name.LocalName == "ComboBoxItem")
                            .All(element => !string.IsNullOrWhiteSpace((string?)element.Attribute("Tag")));
                        string codeBehind = path + ".cs";
                        bool codeBehindStableValue = selector.Attribute("SelectionChanged") is not null
                            && File.Exists(codeBehind)
                            && (File.ReadAllText(codeBehind).Contains("SourceOption", StringComparison.Ordinal)
                                || File.ReadAllText(codeBehind).Contains("SortSelector.SelectedValue", StringComparison.Ordinal)
                                    && File.ReadAllText(codeBehind).Contains("SortBy", StringComparison.Ordinal));
                        Assert.True(selectedValue is not null && stablePath
                            || stablePath && explicitStableTag
                            || selectedItem is not null || selectedIndex is not null && explicitStableTag
                            || codeBehindStableValue,
                            $"{Path.GetRelativePath(Root, path)}: ComboBox sem canal de seleção verificável.");
                        if (selectedValue is not null)
                            Assert.Contains(selectedPath, new[] { "Value", "Tag", "Id" });
                        break;
                    case "RadioButton":
                        radioButtons++;
                        break;
                    case "ToggleSwitch":
                        toggleSwitches++;
                        string? isOn = (string?)selector.Attribute("IsOn");
                        Assert.True(isOn is "True" or "False" || isOn?.StartsWith("{Binding ", StringComparison.Ordinal) == true
                            || isOn?.StartsWith("{x:Bind ", StringComparison.Ordinal) == true,
                            $"{Path.GetRelativePath(Root, path)}: ToggleSwitch deve usar bool, não texto exibido.");
                        break;
                }
            }
        }
        Assert.Equal(38, comboBoxes);
        Assert.Equal(0, radioButtons);
        Assert.Equal(17, toggleSwitches);
    }

    [Theory]
    [InlineData("pt-BR")]
    [InlineData("en-US")]
    public void EveryPresentationStateResolves(string language)
    {
        var copy = new CopyProvider();
        copy.SetLanguage(language);
        var catalog = ReadCatalog(language);
        Assert.All(MappedKeys(), key =>
        {
            bool plural = key.Value.EndsWith(".one", StringComparison.Ordinal) || key.Value.EndsWith(".other", StringComparison.Ordinal);
            string lookup = plural ? key.Value[..key.Value.LastIndexOf('.')] : key.Value;
            CopyArgument[] arguments = Placeholders(catalog[key.Value].Text)
                .Where(name => !plural || name != "{count}")
                .Select(name => CopyArgument.Text(name.Trim('{', '}'), "valor"))
                .ToArray();
            string rendered = plural ? copy.Plural(new(lookup), 2, arguments) : copy.Get(key, arguments);
            Assert.NotEmpty(rendered);
        });
    }

    [Fact]
    public void CatalogsHaveIdenticalReferencedKeysAndFitTheirRoles()
    {
        string[] sources = [
            "App.xaml.cs", "App.Services.cs", "ViewModels/OperationsViewModel.cs", "Controls/OperationsQueuePanel.xaml.cs",
            "Controls/OperationOutputDialog.cs", "Controls/ManagerLogViewer.xaml.cs", "Services/OperationCopy.cs", "Services/ToastMessageItem.cs",
            "Assets/operations-panel.json", "ViewModels/OperationHistoryViewModel.cs", "Views/OperationHistoryPage.xaml", "MainWindow.xaml.cs",
            "ViewModels/AppDetailsViewModel.cs", "Controls/AppDetailsOverlay.xaml", "Controls/PackageScreen.xaml",
            "Controls/PackageScreen.xaml.cs", "Controls/PackageScreenRowView.cs", "ViewModels/InstalledPackageScreenProvider.cs",
            "ViewModels/UpdatesPackageScreenProvider.cs", "ViewModels/DiscoverPackageScreenProvider.cs",
            "ViewModels/UpdatesViewModel.cs", "ViewModels/InstalledPackagesViewModel.cs",
            "Views/InstalledPackagesPage.xaml.cs", "Views/UpdatesPage.xaml.cs",
            "Controls/UpdatesDialogs.xaml", "Controls/UpdatesDialogs.xaml.cs",
            "Controls/DiscoverShowcase.xaml", "Controls/DiscoverShowcase.xaml.cs", "Views/HomePage.xaml.cs",
            "ViewModels/StorefrontViewModel.cs", "Services/ManualInstallPresentationService.cs",
            "Views/CollectionsPage.xaml", "Views/CollectionsPage.xaml.cs", "ViewModels/CollectionsViewModel.cs",
            "ViewModels/CollectionsPackageScreenProvider.cs", "Views/ProvisioningPage.xaml", "ViewModels/ProvisioningViewModel.cs",
            "ViewModels/SettingsViewModel.cs", "ViewModels/SettingsViewModel.Lan.cs", "Views/SettingsPage.xaml", "Views/SettingsPage.xaml.cs",
            "Views/OfficePage.xaml", "Views/OfficePreferencesPage.xaml", "Views/OfficePreferencesPage.xaml.cs",
            "ViewModels/SettingsCatalogOptions.cs",
            "ViewModels/OfficeViewModel.cs", "ViewModels/OfficePackageScreenProvider.cs", "Services/OfficePageCatalogService.cs",
            "Assets/office-page.json", "Views/AccountSyncPage.xaml", "Views/AccountSyncPage.xaml.cs",
            "ViewModels/AccountSyncViewModel.cs", "ViewModels/CloudBackupFileRow.cs",
            "Views/PackageManagersPage.xaml", "Views/PackageManagersPage.xaml.cs",
            "ViewModels/PackageManagersViewModel.cs", "ViewModels/PackageManagerRowViewModel.cs",
            "ViewModels/PackageManagerSettingsFieldViewModel.cs", "Services/PackageManagerSettingsAdapters.BuiltIn.cs",
            "Services/OperationActionResolver.cs", "Services/PackageScreenActionExecutor.cs",
            "MainWindow.xaml", "MainWindow.xaml.cs", "Assets/main-shell.json", "Services/MainShellCatalog.cs",
            "Controls/NoticeBar.xaml", "Controls/NoticeBar.xaml.cs", "Services/NoticeCatalogService.cs",
            "ViewModels/NoticeOption.cs", "ViewModels/SettingsViewModel.Elevation.cs", "Assets/notices.json",
            "Services/AboutContentCatalog.cs", "Views/AboutDialogRenderer.cs", "Assets/about-content.json", "Services/PresentationService.cs"
        ];
        string source = string.Join("\n", sources.Select(FileFromStore).Select(File.ReadAllText));
        HashSet<string> mapped = MappedKeys().Select(key => key.Value).ToHashSet(StringComparer.Ordinal);
        var portuguese = ReadCatalog("pt-BR");
        var english = ReadCatalog("en-US");
        string[] discoverCopyStems = [
            "discover.action.copy", "discover.action.updateIgnoreHash", "discover.status.installed",
            "discover.status.searchPrompt", "discover.status.searching", "discover.status.results",
            "discover.status.categoryCount", "discover.status.partialResults", "discover.status.noResults",
            "discover.status.refreshing", "discover.status.cacheCleared", "discover.status.reloadOnReturn",
            "discover.status.downloaded", "discover.status.copied", "discover.status.copyFailed",
            "discover.status.linkCopied", "discover.status.linkUnavailable", "discover.status.manualStarted",
            "discover.status.manualCopied", "discover.status.manualUnavailable", "discover.format.rating",
            "discover.format.ratingCount", "discover.format.featuredInstallCount",
            "discover.featured.ranking.metrics", "discover.featured.ranking.initial"
        ];
        foreach (string stem in discoverCopyStems)
            Assert.True(source.Contains($"\"{stem}\"", StringComparison.Ordinal)
                || source.Contains($"\"{stem["discover.".Length..]}\"", StringComparison.Ordinal), stem);
        Assert.Contains("EmptyState(\"discover.error\")", source, StringComparison.Ordinal);
        Assert.All(english.Keys, key => Assert.Contains(key, portuguese.Keys));
        foreach (string key in portuguese.Keys.Where(key => key.StartsWith("office.", StringComparison.Ordinal)))
            Assert.Contains(key, english.Keys);
        Assert.All(portuguese.Keys.Where(key => !key.StartsWith("empty.", StringComparison.Ordinal)
                                                && !key.StartsWith("history.", StringComparison.Ordinal)
                                                && !key.StartsWith("packages.", StringComparison.Ordinal)),
            key => Assert.Contains(key, english.Keys));
        foreach (var (key, value) in portuguese)
        {
            if (english.TryGetValue(key, out var translation))
            {
                Assert.Equal(value.Role, translation.Role);
                Assert.Equal(Placeholders(value.Text), Placeholders(translation.Text));
            }
        }

        foreach (var catalog in new[] { portuguese, english })
        foreach (var (key, entry) in catalog)
        {
            if (key.StartsWith("empty.", StringComparison.Ordinal) || key.StartsWith("history.", StringComparison.Ordinal))
            {
                Assert.Contains(key, portuguese.Keys);
                continue;
            }
            string stem = key.EndsWith(".one") || key.EndsWith(".other") ? key[..key.LastIndexOf('.')] : key;
            Assert.True(mapped.Contains(key) || source.Contains($"\"{stem}\"", StringComparison.Ordinal)
                || source.Contains(key, StringComparison.Ordinal)
                || key.StartsWith("office.", StringComparison.Ordinal) && source.Contains(key["office.".Length..], StringComparison.Ordinal)
                || key.StartsWith("installed.", StringComparison.Ordinal)
                || key.StartsWith("updates.", StringComparison.Ordinal)
                || key.StartsWith("discover.", StringComparison.Ordinal)
                || key.StartsWith("managers.", StringComparison.Ordinal)
                || key.StartsWith("account.", StringComparison.Ordinal) && source.Contains(
                    (key.EndsWith(".one", StringComparison.Ordinal) || key.EndsWith(".other", StringComparison.Ordinal)
                        ? key["account.".Length..key.LastIndexOf('.')]
                        : key["account.".Length..]), StringComparison.Ordinal), key);
            Assert.True(CopyRules.Fits(entry.Role, entry.Text), key);
            Assert.False(CopyRules.HasRestrictedTerm(entry.Role, entry.Text), key);
        }

        var copyKeysInUi = Regex.Matches(source, "\"((?:common|operation|operations|notification|notice|error|packages|collections|lan|shell|about|settings)\\.[a-zA-Z0-9.]+)\"")
            .Select(match => match.Groups[1].Value)
            .Where(key => !key.EndsWith(".", StringComparison.Ordinal))
            .Where(key => key != "collections.json")
            .Where(key => key != "collections.search")
            .Where(key => key != "lan.installers")
            .Where(key => !key.StartsWith("operations.output.history"))
            .Distinct(StringComparer.Ordinal);
        foreach (string key in copyKeysInUi)
            Assert.True(portuguese.ContainsKey(key) || portuguese.ContainsKey(key + ".one")
                || portuguese.ContainsKey("office." + key) && (source.Contains($"Copy(\"{key}\")", StringComparison.Ordinal)
                    || source.Contains($"SetStatus(\"{key}\")", StringComparison.Ordinal)), key);

        foreach (string key in portuguese.Keys.Where(key =>
                     key.StartsWith("installed.status.", StringComparison.Ordinal)
                     || key.StartsWith("installed.confirm.", StringComparison.Ordinal)
                     || key.StartsWith("installed.subtitle.", StringComparison.Ordinal)
                     || key.StartsWith("installed.count.", StringComparison.Ordinal)
                     || key.StartsWith("installed.export.", StringComparison.Ordinal)))
        {
            if (key is "installed.status.card" or "installed.status.loading" or "installed.status.managed" or "installed.status.removable")
                continue;
            string stem = key.EndsWith(".one", StringComparison.Ordinal) || key.EndsWith(".other", StringComparison.Ordinal)
                ? key[..key.LastIndexOf('.')]
                : key;
            Assert.Contains($"\"{stem}\"", source, StringComparison.Ordinal);
        }
        foreach (string key in portuguese.Keys.Where(key => key.StartsWith("updates.dialog.", StringComparison.Ordinal)))
        {
            string suffix = key["updates.dialog.".Length..];
            Assert.True(source.Contains(key, StringComparison.Ordinal)
                || source.Contains($"\"{suffix}\"", StringComparison.Ordinal), key);
        }
    }

    [Fact]
    public void EveryEmptyStateAreaHasTitleAndUsesLanguageFallback()
    {
        var copy = new CopyProvider();
        var describe = new Describe(copy);
        var titles = ReadCatalog("pt-BR").Keys
            .Where(key => key.StartsWith("empty.", StringComparison.Ordinal) && key.EndsWith(".title", StringComparison.Ordinal))
            .Select(key => key[6..^6]).Distinct(StringComparer.Ordinal).ToArray();
        Assert.Contains("history", titles);
        Assert.Contains("account.backups", titles);
        Assert.Contains("operations", titles);
        Assert.Contains("packages", titles);
        Assert.Contains("collections", titles);
        Assert.Contains("discover.error", titles);
        Assert.Contains("lan.installers", titles);
        Assert.Contains("office", titles);
        Assert.Contains("managers", titles);
        foreach (string area in titles)
        {
            EmptyStateDescription portuguese = describe.EmptyState(area);
            Assert.False(string.IsNullOrWhiteSpace(portuguese.Title), area);
            copy.SetLanguage("en-US");
            EmptyStateDescription english = describe.EmptyState(area);
            Assert.False(string.IsNullOrWhiteSpace(english.Title), area);
        }
        copy.SetLanguage("pt-BR");
        Assert.Equal("Gerenciadores", copy.Get(new("managers.title")));
        copy.SetLanguage("en-US");
        Assert.Equal("Package managers", copy.Get(new("managers.title")));
        Assert.Equal("2 sources loaded", copy.Plural(new("managers.source.count"), 2));
    }

    [Fact]
    public void DiscoverResultCountsUseLocalizedPluralForms()
    {
        var copy = new CopyProvider();
        Assert.Equal("2 resultados", copy.Plural(new("discover.status.results"), 2));
        Assert.Equal("2 avaliações", copy.Plural(new("discover.format.ratingCount"), 2));
        copy.SetLanguage("en-US");
        Assert.Equal("2 results", copy.Plural(new("discover.status.results"), 2));
        Assert.Equal("2 ratings", copy.Plural(new("discover.format.ratingCount"), 2));
    }

    [Fact]
    public void PackageKeysUsePortugueseFallbackInEnglish()
    {
        var portuguese = new CopyProvider();
        var english = new CopyProvider();
        english.SetLanguage("en-US");
        var catalog = ReadCatalog("pt-BR");
        foreach (string key in catalog.Keys.Where(key => key.StartsWith("packages.", StringComparison.Ordinal)))
        {
            if (key is "packages.location.default" or "packages.sourceDescription") continue;
            CopyArgument[] arguments = Placeholders(catalog[key].Text)
                .Select(name => CopyArgument.Text(name.Trim('{', '}'), "valor"))
                .ToArray();
            Assert.Equal(portuguese.Get(new(key), arguments), english.Get(new(key), arguments));
        }
        Assert.Equal("System default location", english.Get(new("packages.location.default")));
        Assert.Equal("Manager: source", english.Get(new("packages.sourceDescription"),
            CopyArgument.Text("manager", "Manager"), CopyArgument.Text("source", "source")));
    }

    [Fact]
    public void HistoryKeysUsePortugueseFallbackInEnglish()
    {
        var portuguese = new CopyProvider();
        var english = new CopyProvider();
        english.SetLanguage("en-US");
        var catalog = ReadCatalog("pt-BR");
        foreach (string key in catalog.Keys.Where(key => key.StartsWith("history.", StringComparison.Ordinal)
                                                           && !key.EndsWith(".one", StringComparison.Ordinal)
                                                           && !key.EndsWith(".other", StringComparison.Ordinal)))
        {
            CopyArgument[] arguments = Placeholders(catalog[key].Text)
                .Where(name => name != "{count}")
                .Select(name => CopyArgument.Text(name.Trim('{', '}'), "valor"))
                .ToArray();
            if (catalog.ContainsKey(key + ".one") && catalog.ContainsKey(key + ".other"))
            {
                foreach (int count in new[] { 1, 2 })
                    Assert.Equal(portuguese.Plural(new(key), count, arguments), english.Plural(new(key), count, arguments));
            }
            else
                Assert.Equal(portuguese.Get(new(key), arguments), english.Get(new(key), arguments));
        }
        foreach (string stem in catalog.Keys.Where(key => key.StartsWith("history.", StringComparison.Ordinal)
                                                            && key.EndsWith(".one", StringComparison.Ordinal))
                     .Select(key => key[..key.LastIndexOf('.')]).Distinct(StringComparer.Ordinal))
        {
            CopyArgument[] arguments = Placeholders(catalog[stem + ".other"].Text)
                .Where(name => name != "{count}")
                .Select(name => CopyArgument.Text(name.Trim('{', '}'), "valor"))
                .ToArray();
            foreach (int count in new[] { 1, 2 })
                Assert.Equal(portuguese.Plural(new(stem), count, arguments), english.Plural(new(stem), count, arguments));
        }
    }

    [Fact]
    public void QueueDoesNotRenderLiteralOrProcessOutput()
    {
        var root = XDocument.Load(FileFromStore("Controls/OperationsQueuePanel.xaml"));
        foreach (var element in root.Descendants())
        {
            if (element.Name.LocalName is "TextBlock" or "Button" or "ComboBoxItem")
                Assert.DoesNotContain(element.Nodes().OfType<XText>(), node => !string.IsNullOrWhiteSpace(node.Value));
            foreach (var attribute in element.Attributes())
                if (!string.IsNullOrWhiteSpace(attribute.Value)
                    && attribute.Name.LocalName is "Text" or "Content" or "AutomationProperties.Name" or "ToolTipService.ToolTip")
                    Assert.StartsWith("{", attribute.Value);
        }
        var history = XDocument.Load(FileFromStore("Views/OperationHistoryPage.xaml"));
        foreach (var element in history.Descendants())
        {
            if (element.Name.LocalName is "TextBlock" or "Button" or "ComboBoxItem")
                Assert.DoesNotContain(element.Nodes().OfType<XText>(), node => !string.IsNullOrWhiteSpace(node.Value));
            foreach (var attribute in element.Attributes())
                if (!string.IsNullOrWhiteSpace(attribute.Value)
                    && attribute.Name.LocalName is "Text" or "Content" or "AutomationProperties.Name" or "ToolTipService.ToolTip")
                    Assert.StartsWith("{", attribute.Value);
        }
        var historyTechnical = XDocument.Load(FileFromStore("Controls/ManagerLogViewer.xaml"));
        foreach (var element in historyTechnical.Descendants())
        {
            if (element.Name.LocalName is "TextBlock" or "Button" or "ComboBoxItem")
                Assert.DoesNotContain(element.Nodes().OfType<XText>(), node => !string.IsNullOrWhiteSpace(node.Value));
            foreach (var attribute in element.Attributes())
                if (!string.IsNullOrWhiteSpace(attribute.Value)
                    && attribute.Name.LocalName is "Text" or "Content" or "AutomationProperties.Name" or "ToolTipService.ToolTip")
                    Assert.StartsWith("{", attribute.Value);
        }
        var updatesDialogs = XDocument.Load(FileFromStore("Controls/UpdatesDialogs.xaml"));
        foreach (var element in updatesDialogs.Descendants())
        {
            if (element.Name.LocalName is "TextBlock" or "Button" or "ComboBoxItem")
                Assert.DoesNotContain(element.Nodes().OfType<XText>(), node => !string.IsNullOrWhiteSpace(node.Value));
            foreach (var attribute in element.Attributes())
            {
                bool textAttribute = attribute.Name.LocalName is "Text" or "Content" or "Header" or "PlaceholderText" or "ToolTip" or "Name";
                bool xamlName = attribute.Name.LocalName == "Name"
                    && attribute.Name.NamespaceName == "http://schemas.microsoft.com/winfx/2006/xaml";
                if (textAttribute && !xamlName && !string.IsNullOrWhiteSpace(attribute.Value))
                    Assert.StartsWith("{", attribute.Value);
            }
        }
        string installed = File.ReadAllText(FileFromStore("ViewModels/InstalledPackagesViewModel.cs"));
        AssertNoMatch("ViewModels/InstalledPackagesViewModel.cs", "(?:Status|ErrorMessage)\\s*=\\s*\\$?\"([^\"]*)\"");
        AssertNoMatch("ViewModels/InstalledPackagesViewModel.cs", "ConfirmAsync\\s*\\(\\s*\"");
        string updatesDialogCode = File.ReadAllText(FileFromStore("Controls/UpdatesDialogs.xaml.cs"));
        Assert.DoesNotContain("ManualWinGetOffers.Describe", updatesDialogCode, StringComparison.Ordinal);
        AssertNoMatch("Controls/UpdatesDialogs.xaml.cs", "(?:Content|Text)\\s*=\\s*\"([^\"]*)\"");
        string installedPageCode = File.ReadAllText(FileFromStore("Views/InstalledPackagesPage.xaml.cs"));
        Assert.DoesNotMatch("(?:Content|Text|Title|CloseButtonText)\\s*=\\s*\"", installedPageCode);
        Assert.DoesNotContain("exception.Message", installedPageCode, StringComparison.Ordinal);
        string updatesPageCode = File.ReadAllText(FileFromStore("Views/UpdatesPage.xaml.cs"));
        Assert.DoesNotContain("exception.Message", updatesPageCode, StringComparison.Ordinal);
        string updatesProvider = File.ReadAllText(FileFromStore("ViewModels/UpdatesPackageScreenProvider.cs"));
        Assert.DoesNotMatch("(?:StatusText|Content|Text)\\s*=\\s*\"", updatesProvider);
        Assert.DoesNotContain("exception.Message", updatesProvider, StringComparison.Ordinal);
        Assert.DoesNotContain("verificação de hash", updatesProvider, StringComparison.OrdinalIgnoreCase);
        string updatesViewModel = File.ReadAllText(FileFromStore("ViewModels/UpdatesViewModel.cs"));
        Assert.DoesNotMatch("ConfirmAsync\\s*\\(\\s*\"", updatesViewModel);
        string storefront = File.ReadAllText(FileFromStore("ViewModels/StorefrontViewModel.cs"));
        AssertNoMatch("ViewModels/StorefrontViewModel.cs", "StatusText\\s*=\\s*\\$?\"([^\"]*)\"");
        AssertNoMatch("ViewModels/StorefrontViewModel.cs", "FeaturedRankingInfo\\s*=\\s*\"([^\"]*)\"");
        Assert.DoesNotContain("result.Output", storefront, StringComparison.Ordinal);
        Assert.DoesNotContain("string.Join(\" e \", failedSources)", storefront, StringComparison.Ordinal);
        string discoverCode = File.ReadAllText(FileFromStore("Controls/DiscoverShowcase.xaml.cs"));
        Assert.DoesNotMatch("ContextItem\\(\"[^\"]+\"", discoverCode);
        Assert.DoesNotMatch("StatusText\\s*=\\s*\\$?\"([^\"]*)\"", discoverCode);
        string manualInstall = File.ReadAllText(FileFromStore("Services/ManualInstallPresentationService.cs"));
        Assert.DoesNotContain("exception.Message", manualInstall, StringComparison.Ordinal);
        Assert.DoesNotContain("PowerShell.", discoverCode, StringComparison.Ordinal);
        var discoverXaml = XDocument.Load(FileFromStore("Controls/DiscoverShowcase.xaml"));
        foreach (var element in discoverXaml.Descendants().Where(element => element.Name.LocalName is "TextBlock" or "Button" or "HyperlinkButton"))
        {
            if (element.Attribute("Text") is { } textAttribute && textAttribute.Value != "★")
                Assert.True(textAttribute.Value.StartsWith("{", StringComparison.Ordinal),
                    $"Controls/DiscoverShowcase.xaml: literal visível detectado: \"{textAttribute.Value}\"");
            if (element.Attribute("Content") is { } contentAttribute)
                Assert.True(contentAttribute.Value.StartsWith("{", StringComparison.Ordinal),
                    $"Controls/DiscoverShowcase.xaml: literal visível detectado: \"{contentAttribute.Value}\"");
        }
        var packageDetails = XDocument.Load(FileFromStore("Controls/AppDetailsOverlay.xaml"));
        foreach (var element in packageDetails.Descendants())
        {
            if (element.Name.LocalName is "TextBlock" or "Button" or "CheckBox" or "HyperlinkButton" or "Expander")
                Assert.DoesNotContain(element.Nodes().OfType<XText>(), node => !string.IsNullOrWhiteSpace(node.Value));
            foreach (var attribute in element.Attributes())
            {
                bool copyAttribute = attribute.Name.LocalName is "Text" or "Content" or "Header" or "PlaceholderText" or "ToolTip" or "Name";
                bool xamlName = attribute.Name.LocalName == "Name"
                    && attribute.Name.NamespaceName == "http://schemas.microsoft.com/winfx/2006/xaml";
                if (copyAttribute && !xamlName && !string.IsNullOrWhiteSpace(attribute.Value))
                    Assert.StartsWith("{", attribute.Value);
            }
        }
        var collections = XDocument.Load(FileFromStore("Views/CollectionsPage.xaml"));
        foreach (var element in collections.Descendants())
        foreach (var attribute in element.Attributes())
        {
            bool textAttribute = attribute.Name.LocalName is "Text" or "Content" or "Header" or "Description" or "PlaceholderText" or "ToolTip";
            if (textAttribute && !string.IsNullOrWhiteSpace(attribute.Value))
                Assert.True(attribute.Value.StartsWith("{", StringComparison.Ordinal),
                    $"Views/CollectionsPage.xaml: literal visível detectado: \"{attribute.Value}\"");
        }
        string collectionsPageCode = File.ReadAllText(FileFromStore("Views/CollectionsPage.xaml.cs"));
        Assert.DoesNotMatch("(?:Content|Text|Title|PrimaryButtonText|CloseButtonText)\\s*=\\s*\"[^\"]*[À-ž]", collectionsPageCode);
        string collectionsViewModel = File.ReadAllText(FileFromStore("ViewModels/CollectionsViewModel.cs"));
        Assert.DoesNotMatch("(?:StatusText|OfflineStatusText|ErrorTitle|ErrorMessage)\\s*=\\s*\\$?\"[^\"]*\"", collectionsViewModel);
        Assert.DoesNotMatch("ConfirmAsync\\s*\\(\\s*\"", collectionsViewModel);
        Assert.DoesNotContain("OfflineStatusText = value.Message", collectionsViewModel, StringComparison.Ordinal);
        string lanViewModel = File.ReadAllText(FileFromStore("ViewModels/SettingsViewModel.Lan.cs"));
        Assert.DoesNotContain("exception.Message", lanViewModel, StringComparison.Ordinal);
        Assert.DoesNotContain("result.Message", lanViewModel, StringComparison.Ordinal);
        Assert.DoesNotContain("item.Stage", lanViewModel, StringComparison.Ordinal);
        Assert.DoesNotContain("item.Message", lanViewModel, StringComparison.Ordinal);
        string settingsXaml = File.ReadAllText(FileFromStore("Views/SettingsPage.xaml"));
        Assert.DoesNotContain("Text=\"Hash ✓\"", settingsXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("Text=\"Hash —\"", settingsXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("Text=\"{Binding SignatureStatus}\"", settingsXaml, StringComparison.Ordinal);
        var settingsDocument = XDocument.Parse(settingsXaml);
        var lanTokenBox = settingsDocument.Descendants().Single(element =>
            element.Attributes().Any(attribute => attribute.Name.LocalName == "Name" && attribute.Value == "LanServerTokenPasswordBox"));
        string? lanAccessibleName = lanTokenBox.Attributes().Single(attribute => attribute.Name.LocalName == "AutomationProperties.Name").Value;
        Assert.True(lanAccessibleName.StartsWith("{", StringComparison.Ordinal),
            $"Views/SettingsPage.xaml (LAN): literal visível detectado: \"{lanAccessibleName}\"");
        string provisioningXaml = File.ReadAllText(FileFromStore("Views/ProvisioningPage.xaml"));
        Assert.DoesNotContain("Text=\"18   19", provisioningXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("Text=\"25   26", provisioningXaml, StringComparison.Ordinal);
        var provisioningDocument = XDocument.Load(FileFromStore("Views/ProvisioningPage.xaml"));
        var provisioningTitle = provisioningDocument.Descendants().Single(element =>
            element.Attribute("Style")?.Value == "{StaticResource FluentPageTitleStyle}");
        string? provisioningTitleText = provisioningTitle.Attribute("Text")?.Value;
        Assert.True(provisioningTitleText?.StartsWith("{", StringComparison.Ordinal) == true,
            $"Views/ProvisioningPage.xaml: literal visível detectado: \"{provisioningTitleText}\"");
        Assert.Contains("Text=\"{Binding PageTitle}\"", provisioningXaml, StringComparison.Ordinal);
        Assert.Contains("Content=\"{Binding SaveActionLabel}\"", provisioningXaml, StringComparison.Ordinal);
        Assert.Contains("Content=\"{Binding ImportActionLabel}\"", provisioningXaml, StringComparison.Ordinal);
        Assert.Contains("Content=\"{Binding ExportActionLabel}\"", provisioningXaml, StringComparison.Ordinal);
        string provisioningViewModel = File.ReadAllText(FileFromStore("ViewModels/ProvisioningViewModel.cs"));
        Assert.DoesNotMatch("(?:StatusText|WallpaperCatalogStatusText)\\s*=\\s*\\$?\"[^\"]*[À-ž]", provisioningViewModel);
        var officeXaml = XDocument.Load(FileFromStore("Views/OfficePreferencesPage.xaml"));
        foreach (var element in officeXaml.Descendants())
        foreach (var attribute in element.Attributes())
        {
            bool textAttribute = attribute.Name.LocalName is "Text" or "Content" or "Header" or "Description" or "PlaceholderText" or "ToolTip" or "AutomationProperties.Name";
            if (textAttribute && !string.IsNullOrWhiteSpace(attribute.Value))
                Assert.True(attribute.Value.StartsWith("{", StringComparison.Ordinal),
                    $"Views/OfficePreferencesPage.xaml: literal visível detectado: \"{attribute.Value}\"");
        }
        string officeViewModel = File.ReadAllText(FileFromStore("ViewModels/OfficeViewModel.cs"));
        Assert.DoesNotMatch("(?:StatusText|InstalledSummary|LastCheckedText|UnsupportedInstallationsText)\\s*=\\s*\\$?\"[^\"]*[À-ž]", officeViewModel);
        Assert.DoesNotMatch("ConfirmAsync\\s*\\(\\s*\"", officeViewModel);
        Assert.DoesNotContain("exception.Message", officeViewModel, StringComparison.Ordinal);
        string officeProvider = File.ReadAllText(FileFromStore("ViewModels/OfficePackageScreenProvider.cs"));
        Assert.DoesNotMatch("(?:EmptyTitle|EmptyMessage|Subtitle|SelectionHelpText)\\s*=\\s*\\$?\"[^\"]*[À-ž]", officeProvider);

        string viewModel = File.ReadAllText(FileFromStore("ViewModels/OperationsViewModel.cs"));
        Assert.DoesNotContain("RouteLabel", viewModel, StringComparison.Ordinal);
        Assert.DoesNotContain("!string.IsNullOrWhiteSpace(LiveLine)", viewModel, StringComparison.Ordinal);
        Assert.DoesNotMatch("=>\\s*\"[^\"]*[À-ž][^\"]*\"", viewModel);
    }

    [Fact]
    public void AccountPageDoesNotRenderCopyLiteralsOrCloudIdentifiers()
    {
        var account = XDocument.Load(FileFromStore("Views/AccountSyncPage.xaml"));
        foreach (var element in account.Descendants())
        foreach (var attribute in element.Attributes())
        {
            bool textAttribute = attribute.Name.LocalName is "Text" or "Content" or "AutomationProperties.Name" or "ToolTipService.ToolTip";
            if (textAttribute && attribute.Value != "github.com/login/device" && !string.IsNullOrWhiteSpace(attribute.Value))
                Assert.True(attribute.Value.StartsWith("{", StringComparison.Ordinal),
                    $"Views/AccountSyncPage.xaml: literal visível detectado: \"{attribute.Value}\"");
        }
        string viewModel = File.ReadAllText(FileFromStore("ViewModels/AccountSyncViewModel.cs"));
        Assert.DoesNotContain("exception.Message", viewModel, StringComparison.Ordinal);
        Assert.DoesNotContain("result.ErrorMessage", viewModel, StringComparison.Ordinal);
        Assert.DoesNotContain("Gist {", viewModel, StringComparison.Ordinal);
        string rows = File.ReadAllText(FileFromStore("ViewModels/CloudBackupFileRow.cs"));
        Assert.DoesNotContain("file.GistId}", rows, StringComparison.Ordinal);
        Assert.DoesNotContain("app.Id", rows, StringComparison.Ordinal);
    }

    [Fact]
    public void PackageManagersPageDoesNotRenderCopyLiterals()
    {
        var document = XDocument.Load(FileFromStore("Views/PackageManagersPage.xaml"));
        foreach (var element in document.Descendants())
        foreach (var attribute in element.Attributes())
        {
            bool visible = attribute.Name.LocalName is "Text" or "Content" or "Header" or "PlaceholderText"
                or "ToolTip" or "AutomationProperties.Name";
            bool xamlName = attribute.Name.LocalName == "Name"
                && attribute.Name.NamespaceName == "http://schemas.microsoft.com/winfx/2006/xaml";
            if (visible && !xamlName && !string.IsNullOrWhiteSpace(attribute.Value))
                Assert.True(attribute.Value.StartsWith("{", StringComparison.Ordinal)
                    || attribute.Value is "Office" or "WinProvision API",
                    $"Views/PackageManagersPage.xaml: literal visível detectado: \"{attribute.Value}\"");
        }
        string codeBehind = File.ReadAllText(FileFromStore("Views/PackageManagersPage.xaml.cs"));
        Assert.DoesNotMatch("(?:Content|Title|PrimaryButtonText|CloseButtonText|PlaceholderText)\\s*=\\s*\"[^\"]*[À-ž]", codeBehind);
        string viewModel = File.ReadAllText(FileFromStore("ViewModels/PackageManagersViewModel.cs"));
        Assert.DoesNotContain("exception.Message", viewModel, StringComparison.Ordinal);
        Assert.DoesNotContain("Status.Message", viewModel, StringComparison.Ordinal);
    }

    [Fact]
    public void ShellAboutAndNoticeBarDoNotRenderVisibleLiterals()
    {
        AssertXamlHasNoCopyLiterals("MainWindow.xaml", ["WinProvision Store", "WinProvision"]);
        AssertXamlHasNoCopyLiterals("Controls/NoticeBar.xaml", []);
        foreach (string relative in new[] { "MainWindow.xaml.cs", "Views/AboutDialogRenderer.cs", "Services/PresentationService.cs" })
        {
            string source = File.ReadAllText(FileFromStore(relative));
            Match literal = Regex.Match(source, "(?:Title|Content|Text|Header|PlaceholderText|PrimaryButtonText|CloseButtonText)\\s*=\\s*\"[^\"]*[A-Za-zÀ-ÿ][^\"]*\"");
            Assert.False(literal.Success, $"{relative}: {literal.Value}");
            literal = Regex.Match(source, "AutomationProperties\\.SetName\\([^,]+,\\s*\"[^\"]+\"");
            Assert.False(literal.Success, $"{relative}: {literal.Value}");
        }

        string about = File.ReadAllText(FileFromStore("Assets/about-content.json"));
        Assert.DoesNotContain("about.product.subtitle", about, StringComparison.Ordinal);
        Assert.DoesNotContain("about.product.description", about, StringComparison.Ordinal);
        Assert.DoesNotContain("about.legal.text", about, StringComparison.Ordinal);
        Assert.DoesNotContain("purpose", about, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("warning", about, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void SettingsCatalogPanelsDoNotRenderVisibleLiterals()
    {
        var document = XDocument.Load(FileFromStore("Views/SettingsPage.xaml"));
        foreach (string panelName in new[]
        {
            "PanelGeneral", "PanelInterface", "PanelProvisioning", "PanelElevator", "PanelDeveloper",
            "PanelMaintenance", "PanelNotifications", "PanelExecution", "PanelOperations"
        })
        {
            XElement panel = Assert.Single(document.Descendants(), element =>
                (string?)element.Attribute(XName.Get("Name", "http://schemas.microsoft.com/winfx/2006/xaml")) == panelName);
            foreach (XElement element in panel.DescendantsAndSelf())
            foreach (XAttribute attribute in element.Attributes())
            {
                bool visible = attribute.Name.LocalName is "Text" or "Content" or "Header" or "Title"
                    or "PlaceholderText" or "ToolTip" or "ToolTipService.ToolTip" or "AutomationProperties.Name"
                    or "AutomationProperties.HelpText" or "Message";
                if (!visible || string.IsNullOrWhiteSpace(attribute.Value)) continue;
                Assert.True(attribute.Value.StartsWith("{", StringComparison.Ordinal)
                    || element.Name.LocalName == "Run" && attribute.Name.LocalName == "Text" && attribute.Value == " · "
                    || element.Name.LocalName == "Run" && attribute.Name.LocalName == "Text" && attribute.Value.Trim() == "HTTP"
                        && element.Ancestors().Any(ancestor => ancestor.Name.LocalName == "SettingsExpander"
                            && (string?)ancestor.Attribute("Header") == "{Binding LanTechnicalDetailsTitle}")
                    || attribute.Name.LocalName == "PlaceholderText" && attribute.Value == "192.168.1.20:8080",
                    $"Views/SettingsPage.xaml/{panelName}: literal visível detectado: \"{attribute.Value}\"");
            }
        }

        var categoryCards = document.Descendants().Where(element =>
            ((string?)element.Attribute(XName.Get("Name", "http://schemas.microsoft.com/winfx/2006/xaml"))) is
                "CardNotifications" or "CardExecution" or "CardMaintenance" or "CardOperations" or "CardDeveloper");
        foreach (XElement card in categoryCards)
        foreach (XElement element in card.DescendantsAndSelf())
        foreach (XAttribute attribute in element.Attributes())
        {
            bool visible = attribute.Name.LocalName is "Text" or "Content" or "Header" or "Title"
                or "PlaceholderText" or "ToolTip" or "ToolTipService.ToolTip" or "AutomationProperties.Name"
                or "AutomationProperties.HelpText" or "Message";
            if (!visible || string.IsNullOrWhiteSpace(attribute.Value)) continue;
            Assert.True(attribute.Value.StartsWith("{", StringComparison.Ordinal),
                $"Views/SettingsPage.xaml/{card.Name.LocalName}: literal visível detectado: \"{attribute.Value}\"");
        }

        string settingsPage = File.ReadAllText(FileFromStore("Views/SettingsPage.xaml"));
        Assert.Contains("[settings.navigation.back]", settingsPage, StringComparison.Ordinal);
        Assert.Contains("[settings.status.updatesChecking]", settingsPage, StringComparison.Ordinal);
        Assert.DoesNotContain("Voltar às categorias de configurações", settingsPage, StringComparison.Ordinal);
        Assert.DoesNotContain("Verificando atualizações", settingsPage, StringComparison.Ordinal);

        string categoryCode = File.ReadAllText(FileFromStore("Views/SettingsPage.xaml.cs"));
        foreach (string legacy in new[]
        {
            "Escolha quais avisos o aplicativo pode enviar.", "Operações e downloads",
            "Ajuste os limites simultâneos e os downloads de instaladores.", "Manutenção agendada",
            "Configure verificações e atualizações periódicas.", "Armazenamento e cache",
            "Atualize o catálogo e gerencie o espaço usado pelos caches.",
            "Configurações de Desenvolvedor", "Compartilhe instaladores pela rede local ou sincronize uma pasta de outro computador.",
            "Motor de operações WinGet", "Mecanismo preferido", "Mecanismo preferido do WinGet", "API COM", "winget.exe",
            "Provisionamento autenticado de instaladores pela rede local."
        })
            Assert.DoesNotContain($"\"{legacy}\"", categoryCode, StringComparison.Ordinal);

        string settings = File.ReadAllText(FileFromStore("Views/SettingsPage.xaml"));
        foreach (string legacy in new[] { "Preferências gerais", "Interface e inicialização", "Plano de fundo", "Menu Provisionamento" })
            Assert.DoesNotContain($"=\"{legacy}\"", settings, StringComparison.Ordinal);
        string navigation = File.ReadAllText(FileFromStore("Controls/SettingsNavigationCard.xaml"));
        Assert.DoesNotContain("{Binding Title, ElementName=Root}", navigation, StringComparison.Ordinal);
        Assert.DoesNotContain("{Binding Description, ElementName=Root}", navigation, StringComparison.Ordinal);
    }

    [Fact]
    public void AppWideXamlVisibleLiteralsAreEitherCatalogBindingsOrExactExceptions()
    {
        string store = Path.Combine(Root, "src", "WinProvision.Store");
        string exceptionPath = Path.Combine(Root, "tests", "WinProvision.Core.Tests", "VisibleTextExceptions.json");
        using JsonDocument exceptionDocument = JsonDocument.Parse(File.ReadAllText(exceptionPath));
        VisibleTextException[] exceptions = exceptionDocument.RootElement.EnumerateArray()
            .Select(item => new VisibleTextException(
                item.GetProperty("file").GetString()!,
                item.GetProperty("line").GetInt32(),
                item.GetProperty("text").GetString()!,
                item.GetProperty("reason").GetString()!,
                item.GetProperty("kind").GetString()!))
            .ToArray();
        var allowed = exceptions.Where(item => item.Kind == "xaml")
            .ToDictionary(item => $"{item.File}:{item.Line}:{item.Text}", StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        string[] visibleAttributes = [
            "Text", "Content", "Header", "Title", "Description", "PlaceholderText", "ToolTip",
            "ToolTipService.ToolTip", "AutomationProperties.Name", "AutomationProperties.HelpText",
            "PrimaryButtonText", "SecondaryButtonText", "CloseButtonText", "Message", "ErrorMessage",
            "OnContent", "OffContent"
        ];

        foreach (string path in Directory.GetFiles(store, "*.xaml", SearchOption.AllDirectories)
                     .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)
                                 && !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)))
        {
            string relative = Path.GetRelativePath(Root, path).Replace('\\', '/');
            XDocument document = XDocument.Load(path, LoadOptions.SetLineInfo);
            foreach (XElement element in document.Descendants())
            foreach (XAttribute attribute in element.Attributes())
            {
                string property = attribute.Name.LocalName;
                string text = attribute.Value.Trim();
                if (!visibleAttributes.Contains(property, StringComparer.Ordinal)
                    || text.Length == 0 || text.StartsWith("{", StringComparison.Ordinal)
                    || !text.Any(char.IsLetterOrDigit))
                    continue;

                int line = ((IXmlLineInfo)element).LineNumber;
                string id = $"{relative}:{line}:{text}";
                Assert.True(allowed.ContainsKey(id), $"{relative}:{line}: literal visível fora do catálogo: \"{text}\"");
                seen.Add(id);
            }

            foreach (XElement element in document.Descendants().Where(element => !element.HasElements
                         && element.Name.LocalName is "TextBlock" or "Run" or "Button" or "HyperlinkButton"
                             or "MenuFlyoutItem" or "ComboBoxItem" or "ToggleSwitch"))
            {
                string text = element.Value.Trim();
                if (text.Length == 0 || !text.Any(char.IsLetter)) continue;
                int line = ((IXmlLineInfo)element).LineNumber;
                string id = $"{relative}:{line}:{text}";
                Assert.True(allowed.ContainsKey(id), $"{relative}:{line}: texto XAML visível fora do catálogo: \"{text}\"");
                seen.Add(id);
            }
        }

        foreach (VisibleTextException exception in exceptions.Where(item => item.Kind == "binding"))
        {
            string path = Path.Combine(Root, exception.File.Replace('/', Path.DirectorySeparatorChar));
            Assert.Contains(exception.Text, File.ReadAllText(path), StringComparison.Ordinal);
            seen.Add($"{exception.File}:{exception.Line}:{exception.Text}");
        }
        Assert.All(allowed.Keys, key => Assert.Contains(key, seen));
    }

    [Fact]
    public void AppWideXamlLiteralGuardDetectsAttributeAndElementTextMutations()
    {
        const string mutated = "<Page xmlns=\"urn:test\"><TextBlock Text=\"Literal de mutação\"/><Button>Outro literal</Button></Page>";
        XDocument document = XDocument.Parse(mutated, LoadOptions.SetLineInfo);
        string[] visible = document.Descendants()
            .SelectMany(element => element.Attributes().Where(attribute => attribute.Name.LocalName == "Text")
                .Select(attribute => attribute.Value)
                .Concat(element.Name.LocalName == "Button" && !element.HasElements
                    ? new[] { element.Value.Trim() } : Array.Empty<string>()))
            .ToArray();
        Assert.Contains("Literal de mutação", visible);
        Assert.Contains("Outro literal", visible);
    }

    [Fact]
    public void AppWideBoundViewModelAndModelTextExpressionsUseCatalogs()
    {
        string store = Path.Combine(Root, "src", "WinProvision.Store");
        var boundProperties = new HashSet<string>(StringComparer.Ordinal);
        using JsonDocument exceptionDocument = JsonDocument.Parse(File.ReadAllText(
            Path.Combine(Root, "tests", "WinProvision.Core.Tests", "VisibleTextExceptions.json")));
        var productExceptions = exceptionDocument.RootElement.EnumerateArray()
            .Where(item => item.GetProperty("kind").GetString() == "csharp-property")
            .Select(item => $"{item.GetProperty("file").GetString()}:{item.GetProperty("line").GetInt32()}:{item.GetProperty("text").GetString()}")
            .ToHashSet(StringComparer.Ordinal);
        var seenProductExceptions = new HashSet<string>(StringComparer.Ordinal);
        string[] visibleAttributes = [
            "Text", "Content", "Header", "Title", "Description", "PlaceholderText", "ToolTip",
            "ToolTipService.ToolTip", "AutomationProperties.Name", "AutomationProperties.HelpText",
            "PrimaryButtonText", "SecondaryButtonText", "CloseButtonText", "Message", "ErrorMessage",
            "OnContent", "OffContent"
        ];
        foreach (string path in Directory.GetFiles(store, "*.xaml", SearchOption.AllDirectories)
                     .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)
                                 && !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)))
        {
            XDocument xaml = XDocument.Load(path);
            foreach (XAttribute attribute in xaml.Descendants().Attributes()
                         .Where(attribute => visibleAttributes.Contains(attribute.Name.LocalName, StringComparer.Ordinal)))
            foreach (Match binding in Regex.Matches(attribute.Value, @"\{(?:Binding|x:Bind)\s+(?:ViewModel\.)?(?<property>[A-Za-z_]\w*)"))
                boundProperties.Add(binding.Groups["property"].Value);
            foreach (XAttribute displayPath in xaml.Descendants().Attributes()
                         .Where(attribute => attribute.Name.LocalName == "DisplayMemberPath"))
                boundProperties.Add(displayPath.Value);
        }

        string[] sourceFiles = Directory.GetFiles(store, "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)
                        && !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
            .ToArray();
        var declarations = sourceFiles.SelectMany(path => Regex.Matches(File.ReadAllText(path),
                @"public\s+string\??\s+(?<name>\w+)\s*=>\s*(?<expression>[^;]+);")
            .Select(match => match.Groups["name"].Value))
            .GroupBy(name => name, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal);
        foreach (string path in sourceFiles)
        {
            string source = File.ReadAllText(path);
            foreach (Match property in Regex.Matches(source,
                         @"public\s+string\??\s+(?<name>\w+)\s*=>\s*(?<expression>[^;]+);"))
            {
                string relative = Path.GetRelativePath(Root, path).Replace('\\', '/');
                int line = source[..property.Index].Count(character => character == '\n') + 1;
                string exceptionKey = $"{relative}:{line}:{property.Groups["name"].Value}";
                if (productExceptions.Contains(exceptionKey))
                {
                    seenProductExceptions.Add(exceptionKey);
                    continue;
                }
                if (!boundProperties.Contains(property.Groups["name"].Value)
                    || declarations[property.Groups["name"].Value] != 1
                    || !HasUncatalogedTextConstruction(property.Groups["expression"].Value))
                    continue;
                Assert.Fail($"{relative}:{line}: propriedade de texto ligada à interface montada fora do catálogo: {property.Groups["name"].Value}");
            }
        }
        Assert.All(productExceptions, key => Assert.Contains(key, seenProductExceptions));
    }

    [Theory]
    [InlineData("$\"{title} · {status}\"", true)]
    [InlineData("\"Texto visível\"", true)]
    [InlineData("_copy.Get(new(\"common.status\"))", false)]
    [InlineData("Template.Replace(\"{value}\", value)", false)]
    public void BoundTextConstructionMutationCasesAreRecognized(string expression, bool expected)
    {
        Assert.Equal(expected, HasUncatalogedTextConstruction(expression));
    }

    private static bool HasUncatalogedTextConstruction(string expression)
    {
        bool constructsText = Regex.IsMatch(expression, @"\$@?""")
            || Regex.IsMatch(expression, @"^\s*""[^""]*[A-Za-zÀ-ÿ][^""]*""")
            || Regex.IsMatch(expression, @"(?:\?|:|=>|return|\+)\s*@?""[^""]*[A-Za-zÀ-ÿ][^""]*""");
        bool usesCopy = Regex.IsMatch(expression,
            @"(?:_copy|_texts|copy|copyProvider|CopyProvider|Texts)\.(?:Get|Plural)\s*\(")
            || expression.Contains("GetText(", StringComparison.Ordinal)
            || expression.Contains("ResolveText(", StringComparison.Ordinal)
            || expression.Contains("Copy(", StringComparison.Ordinal)
            || expression.Contains("formatRepeat?.Invoke", StringComparison.Ordinal)
            || expression.Contains("EmptyState(", StringComparison.Ordinal)
            || expression.Contains("Template.Replace(", StringComparison.Ordinal);
        return constructsText && !usesCopy;
    }

    private sealed record VisibleTextException(string File, int Line, string Text, string Reason, string Kind);

    [Fact]
    public void SettingsOperationsUseCatalogForVisibleStatusAndConfirmation()
    {
        const string relative = "ViewModels/SettingsViewModel.Operations.cs";
        string source = File.ReadAllText(FileFromStore(relative));
        Match literal = Regex.Match(source,
            @"(?:UpdateSubtitle|StatusText)\s*=\s*(?:\$?@?)""(?<text>(?!settings\.)[^""]*[A-Za-zÀ-ÿ][^""]*)""");
        Assert.False(literal.Success,
            $"{relative}: literal visível detectado: \"{literal.Groups["text"].Value}\"");

        literal = Regex.Match(source,
            @"_presentation\.ConfirmAsync\(\s*""(?<text>[^""]*[A-Za-zÀ-ÿ][^""]*)""");
        Assert.False(literal.Success,
            $"{relative}: literal visível detectado: \"{literal.Groups["text"].Value}\"");

        literal = Regex.Match(source,
            @"Run\([^\r\n]*,[ \t]*""(?<text>(?!settings\.)[^""\r\n]*[A-Za-zÀ-ÿ][^""\r\n]*)""[ \t]*\);");
        Assert.False(literal.Success,
            $"{relative}: literal visível detectado: \"{literal.Groups["text"].Value}\"");
        Assert.Contains("settings.operations.logs.status.opened", source, StringComparison.Ordinal);
        Assert.DoesNotContain("Pasta de logs aberta.", source, StringComparison.Ordinal);

        string lan = File.ReadAllText(FileFromStore("ViewModels/SettingsViewModel.Lan.cs"));
        Assert.Contains("lan.client.syncedItem", lan, StringComparison.Ordinal);
        Assert.DoesNotContain("Sincronizado", lan, StringComparison.Ordinal);
        Assert.DoesNotContain("Assinatura não verificada.", lan, StringComparison.Ordinal);
    }

    [Fact]
    public void MigratedCSharpPresentationSinksDoNotRenderCopyLiterals()
    {
        AssertXamlHasNoCopyLiterals("Controls/DiscoverShowcase.xaml", ["★"]);
        AssertNoMatch("Views/PackageManagersPage.xaml.cs", @"PlaceholderText\s*=\s*\$?@?""[^""]+""");
        AssertNoMatch("ViewModels/AppDetailsViewModel.cs", @"SelectedLocationText\s*=\s*\$?@?""[^""]+""");
        AssertNoMatch("ViewModels/StorefrontViewModel.cs", @"Title\s*=\s*""Navegadores""");
        AssertNoMatch("Controls/PackageScreenRowView.cs", @"AutomationProperties\.SetName\([^,]+,\s*\$?@?""[^""]+""");

        foreach (string relative in new[]
        {
            "Views/PackageManagersPage.xaml.cs",
            "ViewModels/AppDetailsViewModel.cs",
            "Controls/PackageScreenRowView.cs",
            "Controls/UpdatesDialogs.xaml.cs",
            "Views/CollectionsPage.xaml.cs"
        })
        {
            string source = File.ReadAllText(FileFromStore(relative));
            Match literal = Regex.Match(source,
                @"(?:Text|Content|Header|Title|PlaceholderText|ToolTip|PrimaryButtonText|SecondaryButtonText|CloseButtonText|Message|ErrorMessage|StatusText)\s*=\s*\$?@?""[^""]*[A-Za-zÀ-ÿ][^""]*""");
            Assert.False(literal.Success, $"{relative}: literal visível detectado: {literal.Value}");
            literal = Regex.Match(source, @"(?:AutomationProperties\.SetName|ToolTipService\.SetToolTip)\([^,]+,\s*""[^""]+""");
            Assert.False(literal.Success, $"{relative}: literal visível detectado: {literal.Value}");
        }
    }

    private static void AssertXamlHasNoCopyLiterals(string relative, string[] allowed)
    {
        var document = XDocument.Load(FileFromStore(relative));
        HashSet<string> exceptions = allowed.ToHashSet(StringComparer.Ordinal);
        foreach (var element in document.Descendants())
        foreach (var attribute in element.Attributes())
        {
            bool visible = attribute.Name.LocalName is "Text" or "Content" or "Header" or "Title"
                or "PlaceholderText" or "ToolTip" or "ToolTipService.ToolTip" or "AutomationProperties.Name" or "Message";
            if (!visible || string.IsNullOrWhiteSpace(attribute.Value) || attribute.Value.StartsWith("{", StringComparison.Ordinal))
                continue;
            Assert.True(exceptions.Contains(attribute.Value), $"{relative}: {attribute.Value}");
        }
    }

    [Fact]
    public void ProvisioningCalendarNamesUseTheActiveCulture()
    {
        string viewModel = File.ReadAllText(FileFromStore("ViewModels/ProvisioningViewModel.cs"));
        Assert.Contains("CultureInfo.GetCultureInfo(_copy.Language)", viewModel, StringComparison.Ordinal);
        Assert.Contains("GetDayName(date.DayOfWeek)", viewModel, StringComparison.Ordinal);
        Assert.Contains("AbbreviatedDayNames", viewModel, StringComparison.Ordinal);
        Assert.DoesNotContain("provisioning.preview.calendarDate", viewModel, StringComparison.Ordinal);
        Assert.DoesNotContain("provisioning.preview.weekdays", viewModel, StringComparison.Ordinal);
        foreach (string language in new[] { "pt-BR", "en-US" })
        {
            var catalog = ReadCatalog(language);
            Assert.DoesNotContain("provisioning.preview.calendarDate", catalog.Keys);
            Assert.DoesNotContain("provisioning.preview.weekdays", catalog.Keys);
        }
    }

    private static string FileFromStore(string path) => Path.Combine(Root, "src", "WinProvision.Store", path);

    private static void AssertNoMatch(string path, string pattern)
    {
        Match? match = Regex.Match(File.ReadAllText(FileFromStore(path)), pattern);
        Assert.False(match.Success, $"{path}: literal visível detectado: \"{match.Value}\"");
    }

    private static string[] Placeholders(string text) =>
        Regex.Matches(text, @"\{([a-zA-Z][a-zA-Z0-9]*)\}").Select(match => match.Value).Order().ToArray();

    private static Dictionary<string, (CopyRole Role, string Text)> ReadCatalog(string language)
    {
        var result = new Dictionary<string, (CopyRole, string)>();
        foreach (string path in Directory.GetFiles(Path.Combine(Root, "src", "WinProvision.Copy", "Locales", language), "*.json"))
        {
            using var json = JsonDocument.Parse(File.ReadAllText(path));
            foreach (JsonProperty entry in json.RootElement.EnumerateObject())
            {
                if (language == "en-US") Assert.True(entry.Value.GetProperty("draft").GetBoolean());
                result.Add(entry.Name, (Enum.Parse<CopyRole>(entry.Value.GetProperty("role").GetString()!),
                    entry.Value.GetProperty("text").GetString()!));
            }
        }
        return result;
    }

    private static IEnumerable<CopyKey> MappedKeys()
    {
        foreach (OperationKind kind in Enum.GetValues<OperationKind>())
        {
            foreach (OperationState state in Enum.GetValues<OperationState>())
                yield return OperationCopy.State(state, kind);
            yield return OperationCopy.State(OperationState.Completed, kind, reboot: true);
            foreach (OperationHistoryStatus status in Enum.GetValues<OperationHistoryStatus>())
                yield return OperationCopy.History(status, kind);
        }
        foreach (WingetFailureReason reason in Enum.GetValues<WingetFailureReason>())
            yield return OperationCopy.Failure(reason);
        yield return OperationCopy.NetworkFailure();
        foreach (string language in new[] { "pt-BR", "en-US" })
        foreach (string area in new[] { "installed", "updates", "discover", "collections", "provisioning", "lan", "office", "settings" })
        foreach (string key in ReadCatalog(language).Keys.Where(key => key.StartsWith(area + ".", StringComparison.Ordinal)
            || key.StartsWith("empty." + area + ".", StringComparison.Ordinal)))
            yield return new CopyKey(key);
    }
}
