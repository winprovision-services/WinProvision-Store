using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using WinProvision.Packages.Contracts;

namespace WinProvision.Modules.WinGet.Cli;

public sealed partial class WinGetCliModule : IPackageModule
{
    private const string Revision = "000f6b55151cb0f1afd2933bb54c62a4724b9ca8";
    private const string GlobalDocs = "https://learn.microsoft.com/en-us/windows/package-manager/winget/";
    private readonly ICommandProcessPort _process;
    private readonly IReadOnlyDictionary<int, ReturnCodeEntry> _codes;

    public WinGetCliModule(ICommandProcessPort process)
    {
        _process = process ?? throw new ArgumentNullException(nameof(process));
        ReturnCodeCatalog codes = LoadCodes();
        if (!string.Equals(codes.Revision, Revision, StringComparison.Ordinal))
            throw new InvalidDataException("WinGet return-code snapshot revision mismatch.");
        _codes = codes.Entries.ToDictionary(entry => checked((int)entry.Decimal));
    }

    public PackageModuleDescriptor Descriptor { get; } = CreateDescriptor();
    internal IReadOnlyList<ReturnCodeEntry> DocumentedReturnCodes => LoadCodes().Entries;

    public async ValueTask<PackageOperationResult> ExecuteAsync(PackageOperationRequest request,
        IProgress<PackageProgress>? progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!TryBuildArguments(request, out List<string>? arguments, out PackageResultCategory failure, out string? error))
            return new(failure, Diagnostic: error);

        var commandProgress = progress is null ? null : new Progress<ProcessCommandProgress>(update =>
            progress.Report(new PackageProgress(request.Operation, "process-output", RawMessage:
                string.Join(Environment.NewLine, new[] { update.StandardOutput, update.StandardError }
                    .Where(value => !string.IsNullOrEmpty(value))))));
        ProcessCommandResult result = await _process.RunAsync(arguments!, commandProgress, cancellationToken)
            .ConfigureAwait(false);
        if (result.ExitCode == 0)
            return new(PackageResultCategory.Success, new RawResultCode("ProcessExitCode", 0),
                StandardOutput: result.StandardOutput, StandardError: result.StandardError);

