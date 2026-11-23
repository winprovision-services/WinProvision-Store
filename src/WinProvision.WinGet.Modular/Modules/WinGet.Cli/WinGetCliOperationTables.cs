using WinProvision.LiteralPolicy;
using WinProvision.Packages.Contracts;

namespace WinProvision.Modules.WinGet.Cli;

internal static class WinGetCliOperationTables
{
    // https://github.com/microsoft/winget-cli/tree/v1.0.11451/src/AppInstallerCLICore/Commands
    private static readonly Version FirstStable = new(1, 0, 11451);

    public static IReadOnlyDictionary<PackageOperation, WinGetCliModule.OperationDefinition> Definitions { get; } =
        new WinGetCliModule.OperationDefinition[]
        {
            SearchTable.Value, ShowTable.Value, ListTable.Value, InstallTable.Value, UpgradeTable.Value,
            UninstallTable.Value, DownloadTable.Value, RepairTable.Value, SourceTable.Value, HashTable.Value,
            ValidateTable.Value, SettingsTable.Value, FeaturesTable.Value, ExportTable.Value, ImportTable.Value,
            PinTable.Value, ConfigureTable.Value, HelpTable.Value, InfoTable.Value, VersionTable.Value,
            Dscv3Table.Value, McpTable.Value, AdditionalCommands.Error, AdditionalCommands.Complete,
            AdditionalCommands.Experimental, AdditionalCommands.Font, AdditionalCommands.Resume
        }.ToDictionary(definition => definition.Operation);

