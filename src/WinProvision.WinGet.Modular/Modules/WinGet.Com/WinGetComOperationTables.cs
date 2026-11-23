using WinProvision.LiteralPolicy;
using WinProvision.Packages.Contracts;

namespace WinProvision.Modules.WinGet.Com;

internal static class WinGetComOperationTables
{
    [DocumentedTable("https://github.com/microsoft/winget-cli/blob/000f6b55151cb0f1afd2933bb54c62a4724b9ca8/doc/specs/%23888%20-%20Com%20Api.md")]
    private static class SearchTable
    {
        private const string Revision = "000f6b55151cb0f1afd2933bb54c62a4724b9ca8";
        private const string Uri = "https://github.com/microsoft/winget-cli/blob/000f6b55151cb0f1afd2933bb54c62a4724b9ca8/doc/specs/%23888%20-%20Com%20Api.md";
        private static OperationOptionDescriptor Input(string option, PackageRequestField field) =>
            new(option, false, true, Uri, NativeContractVersion: 1)
            {
                RequestField = field,
                Members = field == PackageRequestField.ResultLimit ? null :
                    [FilterMember("field"), FilterMember("match"), FilterMember("value")]
            };

        private static OperationOptionDescriptor FilterMember(string name) =>
            new(name, true, true, Uri, NativeContractVersion: 1);

        public static PackageOperationDescriptor Value { get; } = Create();

        private static PackageOperationDescriptor Create()
        {
            OperationOptionDescriptor[] searchOptions = [Input("selectors", PackageRequestField.Selectors), Input("filters", PackageRequestField.Filters),
             Input("result-limit", PackageRequestField.ResultLimit)];
            return new(PackageOperation.Search, searchOptions, Uri, Revision,
                Actions: [new("find", searchOptions, [], 0, Uri, Revision, Effect: PackageOperationEffect.ReadOnly),
                    new("composite", [.. searchOptions,
                    new("catalog", true, true, Uri, MaxOccurrences: int.MaxValue, NativeContractVersion: 1),
                    new("composite-search-behavior", false, true, Uri, NativeContractVersion: 1),
                    new("installed-scope", false, true, Uri, NativeContractVersion: 5)],
                    ["catalog"], 0, Uri, Revision, Effect: PackageOperationEffect.ReadOnly)],
            Effect: PackageOperationEffect.ReadOnly,
            PrivilegeRequirement: PackagePrivilegeRequirement.DoesNotRequireElevation);
        }
    }

    [DocumentedTable("https://github.com/microsoft/winget-cli/blob/000f6b55151cb0f1afd2933bb54c62a4724b9ca8/doc/specs/%23888%20-%20Com%20Api.md")]
    private static class ShowTable
    {
        private const string Revision = "000f6b55151cb0f1afd2933bb54c62a4724b9ca8";
        private const string Uri = "https://github.com/microsoft/winget-cli/blob/000f6b55151cb0f1afd2933bb54c62a4724b9ca8/doc/specs/%23888%20-%20Com%20Api.md";
        public static PackageOperationDescriptor Value { get; } = new(PackageOperation.Show,
            [], Uri, Revision,
            Actions: [new("installer", InstallTable.Value.Options, [], 0, Uri, Revision,
                Effect: PackageOperationEffect.ReadOnly),
                VersionAction("compare-version", "compare-to", 2, true),
                VersionAction("metadata", "metadata-field", 1, true),
                VersionAction("catalog-metadata", "preferred-locale", 6, false),
                new("has-installer", InstallTable.Value.Options, [], 0, Uri, Revision, Effect: PackageOperationEffect.ReadOnly),
                VersionAction("version-info", "version", 1, true),
                InstalledStatusAction("installed-status"), InstalledStatusAction("installed-status-sync"),
                new("install-progress", [], [], 0, Uri, Revision, Effect: PackageOperationEffect.ReadOnly),
                new("uninstall-progress", [], [], 0, Uri, Revision, Effect: PackageOperationEffect.ReadOnly),
                new("download-progress", [], [], 0, Uri, Revision, Effect: PackageOperationEffect.ReadOnly)],
            Effect: PackageOperationEffect.ReadOnly,
            PrivilegeRequirement: PackagePrivilegeRequirement.DoesNotRequireElevation);

        private static PackageActionDescriptor InstalledStatusAction(string name) => new(name,
            [new("check-type", false, true, Uri, MaxOccurrences: int.MaxValue, NativeContractVersion: 5)],
            [], 0, Uri, Revision, Effect: PackageOperationEffect.ReadOnly);