        _codes.TryGetValue(result.ExitCode, out ReturnCodeEntry? entry);
        PackageResultCategory category = entry is null ? PackageResultCategory.Unknown : ParseCategory(entry.Category);
        bool? reboot = category == PackageResultCategory.RebootRequired;
        return new(category,
            new RawResultCode("ProcessExitCode", result.ExitCode, entry?.Symbol),
            entry?.Description,
            RebootRequired: reboot,
            StandardOutput: result.StandardOutput,
            StandardError: result.StandardError);
    }

    internal bool TryBuildArguments(PackageOperationRequest request, out List<string>? arguments,
        out PackageResultCategory failure, out string? error)
    {
        arguments = null;
        failure = PackageResultCategory.InvalidRequest;
        error = null;
        if (!Definitions.TryGetValue(request.Operation, out OperationDefinition? definition))
        {
            error = "This operation is not declared by the CLI module descriptor.";
            return false;
        }

        if (definition.ActionOption is { Required: true } actionOption
            && !(request.Options ?? Array.Empty<PackageOption>()).Any(option =>
                string.Equals(option.Name, actionOption.Name, StringComparison.OrdinalIgnoreCase)))
        {
            error = $"Operation {request.Operation} requires the action option.";
            return false;
        }
        if (request.PackageId is not null && !definition.Options.ContainsKey("id"))
        {
            failure = PackageResultCategory.UnsupportedOption;
            error = $"Operation {request.Operation} does not accept a package identifier.";
            return false;
        }
        if (request.PackageId is not null && (request.Query is not null
            || (request.Options ?? Array.Empty<PackageOption>()).Any(option =>
                string.Equals(option.Name, "id", StringComparison.OrdinalIgnoreCase))))
        {
            error = "Specify the package identifier in one request field only.";
            return false;
        }
        if (request.Query is not null && !definition.QueryIsPath && !definition.AllowsQuery)
        {
            error = $"Operation {request.Operation} does not accept a query value.";
            return false;
        }

        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (PackageOption option in request.Options ?? Array.Empty<PackageOption>())
        {
            if (!definition.Options.TryGetValue(option.Name, out OperationOptionDescriptor? descriptor))
            {
                failure = PackageResultCategory.UnsupportedOption;
                error = $"Unsupported option for operation {request.Operation}: {option.Name}";
                return false;
            }
            if (!values.TryAdd(descriptor.Name, option.Value))
            {
                error = $"Duplicate option: {option.Name}";
                return false;
            }
        }

        if (definition.ActionOption is not null && values.Remove(definition.ActionOption.Name, out string? action))
        {
            if (!definition.Actions.Contains(action, StringComparer.OrdinalIgnoreCase))
            {
                error = $"Unsupported action for operation {request.Operation}: {action}";
                return false;
            }
            arguments = [definition.Command, action];
        }
        else
        {
            arguments = [definition.Command];
        }

        if (definition.QueryIsPath && !string.IsNullOrWhiteSpace(request.Query))
        {
            arguments.Add(request.Query);
        }
        else if (request.PackageId is not null)
        {
            arguments.Add("--id");
            arguments.Add(request.PackageId);
        }
        else if (request.Query is not null)
        {
            arguments.Add(request.Query);
        }

        foreach ((string name, string value) in values)
        {
            OperationOptionDescriptor descriptor = definition.Options[name];
            if (!descriptor.TakesValue)
            {
                if (!bool.TryParse(value, out bool enabled))
                {
                    error = $"Option {name} expects a boolean value.";
                    return false;
                }
                if (enabled) arguments.Add("--" + name);
                continue;
            }
            arguments.Add("--" + name);
            arguments.Add(value);
        }
        return true;
    }

    private static PackageModuleDescriptor CreateDescriptor() => new("packages",
        Definitions.Values.Select(definition => new PackageOperationDescriptor(definition.Operation,
            definition.Options.Values.ToArray(), definition.DocumentationUri, Revision)).ToArray());

    private static readonly IReadOnlyDictionary<PackageOperation, OperationDefinition> Definitions = BuildDefinitions();

    private static IReadOnlyDictionary<PackageOperation, OperationDefinition> BuildDefinitions()
    {
        var common = Values("proxy")
            .Concat(Flags("wait logs open-logs verbose verbose-logs disable-interactivity nowarn ignore-warnings no-proxy help"));
        var result = new Dictionary<PackageOperation, OperationDefinition>();
        void Add(PackageOperation operation, string command, string url, string values, string flags,
            bool queryIsPath = false, string[]? actions = null, bool allowQuery = true)
        {
            IEnumerable<OperationOptionDescriptor> options = common.Concat(Values(values)).Concat(Flags(flags));
            if (actions is not null) options = options.Concat([new OperationOptionDescriptor("action", true, true, url)]);
            var map = options.GroupBy(option => option.Name, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);
            result.Add(operation, new(operation, command, url, map, queryIsPath, allowQuery,
                actions ?? Array.Empty<string>(), actions is null ? null : map["action"]));
        }

        Add(PackageOperation.Search, "search", "https://learn.microsoft.com/en-us/windows/package-manager/winget/search",
            "id name moniker tag command cmd source count header authentication-mode authentication-account", "exact versions accept-source-agreements");
        Add(PackageOperation.Show, "show", "https://learn.microsoft.com/en-us/windows/package-manager/winget/show",
            "id name moniker source version locale header authentication-mode authentication-account", "exact versions accept-source-agreements");
        Add(PackageOperation.List, "list", "https://learn.microsoft.com/en-us/windows/package-manager/winget/list",
            "id name moniker product-code source version scope architecture count", "exact upgrade include-unknown");
        Add(PackageOperation.Install, "install", "https://learn.microsoft.com/en-us/windows/package-manager/winget/install",
            "manifest id name moniker version source location scope architecture installer-type locale log custom override rename header authentication-mode authentication-account",
            "exact interactive silent ignore-security-hash allow-reboot skip-dependencies ignore-local-archive-malware-scan accept-package-agreements accept-source-agreements uninstall-previous force");
        Add(PackageOperation.Upgrade, "upgrade", "https://learn.microsoft.com/en-us/windows/package-manager/winget/upgrade",
            "manifest id name moniker version source location scope architecture installer-type locale log custom override header authentication-mode authentication-account",
            "exact interactive silent purge ignore-security-hash allow-reboot skip-dependencies ignore-local-archive-malware-scan accept-package-agreements accept-source-agreements recurse all unknown include-unknown pinned include-pinned uninstall-previous force");
        Add(PackageOperation.Uninstall, "uninstall", "https://learn.microsoft.com/en-us/windows/package-manager/winget/uninstall",
            "manifest id name moniker product-code version source locale log header authentication-mode authentication-account",
            "exact interactive silent force purge accept-package-agreements accept-source-agreements");
        Add(PackageOperation.Download, "download", "https://learn.microsoft.com/en-us/windows/package-manager/winget/download",
            "id name version source architecture platform download-directory locale header authentication-mode authentication-account",
            "exact skip-license skip-dependencies accept-package-agreements accept-source-agreements");
        Add(PackageOperation.Repair, "repair", "https://learn.microsoft.com/en-us/windows/package-manager/winget/repair",
            "manifest id name moniker product-code version architecture scope source locale log header authentication-mode authentication-account",
            "interactive silent ignore-local-archive-malware-scan accept-package-agreements accept-source-agreements");
        Add(PackageOperation.Source, "source", "https://learn.microsoft.com/en-us/windows/package-manager/winget/source",
            "name arg type trust-level header", "explicit force accept-source-agreements", actions: ["add", "edit", "list", "update", "remove", "reset", "export"], allowQuery: false);
        Add(PackageOperation.Hash, "hash", "https://learn.microsoft.com/en-us/windows/package-manager/winget/hash",
            "", "", queryIsPath: true, allowQuery: false);
        Add(PackageOperation.Validate, "validate", "https://learn.microsoft.com/en-us/windows/package-manager/winget/validate",
            "manifest", "", allowQuery: false);
        Add(PackageOperation.Settings, "settings", "https://learn.microsoft.com/en-us/windows/package-manager/winget/settings",
            "enable disable", "", allowQuery: false);
        Add(PackageOperation.Features, "features", "https://learn.microsoft.com/en-us/windows/package-manager/winget/features", "", "", allowQuery: false);
        Add(PackageOperation.Export, "export", "https://learn.microsoft.com/en-us/windows/package-manager/winget/export",
            "output", "include-versions", allowQuery: false);
        Add(PackageOperation.Import, "import", "https://learn.microsoft.com/en-us/windows/package-manager/winget/import",
            "import-file", "ignore-versions ignore-unavailable accept-source-agreements accept-package-agreements", allowQuery: false);
        Add(PackageOperation.Pin, "pin", "https://learn.microsoft.com/en-us/windows/package-manager/winget/pinning",
            "id name version source", "", actions: ["add", "list", "remove"], allowQuery: false);
        Add(PackageOperation.Configure, "configure", "https://learn.microsoft.com/en-us/windows/package-manager/winget/configure",
            "file", "accept-configuration-agreements force", allowQuery: false);
        Add(PackageOperation.Help, "--help", GlobalDocs, "", "", allowQuery: false);
        Add(PackageOperation.Info, "--info", GlobalDocs, "", "", allowQuery: false);
        Add(PackageOperation.Version, "--version", GlobalDocs, "", "", allowQuery: false);
        return result;
    }

    private static IEnumerable<OperationOptionDescriptor> Values(string names) => names.Split(' ', StringSplitOptions.RemoveEmptyEntries)
        .Select(name => new OperationOptionDescriptor(name, false, true, GlobalDocs));

    private static IEnumerable<OperationOptionDescriptor> Flags(string names) => names.Split(' ', StringSplitOptions.RemoveEmptyEntries)
        .Select(name => new OperationOptionDescriptor(name, false, false, GlobalDocs));

    internal static PackageResultCategory ParseCategory(string category) => category switch
    {
        nameof(PackageResultCategory.AlreadyInstalled) => PackageResultCategory.AlreadyInstalled,
        nameof(PackageResultCategory.RebootRequired) => PackageResultCategory.RebootRequired,
        nameof(PackageResultCategory.Cancelled) => PackageResultCategory.Cancelled,
        nameof(PackageResultCategory.PrivilegeInsufficient) => PackageResultCategory.PrivilegeInsufficient,
        nameof(PackageResultCategory.NoApplicableInstaller) => PackageResultCategory.NoApplicableInstaller,
        nameof(PackageResultCategory.PackageNotFound) => PackageResultCategory.PackageNotFound,
        nameof(PackageResultCategory.AmbiguousMatch) => PackageResultCategory.AmbiguousMatch,
        nameof(PackageResultCategory.IntegrityFailure) => PackageResultCategory.IntegrityFailure,
        nameof(PackageResultCategory.DownloadFailure) => PackageResultCategory.DownloadFailure,
        nameof(PackageResultCategory.AgreementRequired) => PackageResultCategory.AgreementRequired,
        nameof(PackageResultCategory.AuthenticationRequired) => PackageResultCategory.AuthenticationRequired,
        nameof(PackageResultCategory.PolicyBlocked) => PackageResultCategory.PolicyBlocked,
        nameof(PackageResultCategory.CatalogOrSourceFailure) => PackageResultCategory.CatalogOrSourceFailure,
        nameof(PackageResultCategory.ManifestFailure) => PackageResultCategory.ManifestFailure,
        nameof(PackageResultCategory.InvalidRequest) => PackageResultCategory.InvalidRequest,
        nameof(PackageResultCategory.InstallerFailure) => PackageResultCategory.InstallerFailure,
        nameof(PackageResultCategory.InternalFailure) => PackageResultCategory.InternalFailure,
        _ => PackageResultCategory.Unknown
    };

    private static ReturnCodeCatalog LoadCodes()
    {
        using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(
            "WinProvision.Modules.WinGet.Cli.Data.winget-cli-return-codes-v1.29.380.json")
            ?? throw new InvalidDataException("The versioned WinGet CLI return-code table is missing.");
        return JsonSerializer.Deserialize(stream, ReturnCodeJsonContext.Default.ReturnCodeCatalog)
            ?? throw new InvalidDataException("The versioned WinGet CLI return-code table is invalid.");
    }

    private sealed record OperationDefinition(PackageOperation Operation, string Command, string DocumentationUri,
        IReadOnlyDictionary<string, OperationOptionDescriptor> Options, bool QueryIsPath, bool AllowsQuery,
        IReadOnlyList<string> Actions, OperationOptionDescriptor? ActionOption);

    private sealed record ReturnCodeCatalog(string Source, string Revision, IReadOnlyList<ReturnCodeEntry> Entries);
    internal sealed record ReturnCodeEntry(string Hex, long Decimal, string Symbol, string Description, string Category);

    [JsonSourceGenerationOptions(GenerationMode = JsonSourceGenerationMode.Metadata)]
    [JsonSerializable(typeof(ReturnCodeCatalog))]
    private sealed partial class ReturnCodeJsonContext : JsonSerializerContext;
}
