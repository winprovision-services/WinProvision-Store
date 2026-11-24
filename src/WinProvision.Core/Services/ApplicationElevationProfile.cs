using System.Text.Json;
using System.Text.Json.Serialization;
using WinProvision.Elevation;

namespace WinProvision.Core.Services;

public static class ApplicationElevationProfile
{
    private static readonly Lazy<ElevationProfileDocument> Document = new(ReadDocument);
#if DEBUG
    private static readonly Lazy<Dictionary<string, string[]>> DevelopmentRoots = new(ReadDevelopmentRoots);
#endif
    private static readonly Lazy<IReadOnlyDictionary<ElevationCategory, ElevationPathRule>> Rules = new(Load);

    public static IElevationPolicy Create(Action<string> log, ElevationPolicyMode mode) =>
        new ElevationPathPolicy(log, mode, FindRule, ValidateCommand);

    internal static ElevationPathRule? FindRule(ElevationCategory category) => Rules.Value.GetValueOrDefault(category);

    private static ElevationProfileDocument ReadDocument()
    {
        using Stream stream = typeof(ApplicationElevationProfile).Assembly
            .GetManifestResourceStream("WinProvision.Core.ElevationPathPolicy.v1.json")
            ?? throw new InvalidDataException("Perfil de elevação ausente.");
        var document = JsonSerializer.Deserialize(stream, ElevationProfileJsonContext.Default.ElevationProfileDocument);
        if (document is not { Version: 1 } || document.Rules.Length != Enum.GetValues<ElevationCategory>().Length)
            throw new InvalidDataException("Versão ou número de regras do perfil de elevação inválido.");

        foreach (string root in document.CallerRoots.Append(document.Worker.Root).Append(document.SystemManagedExecutable.Root)
                     .Concat(document.Rules.SelectMany(rule => rule.Condition.Roots)))
        {
            if (!IsReleaseRoot(root))
                throw new InvalidDataException($"Raiz inválida no perfil de Release: {root}.");
        }
        return document;
    }

    private static IReadOnlyDictionary<ElevationCategory, ElevationPathRule> Load() =>
        Document.Value.Rules.ToDictionary(
            rule => Enum.Parse<ElevationCategory>(rule.Category),
            rule => new ElevationPathRule(
                Array.AsReadOnly(GetRoots(rule).Select(ResolveRoot).OfType<string>().ToArray()),
                rule.Decision switch
                {
                    "Allow" => true,
                    "Deny" => false,
                    _ => throw new InvalidDataException("Decisão inválida no perfil de elevação.")
                },
                rule.Reason,
                rule.NoMatchReason));

    private static IEnumerable<string> GetRoots(ElevationProfileRow rule)
    {
#if DEBUG
        if (DevelopmentRoots.Value.TryGetValue(rule.Category, out string[]? development))
            return rule.Condition.Roots.Concat(development);
#endif
        return rule.Condition.Roots;
    }

#if DEBUG
    private static Dictionary<string, string[]> ReadDevelopmentRoots()
    {
        using Stream stream = typeof(ApplicationElevationProfile).Assembly
            .GetManifestResourceStream("WinProvision.Core.ElevationPathPolicy.Debug.v1.json")
            ?? throw new InvalidDataException("Extensão de desenvolvimento ausente.");
        return JsonSerializer.Deserialize(stream, ElevationProfileJsonContext.Default.DictionaryStringStringArray)
            ?? throw new InvalidDataException("Extensão de desenvolvimento inválida.");
    }
#endif

    internal static SystemManagedExecutable ManagedExecutable => Document.Value.SystemManagedExecutable;

    internal static bool IsReleaseRoot(string root)
    {
        string[] parts = root.Split('/');
        return parts[0] is "App" or "ProgramFiles" or "ProgramFilesX86" or "CommonApplicationData" or "System"
            && parts.Skip(1).All(part => part.Length != 0 && part.TrimEnd(' ', '.') == part
                && part.IndexOfAny(Path.GetInvalidFileNameChars()) < 0);
    }

    private static string? ValidateCommand(ElevatedCommand command)
    {
        var profile = Document.Value;
        if (!ElevationCallerIdentity.IsExpected(profile.CallerRoots.Select(ResolveRoot).OfType<string>()))
            return "unexpected-caller";

#if !DEBUG
        if (Environment.ProcessPath is not { } caller
            || !ElevationPathPolicy.IsExecutableUnderRoots(caller, ReleaseElevationPaths.InstallationRoots())
            || !ReleaseElevationPaths.IsProtected(caller, installationOnly: true))
            return "release-installation-not-protected";
        if (!ReleaseElevationPaths.IsProtected(command.ExecutablePath,
                systemManaged: command.Category == ElevationCategory.PackageManager ? profile.SystemManagedExecutable : null))
            return "release-path-not-protected";
#endif

        if (command.Category == ElevationCategory.AppUpdate
            && ElevationPathPolicy.IsSameExecutable(command.ExecutablePath,
                Path.Combine(AppContext.BaseDirectory, "cli", "winprovision.exe"))
            && !DeferredAppUpdate.IsValidStageRequest(command.Arguments))
            return "invalid-update-stage-request";

        string workerRoot = ResolveRoot(profile.Worker.Root)!;
        if (ElevationPathPolicy.IsSameExecutable(command.ExecutablePath, Path.Combine(workerRoot, profile.Worker.Executable)))
        {
            if (string.IsNullOrWhiteSpace(command.ExpectedSha256)) return "worker-sha256-missing";
            return WorkerElevationArguments.Validate(command.Arguments, profile.Worker);
        }
        return ElevationPathPolicy.IsExecutableUnderRoots(command.ExecutablePath, new[] { workerRoot })
            ? "unexpected-worker-executable" : null;
    }

    internal static string? ValidateWorkerArguments(IReadOnlyList<string> arguments) =>
        WorkerElevationArguments.Validate(arguments, Document.Value.Worker);

    internal static string? ResolveRoot(string root)
    {
        string[] parts = root.Split('/', 2);
        string directory = parts[0] switch
        {
            "App" => AppContext.BaseDirectory,
            "Temp" => Path.GetTempPath(),
            _ => Environment.GetFolderPath(Enum.Parse<Environment.SpecialFolder>(parts[0]))
        };
        if (string.IsNullOrWhiteSpace(directory)) return null;
        return parts.Length == 1 ? directory : Path.GetFullPath(parts[1], directory);
    }
}

internal sealed record ElevationProfileDocument(int Version, ElevationProfileRow[] Rules, string[] CallerRoots,
    WorkerElevationProfile Worker, SystemManagedExecutable SystemManagedExecutable);
internal sealed record SystemManagedExecutable(string Root, string FileName, string PackagePrefix, string PublisherSuffix);
internal sealed record WorkerElevationProfile(string Root, string Executable, string Registration,
    Dictionary<string, int> ReadArguments, WorkerElevationRoute[] MutationRoutes,
    string[] EnvelopeFields, string[] OperationFields, string[] OptionFields);
internal sealed record WorkerElevationRoute(int Operation, string Name, string[] Options, string[] Fields);
internal sealed record ElevationProfileRow(
    string Category, ElevationProfileCondition Condition, string Decision, string Reason, string NoMatchReason);
internal sealed record ElevationProfileCondition(string[] Roots);

[JsonSerializable(typeof(ElevationProfileDocument))]
[JsonSerializable(typeof(Dictionary<string, string[]>))]
internal partial class ElevationProfileJsonContext : JsonSerializerContext;