        private static PackageActionDescriptor VersionAction(string action, string option, uint revision, bool required) => new(action,
            [new(option, required, true, Uri, NativeContractVersion: revision),
                .. (option == "version" ? Array.Empty<OperationOptionDescriptor>() :
                    [new("version", false, true, Uri, NativeContractVersion: 1)]),
                new("version-catalog-id", false, true, Uri, NativeContractVersion: 1),
                new("version-channel", false, true, Uri, NativeContractVersion: 1)],
            required ? [option] : [], 0, Uri, Revision, Effect: PackageOperationEffect.ReadOnly);
    }

    [DocumentedTable("https://github.com/microsoft/winget-cli/blob/000f6b55151cb0f1afd2933bb54c62a4724b9ca8/doc/specs/%23888%20-%20Com%20Api.md")]
    private static class InstallTable
    {
        private const string Revision = "000f6b55151cb0f1afd2933bb54c62a4724b9ca8";
        private const string Uri = "https://github.com/microsoft/winget-cli/blob/v1.29.380/src/Microsoft.Management.Deployment/PackageManager.idl";
        private static OperationOptionDescriptor Option(string name, uint contract, int maxOccurrences = 1) =>
            new(name, false, true, Uri, MaxOccurrences: maxOccurrences, NativeContractVersion: contract);

        public static PackageOperationDescriptor Value { get; } = new(PackageOperation.Install,
            [Option("scope", 1), Option("install-mode", 1), Option("location", 1), Option("log", 1),
             Option("allow-hash-mismatch", 1), Option("replacement-installer-arguments", 1),
             Option("correlation-data", 1), Option("additional-package-catalog-arguments", 1),
             Option("architecture", 2, int.MaxValue), Option("allow-upgrade-to-unknown-version", 4),
             Option("force", 5), Option("additional-installer-arguments", 6), Option("accept-package-agreements", 6),
             Option("bypass-store-client-blocked-policy-check", 6), Option("skip-dependencies", 7),
             Option("installer-type", 7), Option("version", 1), Option("version-catalog-id", 1),
             Option("version-channel", 1), Option("authentication-mode", 12), Option("authentication-account", 12)], Uri, Revision,
            Effect: PackageOperationEffect.ChangesState,
            PrivilegeRequirement: PackagePrivilegeRequirement.DependsOnRequest);
    }

    [DocumentedTable("https://github.com/microsoft/winget-cli/blob/v1.29.380/src/Microsoft.Management.Deployment/PackageManager.idl")]
    private static class ReadTable
    {
        private const string Revision = "000f6b55151cb0f1afd2933bb54c62a4724b9ca8";
        private const string Uri = "https://github.com/microsoft/winget-cli/blob/v1.29.380/src/Microsoft.Management.Deployment/PackageManager.idl";

        public static PackageOperationDescriptor Describe(PackageOperation operation) => new(operation, [], Uri, Revision,
            Actions: operation == PackageOperation.Source
                ? [new("list", [], [], 0, Uri, Revision, Effect: PackageOperationEffect.ReadOnly),
                   CatalogLookup("by-name", "name"), CatalogLookup("predefined", "catalog"),
                   CatalogLookup("local", "catalog"),
                   CatalogLookup("connect", "name"), CatalogLookup("connect-async", "name"),
                   SourceAction("add", ["uri"], "name uri type trust-level header explicit priority", 12, "priority"),
                   SourceAction("remove", [], "name preserve-data", 12, ""),
                   SourceAction("edit", [], "name explicit priority", 28, "priority"),
                   SourceAction("update", [], string.Empty)] : null,
            Effect: PackageOperationEffect.ReadOnly);

        private static PackageActionDescriptor CatalogLookup(string action, string option) => new(action,
            [new(option, true, true, Uri, NativeContractVersion: 1)], [option], 0, Uri, Revision,
            Effect: PackageOperationEffect.ReadOnly);

        public static string? ReadCatalogName(IReadOnlyList<PackageOption>? options) => options?.FirstOrDefault(option =>
            string.Equals(option.Name, "name", StringComparison.OrdinalIgnoreCase))?.Value;

        private static PackageActionDescriptor SourceAction(string action, string[] required, string options,
            uint? contract = null, string? laterOption = null) => new(action,
            options.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(option =>
                new OperationOptionDescriptor(option, required.Contains(option), true, Uri,
                    NativeContractVersion: option == laterOption ? 29u : contract)).ToArray(),
            required, 0, Uri, Revision, Effect: PackageOperationEffect.ChangesState);
    }

    [DocumentedTable("https://github.com/microsoft/winget-cli/blob/v1.29.380/src/Microsoft.Management.Configuration/Microsoft.Management.Configuration.idl")]
    private static class ConfigurationTable
    {
        private const string Revision = "000f6b55151cb0f1afd2933bb54c62a4724b9ca8";
        private const string Uri = "https://github.com/microsoft/winget-cli/blob/v1.29.380/src/Microsoft.Management.Configuration/Microsoft.Management.Configuration.idl";