    private static WinGetCliModule.OperationDefinition Define(PackageOperation operation, string command,
        string documentationUri, string values, string flags, string? queryOptionName = null,
        string[]? actions = null, bool allowQuery = true,
        IReadOnlyDictionary<string, IReadOnlySet<string>>? actionOptions = null,
        IReadOnlyDictionary<string, int>? actionArgumentCounts = null, bool actionRequired = false,
        IReadOnlyDictionary<string, IReadOnlySet<string>>? requiredActionOptions = null,
        IReadOnlyDictionary<string, IReadOnlyList<IReadOnlySet<string>>>? requiredActionOptionGroups = null,
        IReadOnlyList<IReadOnlySet<string>>? exclusiveOptionGroups = null,
        IReadOnlyDictionary<string, IReadOnlyList<IReadOnlySet<string>>>? exclusiveActionOptionGroups = null,
        string[]? structuredOutputOptions = null, string[]? structuredDirectoryOptions = null,
        string[]? requiredOptions = null, Version? sinceVersion = null,
        IReadOnlyList<OperationOptionDescriptor>? optionMetadata = null,
        IReadOnlyDictionary<string, Version>? actionVersions = null,
        IReadOnlySet<string>? readOnlyActions = null, IReadOnlySet<string>? initialOptions = null,
        IReadOnlySet<string>? changingActions = null, IReadOnlySet<string>? adminActions = null,
        IReadOnlyDictionary<string, string[]>? positionalOptions = null,
        IReadOnlyDictionary<string, IReadOnlyList<OperationOptionDescriptor>>? actionOptionMetadata = null,
        IReadOnlyList<IReadOnlySet<string>>? requiredOptionGroups = null, StructuredOutputKind defaultOutput = StructuredOutputKind.None,
        int maxPositionalQueries = 0)
    {
        HashSet<string> structuredOutputNames = (structuredOutputOptions ?? Array.Empty<string>())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        HashSet<string> structuredDirectoryNames = (structuredDirectoryOptions ?? Array.Empty<string>())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        HashSet<string> requiredOptionNames = (requiredOptions ?? Array.Empty<string>())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        IEnumerable<OperationOptionDescriptor> options = (optionMetadata ?? []).Concat(GlobalOptionsTable.Options)
            .Concat(Values(values, documentationUri)).Concat(Flags(flags, documentationUri))
            .Select(option => option with
            {
                StructuredOutput = structuredOutputNames.Contains(option.Name) ? StructuredOutputKind.JsonFile
                    : structuredDirectoryNames.Contains(option.Name) ? StructuredOutputKind.JsonDirectory
                    : StructuredOutputKind.None,
                Required = requiredOptionNames.Contains(option.Name),
                SinceVersion = option.SinceVersion ?? (initialOptions?.Contains(option.Name) == true ? sinceVersion : null)
            });
        var map = options.GroupBy(option => option.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);
        return new(operation, command, documentationUri, map, queryOptionName, allowQuery,
            actions ?? Array.Empty<string>(), actionRequired,
            actionArgumentCounts ?? new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase),
            actionOptions ?? new Dictionary<string, IReadOnlySet<string>>(StringComparer.OrdinalIgnoreCase),
            requiredActionOptions ?? new Dictionary<string, IReadOnlySet<string>>(StringComparer.OrdinalIgnoreCase),
            requiredActionOptionGroups ?? new Dictionary<string, IReadOnlyList<IReadOnlySet<string>>>(StringComparer.OrdinalIgnoreCase),
            exclusiveOptionGroups ?? Array.Empty<IReadOnlySet<string>>(),
            exclusiveActionOptionGroups ?? new Dictionary<string, IReadOnlyList<IReadOnlySet<string>>>(StringComparer.OrdinalIgnoreCase),
            sinceVersion, actionVersions, readOnlyActions, changingActions, adminActions, positionalOptions, actionOptionMetadata, requiredOptionGroups, defaultOutput, maxPositionalQueries);
    }

    private static IEnumerable<OperationOptionDescriptor> Values(string names, string uri) =>
        names.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(name => new OperationOptionDescriptor(name, false, true, uri));

    private static IEnumerable<OperationOptionDescriptor> Flags(string names, string uri) =>
        names.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(name => new OperationOptionDescriptor(name, false, false, uri));

    private static IReadOnlyDictionary<string, IReadOnlySet<string>> ActionOptionSets(
        IReadOnlySet<string> globalOptions, params (string Action, string Options)[] actions) => actions.ToDictionary(
        pair => pair.Action,
        pair => (IReadOnlySet<string>)globalOptions.Concat(pair.Options.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .ToHashSet(StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase);

    private static IReadOnlySet<string> Set(params string[] values) => values.ToHashSet(StringComparer.OrdinalIgnoreCase);

    [DocumentedTable("https://learn.microsoft.com/en-us/windows/package-manager/winget/")]
    private static class GlobalOptionsTable
    {
        private const string Release129 = "https://github.com/microsoft/winget-cli/releases/tag/v1.29.290";
        private const string DocumentationUri = "https://learn.microsoft.com/en-us/windows/package-manager/winget/";
        public static IReadOnlySet<string> Names { get; } = new HashSet<string>(
            "proxy correlation wait logs open-logs verbose verbose-logs no-progress disable-interactivity nowarn ignore-warnings no-proxy no-vt retro rainbow help".Split(' '),
            StringComparer.OrdinalIgnoreCase);
        public static IReadOnlyList<OperationOptionDescriptor> Options { get; } =
            Values("proxy correlation", DocumentationUri).Concat(Flags(
                "wait logs open-logs verbose verbose-logs no-progress disable-interactivity nowarn ignore-warnings no-proxy no-vt retro rainbow help",
                DocumentationUri)).Select(option => option.Name switch
            {
                "no-progress" => option with { SinceVersion = new Version(1, 29, 290), DocumentationUri = Release129 },
                "no-vt" => option with { SinceVersion = new Version(1, 0, 11451),
                    DocumentationUri = "https://github.com/microsoft/winget-cli/blob/v1.0.11451/src/AppInstallerCLICore/Argument.cpp" },
                "correlation" => option with { SinceVersion = new Version(1, 11, 400),
                    DocumentationUri = "https://github.com/microsoft/winget-cli/blob/v1.11.400/src/AppInstallerCLICore/Argument.cpp" },
                _ => option
            }).ToArray();
    }

    [DocumentedTable("https://learn.microsoft.com/en-us/windows/package-manager/winget/search")]
    private static class SearchTable
    {
        private const string Uri = "https://learn.microsoft.com/en-us/windows/package-manager/winget/search";
        public static WinGetCliModule.OperationDefinition Value => Define(PackageOperation.Search, "search", Uri,
            "query id name moniker tag cmd command source count header authentication-mode authentication-account",
            "exact versions accept-source-agreements", sinceVersion: FirstStable);
    }

    [DocumentedTable("https://learn.microsoft.com/en-us/windows/package-manager/winget/show")]
    private static class ShowTable
    {
        private const string Uri = "https://learn.microsoft.com/en-us/windows/package-manager/winget/show";
        public static WinGetCliModule.OperationDefinition Value => Define(PackageOperation.Show, "show", Uri,
            "query manifest id name moniker source version channel scope architecture installer-type locale header authentication-mode authentication-account",
            "exact versions accept-source-agreements", sinceVersion: FirstStable);
    }

    [DocumentedTable("https://learn.microsoft.com/en-us/windows/package-manager/winget/list")]
    private static class ListTable
    {
        private const string Uri = "https://learn.microsoft.com/en-us/windows/package-manager/winget/list";
        public static WinGetCliModule.OperationDefinition Value => Define(PackageOperation.List, "list", Uri,
            "query id name moniker source tag cmd command count scope header authentication-mode authentication-account sort",
            "exact upgrade-available unknown include-unknown pinned include-pinned details ascending asc descending desc accept-source-agreements",
            sinceVersion: FirstStable, exclusiveOptionGroups: [Set("ascending", "asc", "descending", "desc")],
            initialOptions: Set("query", "id", "name", "moniker", "source", "tag", "cmd", "command", "count", "exact"),
            optionMetadata: [new("sort", false, true, "https://github.com/microsoft/winget-cli/releases/tag/v1.29.290",
                SinceVersion: new Version(1, 29, 290), MaxOccurrences: 6),
                .. Flags("ascending asc descending desc", "https://github.com/microsoft/winget-cli/releases/tag/v1.29.290")
                    .Select(option => option with { SinceVersion = new Version(1, 29, 290) })]);
    }

    [DocumentedTable("https://learn.microsoft.com/en-us/windows/package-manager/winget/install")]
    private static class InstallTable
    {
        private const string Uri = "https://learn.microsoft.com/en-us/windows/package-manager/winget/install";
        public static WinGetCliModule.OperationDefinition Value => Define(PackageOperation.Install, "install", Uri,
            "query manifest id name moniker version channel source scope architecture installer-type locale log custom override location header authentication-mode authentication-account rename dependency-source",
            "exact interactive silent ignore-security-hash allow-reboot skip-dependencies dependencies-only ignore-local-archive-malware-scan accept-package-agreements accept-source-agreements no-upgrade uninstall-previous force unknown include-unknown", sinceVersion: FirstStable, maxPositionalQueries: 128,
            exclusiveOptionGroups: [Set("interactive", "silent")]);
    }

    [DocumentedTable("https://learn.microsoft.com/en-us/windows/package-manager/winget/upgrade")]
    private static class UpgradeTable
    {
        private const string Uri = "https://learn.microsoft.com/en-us/windows/package-manager/winget/upgrade";
        public static WinGetCliModule.OperationDefinition Value => Define(PackageOperation.Upgrade, "upgrade", Uri,
            "query manifest id name moniker version channel source location scope architecture installer-type locale log custom override header authentication-mode authentication-account",
            "exact interactive silent purge ignore-security-hash allow-reboot skip-dependencies ignore-local-archive-malware-scan accept-package-agreements accept-source-agreements recurse all unknown include-unknown pinned include-pinned uninstall-previous force", sinceVersion: FirstStable, maxPositionalQueries: 128,
            exclusiveOptionGroups: [Set("interactive", "silent")]);
    }

    [DocumentedTable("https://learn.microsoft.com/en-us/windows/package-manager/winget/uninstall")]
    private static class UninstallTable
    {
        private const string Uri = "https://learn.microsoft.com/en-us/windows/package-manager/winget/uninstall";
        public static WinGetCliModule.OperationDefinition Value => Define(PackageOperation.Uninstall, "uninstall", Uri,
            "query manifest id name moniker product-code version channel source scope log header authentication-mode authentication-account",
            "exact interactive silent force purge preserve all all-versions accept-source-agreements", sinceVersion: FirstStable, maxPositionalQueries: 128,
            exclusiveOptionGroups: [Set("interactive", "silent"), Set("purge", "preserve"), Set("version", "all", "all-versions")]);
    }

    [DocumentedTable("https://learn.microsoft.com/en-us/windows/package-manager/winget/download")]
    private static class DownloadTable
    {
        private const string Uri = "https://learn.microsoft.com/en-us/windows/package-manager/winget/download";
        public static WinGetCliModule.OperationDefinition Value => Define(PackageOperation.Download, "download", Uri,
            "query download-directory manifest id name moniker version channel source scope architecture installer-type locale header authentication-mode authentication-account platform os-version",
            "exact ignore-security-hash skip-dependencies accept-package-agreements accept-source-agreements skip-license skip-microsoft-store-package-license");
    }

    [DocumentedTable("https://learn.microsoft.com/en-us/windows/package-manager/winget/repair")]
    private static class RepairTable
    {
        private const string Uri = "https://learn.microsoft.com/en-us/windows/package-manager/winget/repair";
        public static WinGetCliModule.OperationDefinition Value => Define(PackageOperation.Repair, "repair", Uri,
            "query manifest id name moniker product-code version channel architecture scope source locale log header authentication-mode authentication-account",
            "exact interactive silent force ignore-local-archive-malware-scan ignore-security-hash accept-source-agreements accept-package-agreements", exclusiveOptionGroups: [Set("interactive", "silent")]);
    }

    [DocumentedTable("https://learn.microsoft.com/en-us/windows/package-manager/winget/source")]
    private static class SourceTable
    {
        private const string Uri = "https://learn.microsoft.com/en-us/windows/package-manager/winget/source";
        public static WinGetCliModule.OperationDefinition Value => Define(PackageOperation.Source, "source", Uri,
            "name arg type trust-level header priority", "explicit force accept-source-agreements",
            actions: ["add", "edit", "list", "update", "remove", "reset", "export"], allowQuery: false,
            actionOptions: ActionOptionSets(GlobalOptionsTable.Names,
                ("add", "name arg type trust-level header explicit priority accept-source-agreements"),
                ("edit", "name explicit priority"), ("list", "name"), ("update", "name"), ("remove", "name"),
                ("reset", "name force"), ("export", "name")), sinceVersion: FirstStable,
            actionVersions: new Dictionary<string, Version>(StringComparer.OrdinalIgnoreCase) { ["list"] = FirstStable },
            readOnlyActions: Set("list", "export"), initialOptions: Set("name", "arg", "type", "force"),
            changingActions: Set("add", "edit", "remove", "reset", "update"),
            adminActions: Set("add", "edit", "remove", "reset"),
            requiredActionOptions: new Dictionary<string, IReadOnlySet<string>>(StringComparer.OrdinalIgnoreCase)
            {
                ["add"] = Set("name"), ["edit"] = Set("name"), ["remove"] = Set("name")
            },
            actionOptionMetadata: new Dictionary<string, IReadOnlyList<OperationOptionDescriptor>>(StringComparer.OrdinalIgnoreCase)
            {
                ["edit"] = [new("explicit", false, true, Uri)]
            },
            optionMetadata: [new("priority", false, true, "https://github.com/microsoft/winget-cli/releases/tag/v1.29.290",
                SinceVersion: new Version(1, 29, 290))]);
    }

    [DocumentedTable("https://learn.microsoft.com/en-us/windows/package-manager/winget/hash")]
    private static class HashTable
    {
        private const string Uri = "https://learn.microsoft.com/en-us/windows/package-manager/winget/hash";
        public static WinGetCliModule.OperationDefinition Value => Define(PackageOperation.Hash, "hash", Uri,
            "file", "msix", queryOptionName: "file", allowQuery: false, requiredOptions: ["file"], sinceVersion: FirstStable,
            initialOptions: Set("file", "msix"));
    }

    [DocumentedTable("https://learn.microsoft.com/en-us/windows/package-manager/winget/validate")]
    private static class ValidateTable
    {
        private const string Uri = "https://learn.microsoft.com/en-us/windows/package-manager/winget/validate";
        public static WinGetCliModule.OperationDefinition Value => Define(PackageOperation.Validate, "validate", Uri,
            "manifest", "", queryOptionName: "manifest", allowQuery: false, requiredOptions: ["manifest"], sinceVersion: FirstStable,
            initialOptions: Set("manifest"));
    }

    public static bool RequiresAdminSettingPrivilege(PackageOperationRequest request) =>
        request.Operation == PackageOperation.Settings && request.Action is null
            && request.Options?.Any(option => SettingsTable.AdminOptions.Contains(option.Name)) == true;

    [DocumentedTable("https://learn.microsoft.com/en-us/windows/package-manager/winget/settings")]
    private static class SettingsTable
    {
        private const string Uri = "https://learn.microsoft.com/en-us/windows/package-manager/winget/settings";
        public static IReadOnlySet<string> AdminOptions { get; } = Set("enable", "disable");
        public static WinGetCliModule.OperationDefinition Value => Define(PackageOperation.Settings, "settings", Uri,
            "setting value enable disable", "all", actions: ["set", "reset", "export"], allowQuery: false,
            actionOptions: ActionOptionSets(GlobalOptionsTable.Names,
                ("set", "setting value"), ("reset", "setting all"), ("export", "")),
            requiredActionOptions: new Dictionary<string, IReadOnlySet<string>>(StringComparer.OrdinalIgnoreCase)
            {
                ["set"] = Set("setting", "value")
            },
            requiredActionOptionGroups: new Dictionary<string, IReadOnlyList<IReadOnlySet<string>>>(StringComparer.OrdinalIgnoreCase)
            {
                ["reset"] = [Set("setting", "all")]
            }, exclusiveOptionGroups: [Set("enable", "disable")],
            exclusiveActionOptionGroups: new Dictionary<string, IReadOnlyList<IReadOnlySet<string>>>(StringComparer.OrdinalIgnoreCase)
            {
                ["reset"] = [Set("setting", "all")]
            },
            positionalOptions: new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
            {
                ["set"] = ["setting", "value"], ["reset"] = ["setting"]
            },
            readOnlyActions: Set("export"), changingActions: Set("set", "reset"),
            adminActions: Set("set", "reset"));
    }

    [DocumentedTable("https://learn.microsoft.com/en-us/windows/package-manager/winget/features")]
    private static class FeaturesTable
    {
        private const string Uri = "https://learn.microsoft.com/en-us/windows/package-manager/winget/features";
        public static WinGetCliModule.OperationDefinition Value => Define(PackageOperation.Features, "features", Uri,
            "", "", allowQuery: false, sinceVersion: FirstStable);
    }

    [DocumentedTable("https://learn.microsoft.com/en-us/windows/package-manager/winget/export")]
    private static class ExportTable
    {
        private const string Uri = "https://learn.microsoft.com/en-us/windows/package-manager/winget/export";
        public static WinGetCliModule.OperationDefinition Value => Define(PackageOperation.Export, "export", Uri,
            "output source", "include-versions accept-source-agreements", allowQuery: false,
            structuredOutputOptions: ["output"], requiredOptions: ["output"], sinceVersion: FirstStable,
            initialOptions: Set("output", "source", "include-versions"));
    }

    [DocumentedTable("https://learn.microsoft.com/en-us/windows/package-manager/winget/import")]
    private static class ImportTable
    {
        private const string Uri = "https://learn.microsoft.com/en-us/windows/package-manager/winget/import";
        public static WinGetCliModule.OperationDefinition Value => Define(PackageOperation.Import, "import", Uri,
            "import-file", "ignore-unavailable ignore-versions no-upgrade accept-source-agreements accept-package-agreements",
            allowQuery: false, requiredOptions: ["import-file"], sinceVersion: FirstStable,
            initialOptions: Set("import-file", "ignore-unavailable", "ignore-versions"));
    }

    [DocumentedTable("https://learn.microsoft.com/en-us/windows/package-manager/winget/pinning")]
    private static class PinTable
    {
        private const string Uri = "https://learn.microsoft.com/en-us/windows/package-manager/winget/pinning";
        public static WinGetCliModule.OperationDefinition Value => Define(PackageOperation.Pin, "pin", Uri,
            "query id name moniker tag cmd command source version authentication-mode authentication-account header",
            "exact all installed include-pinned accept-source-agreements force blocking",
            actions: ["add", "list", "remove", "reset"], allowQuery: false,
            actionOptions: ActionOptionSets(GlobalOptionsTable.Names,
                ("add", "query id name moniker tag cmd command exact version source header authentication-mode authentication-account accept-source-agreements force blocking installed"),
                ("list", "query id name moniker tag cmd command exact source header authentication-mode authentication-account accept-source-agreements"),
                ("remove", "query id name moniker tag cmd command exact source header authentication-mode authentication-account accept-source-agreements installed"),
                ("reset", "source force")), actionRequired: true,
            readOnlyActions: Set("list"), changingActions: Set("add", "remove", "reset"));
    }

    [DocumentedTable("https://learn.microsoft.com/en-us/windows/package-manager/winget/configure")]
    private static class ConfigureTable
    {
        private const string Uri = "https://learn.microsoft.com/en-us/windows/package-manager/winget/configure";
        public static bool ChangesState(PackageOperationRequest request) => request.Action is null
            || (string.Equals(request.Action, "list", StringComparison.OrdinalIgnoreCase)
                && request.Options?.Any(option => string.Equals(option.Name, "remove", StringComparison.OrdinalIgnoreCase)
                    && bool.TryParse(option.Value, out bool enabled) && enabled) == true);
        public static WinGetCliModule.OperationDefinition Value => Define(PackageOperation.Configure, "configure", Uri,
            "file module-path processor-path history output package-id module resource source",
            "accept-configuration-agreements suppress-initial-details enable disable remove live accept-source-agreements include-versions recurse all",
            actions: ["show", "list", "test", "validate", "export"], allowQuery: false,
            actionOptions: ActionOptionSets(GlobalOptionsTable.Names,
                ("show", "file module-path processor-path history"), ("list", "history output remove live"),
                ("test", "file module-path processor-path history suppress-initial-details accept-configuration-agreements"),
                ("validate", "file module-path processor-path"),
                ("export", "output package-id module resource module-path processor-path source include-versions recurse all accept-source-agreements")),
            readOnlyActions: Set("show", "test", "validate", "export"));
    }

    [DocumentedTable("https://learn.microsoft.com/en-us/windows/package-manager/winget/")]
    private static class HelpTable
    {
        private const string Uri = "https://learn.microsoft.com/en-us/windows/package-manager/winget/";
        public static WinGetCliModule.OperationDefinition Value => Define(PackageOperation.Help, "--help", Uri,
            "", "", allowQuery: false, sinceVersion: FirstStable);
    }

    [DocumentedTable("https://learn.microsoft.com/en-us/windows/package-manager/winget/")]
    private static class InfoTable
    {
        private const string Uri = "https://learn.microsoft.com/en-us/windows/package-manager/winget/";
        public static WinGetCliModule.OperationDefinition Value => Define(PackageOperation.Info, "--info", Uri,
            "", "", allowQuery: false, sinceVersion: FirstStable);
    }

    [DocumentedTable("https://learn.microsoft.com/en-us/windows/package-manager/winget/")]
    private static class VersionTable
    {
        private const string Uri = "https://learn.microsoft.com/en-us/windows/package-manager/winget/";
        public static WinGetCliModule.OperationDefinition Value => Define(PackageOperation.Version, "--version", Uri,
            "", "", allowQuery: false, sinceVersion: FirstStable);
    }

    public static bool IsSinglePackageInstallOrUpgrade(PackageOperationRequest request) =>
        request.Operation is PackageOperation.Install or PackageOperation.Upgrade && SinglePackageTable.Matches(request);

    [DocumentedTable("https://github.com/microsoft/winget-cli/blob/v1.29.380/src/AppInstallerCLICore/Commands/UpgradeCommand.cpp")]
    private static class SinglePackageTable
    {
        private static readonly IReadOnlySet<string> PackageSelectors = Set("id", "name", "moniker", "manifest");

        public static bool Matches(PackageOperationRequest request)
        {
            IReadOnlyList<string> arguments = request.Arguments ?? [];
            IReadOnlyList<PackageOption> options = request.Options ?? [];
            if (options.Any(option => string.Equals(option.Name, "all", StringComparison.OrdinalIgnoreCase)
                    && bool.TryParse(option.Value, out bool all) && all)
                || arguments.Any(argument => argument.StartsWith('-'))
                || request.Query?.StartsWith('-') == true)
                return false;

            int queries = arguments.Count + (request.Query is null ? 0 : 1)
                + options.Count(option => string.Equals(option.Name, "query", StringComparison.OrdinalIgnoreCase));
            return queries == 1 || (queries == 0 && (request.PackageId is not null
                || options.Any(option => PackageSelectors.Contains(option.Name) && !string.IsNullOrWhiteSpace(option.Value))));
        }
    }

    public static bool IsDocumentedRootRequest(PackageOperationRequest request) => request.Operation switch
    {
        PackageOperation.Dscv3 => request.Action is not null || Dscv3Table.IsManifestDirectoryRequest(request),
        _ => true
    };

    public static bool IsStateChangingVariant(PackageOperationRequest request) => request.Operation switch
    {
        PackageOperation.Dscv3 => Dscv3Table.IsSet(request),
        PackageOperation.Configure => ConfigureTable.ChangesState(request),
        _ => false
    };

    [DocumentedTable("https://learn.microsoft.com/en-us/windows/package-manager/winget/dscv3")]
    private static class Dscv3Table
    {
        private const string Uri = "https://learn.microsoft.com/en-us/windows/package-manager/winget/dscv3";
        public static bool IsManifestDirectoryRequest(PackageOperationRequest request) =>
            request.Options?.Any(option => string.Equals(option.Name, "output", StringComparison.OrdinalIgnoreCase)) == true
            && request.Options.Any(option => IsEnabled(option, "manifest"));

        public static bool IsSet(PackageOperationRequest request) => request.Options?.Any(option => IsEnabled(option, "set")) == true;

        private static bool IsEnabled(PackageOption option, string name) =>
            string.Equals(option.Name, name, StringComparison.OrdinalIgnoreCase) && bool.TryParse(option.Value, out bool enabled) && enabled;

        private static IReadOnlySet<string> ResourceKinds { get; } = Set("get", "set", "test", "export", "schema", "manifest");
        public static WinGetCliModule.OperationDefinition Value => Define(PackageOperation.Dscv3, "dscv3", Uri,
            "output", "get set test export schema manifest",
            actions: ["package", "source", "user-settings-file", "admin-settings"], allowQuery: false,
            actionOptions: ActionOptionSets(GlobalOptionsTable.Names,
                ("package", "output get set test export schema manifest"),
                ("source", "output get set test export schema manifest"),
                ("user-settings-file", "output get set test export schema manifest"),
                ("admin-settings", "output get set test export schema manifest")),
            structuredDirectoryOptions: ["output"], defaultOutput: StructuredOutputKind.JsonLines,
            actionOptionMetadata: new[] { "package", "source", "user-settings-file", "admin-settings" }
                .ToDictionary(resource => resource,
                    _ => (IReadOnlyList<OperationOptionDescriptor>)[new("output", false, true, Uri, StructuredOutputKind.JsonFile)],
                    StringComparer.OrdinalIgnoreCase),
            exclusiveActionOptionGroups: new Dictionary<string, IReadOnlyList<IReadOnlySet<string>>>(StringComparer.OrdinalIgnoreCase)
            {
                ["package"] = [ResourceKinds], ["source"] = [ResourceKinds],
                ["user-settings-file"] = [ResourceKinds], ["admin-settings"] = [ResourceKinds]
            });
    }

    [DocumentedTable("https://learn.microsoft.com/en-us/windows/package-manager/winget/mcp")]
    private static class McpTable
    {
        private const string Uri = "https://learn.microsoft.com/en-us/windows/package-manager/winget/mcp";
        public static WinGetCliModule.OperationDefinition Value => Define(PackageOperation.Mcp, "mcp", Uri,
            "", "enable disable", allowQuery: false, exclusiveOptionGroups: [Set("enable", "disable")]);
    }

    [DocumentedTable("https://github.com/microsoft/winget-cli/tree/v1.29.380/src/AppInstallerCLICore/Commands")]
    private static class AdditionalCommands
    {
        public static WinGetCliModule.OperationDefinition Error => Define(PackageOperation.Error, "error",
            "https://github.com/microsoft/winget-cli/blob/v1.29.380/src/AppInstallerCLICore/Commands/ErrorCommand.cpp", "input output", "", queryOptionName: "input", allowQuery: false,
            requiredOptionGroups: [Set("input", "output")], exclusiveOptionGroups: [Set("input", "output")]);

        public static WinGetCliModule.OperationDefinition Complete => Define(PackageOperation.Complete, "complete",
            "https://github.com/microsoft/winget-cli/blob/v1.29.380/src/AppInstallerCLICore/Commands/CompleteCommand.cpp", "word commandline position", "", allowQuery: false,
            requiredOptions: ["word", "commandline", "position"], sinceVersion: FirstStable,
            initialOptions: Set("word", "commandline", "position"));

        public static WinGetCliModule.OperationDefinition Experimental => Define(PackageOperation.Experimental, "experimental",
            "https://github.com/microsoft/winget-cli/blob/v1.29.380/src/AppInstallerCLICore/Commands/ExperimentalCommand.cpp", "", "arg", allowQuery: false, sinceVersion: FirstStable);

        public static WinGetCliModule.OperationDefinition Font => Define(PackageOperation.Font, "font",
            "https://github.com/microsoft/winget-cli/blob/v1.29.380/src/AppInstallerCLICore/Commands/FontCommand.cpp", "family", "details", queryOptionName: "family", allowQuery: false,
            actions: ["list"], actionRequired: true, readOnlyActions: Set("list"));

        public static WinGetCliModule.OperationDefinition Resume => Define(PackageOperation.Resume, "resume",
            "https://github.com/microsoft/winget-cli/blob/v1.29.380/src/AppInstallerCLICore/Commands/ResumeCommand.cpp", "resume-id", "ignore-resume-limit", allowQuery: false,
            requiredOptions: ["resume-id"]);
    }
}