        public static PackageOperationDescriptor Value { get; } = new(PackageOperation.Configure, [], Uri, Revision,
            Actions: [
                Action("open", ["file"], "file"),
                Action("create-parameter", [], "", processorOptions: false),
                Action("create-discovery-options", [], "", processorOptions: false),
                Action("provider-unit", ["file", "handler", "unit"], "file handler unit", PackageOperationEffect.ChangesState, processorOptions: false),
                Action("provider-unit-details", ["file", "handler", "unit"], "file handler unit", PackageOperationEffect.ReadOnly, processorOptions: false),
                Action("provider-apply", ["file", "handler", "unit"], "file handler unit", PackageOperationEffect.ChangesState, processorOptions: false),
                Action("provider-test", ["file", "handler", "unit"], "file handler unit", PackageOperationEffect.ChangesState, processorOptions: false),
                Action("provider-get", ["file", "handler", "unit"], "file handler unit", PackageOperationEffect.ChangesState, processorOptions: false),
                Action("provider-get-all", ["file", "handler", "unit"], "file handler unit", PackageOperationEffect.ChangesState, processorOptions: false),
                Action("provider-get-units", ["file", "handler", "unit"], "file handler unit", PackageOperationEffect.ChangesState, processorOptions: false),
                Action("provider-discover", ["file", "handler"], "file handler search-paths search-paths-exclusive unit-detail-flags", PackageOperationEffect.ChangesState, processorOptions: false),
                Action("provider-apply-group", ["file", "handler"], "file handler unit", PackageOperationEffect.ChangesState, processorOptions: false),
                Action("provider-test-group", ["file", "handler"], "file handler unit", PackageOperationEffect.ChangesState, processorOptions: false),
                Action("provider-set", ["file", "handler"], "file handler", processorOptions: false),
                Action("create-set", [], "", processorOptions: false),
                Action("create-unit", [], "", processorOptions: false),
                Action("create-processor", ["handler"], "handler", processorOptions: false),
                Action("create-factory", ["handler"], "handler", processorOptions: false),
                Action("ensure-available", [], "", PackageOperationEffect.ChangesState, processorOptions: false),
                Action("serialize-set", ["file"], "file"),
                Action("copy-unit", ["file", "unit"], "file unit intent security-context processor-identifier"),
                Action("unit-environments", ["file"], "file"),
                Action("remove-history", ["instance-id"], "instance-id", PackageOperationEffect.ChangesState),
                Action("history", [], ""),
                Action("details", ["file", "handler"], "file handler"),
                Action("conflicts", ["file"], "file compare-file include-history"),
                Action("discover", ["handler"], "handler search-paths search-paths-exclusive unit-detail-flags",
                    PackageOperationEffect.ChangesState, 4),
                Action("units", ["file", "handler", "unit"], "file handler unit"),
                UnitAction("unit-details", PackageOperationEffect.ChangesState, " unit-detail-flags"),
                UnitAction("unit-settings", PackageOperationEffect.ReadOnly),
                UnitAction("all-unit-settings", PackageOperationEffect.ReadOnly),
                UnitAction("apply-unit", PackageOperationEffect.ChangesState),
                UnitAction("test-unit", PackageOperationEffect.ReadOnly),
                Action("test", ["file", "handler"], "file handler"),
                Action("apply", ["file", "handler"], "file handler do-not-overwrite apply-flags", PackageOperationEffect.ChangesState),
                Action("validate", ["file"], "file")
            ], ActionRequired: true);

        private static PackageActionDescriptor UnitAction(string name, PackageOperationEffect effect, string extra = "") =>
            Action(name, ["file", "handler", "unit"], "file handler unit" + extra, effect);

        private static PackageActionDescriptor Action(string name, string[] required, string options,
            PackageOperationEffect effect = PackageOperationEffect.ReadOnly, uint? contract = null, bool processorOptions = true) =>
            new(name, options.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Select(option => new OperationOptionDescriptor(option, required.Contains(option), true, Uri,
                    NativeContractVersion: required.Contains(option) ? null : contract))
                .Concat(processorOptions ? [new("synchronous", false, true, Uri),
                    new("diagnostic-level", false, true, Uri, NativeContractVersion: 1)] : []).ToArray(),
                required, 0, Uri, Revision, Effect: effect);
    }

    [DocumentedTable("https://github.com/microsoft/winget-cli/blob/v1.29.380/src/Microsoft.Management.Deployment/PackageManager.idl")]
    private static class SettingsTable
    {
        private const string Revision = "000f6b55151cb0f1afd2933bb54c62a4724b9ca8";
        private const string Uri = "https://github.com/microsoft/winget-cli/blob/v1.29.380/src/Microsoft.Management.Deployment/PackageManager.idl";
        public static PackageOperationDescriptor Value { get; } = new(PackageOperation.Settings, [], Uri, Revision,
            Actions: [new("read", [], [], 0, Uri, Revision, Effect: PackageOperationEffect.ReadOnly),
                new("set", new[] { "caller-identifier", "state-identifier", "user-settings", "can-unload", "monitor-termination" }
                    .Select(name => new OperationOptionDescriptor(name, false, true, Uri,
                        NativeContractVersion: name is "can-unload" or "monitor-termination" ? 28u : 4u)).ToArray(), [], 0, Uri, Revision,
                    Effect: PackageOperationEffect.ChangesState)], ActionRequired: true);
    }

    public static PackageOperationDescriptor Settings => SettingsTable.Value;
    public static PackageOperationDescriptor Configure => ConfigurationTable.Value;

    public static string? ResolveCatalogName(PackageOperationRequest request) =>
        request.Source ?? ReadTable.ReadCatalogName(request.Options);

    public static PackageOperationDescriptor Source => ReadTable.Describe(PackageOperation.Source);
    public static PackageOperationDescriptor List => ReadTable.Describe(PackageOperation.List);
    public static PackageOperationDescriptor Version => ReadTable.Describe(PackageOperation.Version);

    public static PackageOperationDescriptor Search => SearchTable.Value;
    public static PackageOperationDescriptor Show => ShowTable.Value;
    [DocumentedTable("https://github.com/microsoft/winget-cli/blob/v1.29.380/src/Microsoft.Management.Deployment/PackageManager.idl")]
    private static class MutationTable
    {
        private const string Revision = "000f6b55151cb0f1afd2933bb54c62a4724b9ca8";
        private const string Uri = "https://github.com/microsoft/winget-cli/blob/v1.29.380/src/Microsoft.Management.Deployment/PackageManager.idl";

        public static PackageOperationDescriptor Upgrade { get; } = InstallTable.Value with
        {
            Operation = PackageOperation.Upgrade
        };

        public static PackageOperationDescriptor Uninstall { get; } = new(PackageOperation.Uninstall,
            VersionedOptions(4, "uninstall-mode log correlation-data version version-catalog-id version-channel")
                .Concat(VersionedOptions(5, "scope force")).ToArray(),
            Uri, Revision, Effect: PackageOperationEffect.ChangesState,
            PrivilegeRequirement: PackagePrivilegeRequirement.DependsOnRequest);

        public static PackageOperationDescriptor Repair { get; } = new(PackageOperation.Repair,
            VersionedOptions(11, "scope repair-mode log correlation-data force accept-package-agreements allow-hash-mismatch bypass-store-client-blocked-policy-check version version-catalog-id version-channel")
                .Concat(VersionedOptions(12, "authentication-mode authentication-account")).ToArray(),
            Uri, Revision, Effect: PackageOperationEffect.ChangesState,
            PrivilegeRequirement: PackagePrivilegeRequirement.DependsOnRequest);

        public static PackageOperationDescriptor Download { get; } = new(PackageOperation.Download,
            VersionedOptions(7, "scope installer-type architecture locale download-directory allow-hash-mismatch skip-dependencies accept-package-agreements correlation-data version version-catalog-id version-channel")
                .Concat(VersionedOptions(12, "authentication-mode authentication-account"))
                .Concat(VersionedOptions(13, "skip-microsoft-store-license platform target-os-version")).ToArray(),
            Uri, Revision, Effect: PackageOperationEffect.ChangesState,
            PrivilegeRequirement: PackagePrivilegeRequirement.DependsOnRequest);

        private static IEnumerable<OperationOptionDescriptor> VersionedOptions(uint revision, string names) =>
            names.Split(' ').Select(name => new OperationOptionDescriptor(name, false, true, Uri,
                NativeContractVersion: revision));

    }

    public static PackageOperationDescriptor Upgrade => MutationTable.Upgrade;
    public static PackageOperationDescriptor Uninstall => MutationTable.Uninstall;
    public static PackageOperationDescriptor Repair => MutationTable.Repair;
    public static PackageOperationDescriptor Download => MutationTable.Download;

    public static uint? DeclaringContractVersion(OperationOptionDescriptor option) =>
        AuthenticationTable.DeclaringContractVersion(option);

    [DocumentedTable("https://github.com/microsoft/winget-cli/blob/v1.29.380/src/Microsoft.Management.Deployment/PackageManager.idl")]
    private static class AuthenticationTable
    {
        public static uint? DeclaringContractVersion(OperationOptionDescriptor option) =>
            option.NativeContractVersion == 12 && (option.Name is "authentication-mode" or "authentication-account")
                ? 10u : null;
    }

    public static PackageOperationDescriptor Install => InstallTable.Value;
}
