using Microsoft.Win32;
using WinProvision.Contracts.Execution;
using WinProvision.Contracts.Operations;
using WinProvision.Core.Storage;
using WinProvision.Providers.Provisioning.AppxCleanup;
using WinProvision.Providers.Provisioning.Office;
using WinProvision.Providers.Provisioning.SystemTweaks;

namespace WinProvision.Providers.Provisioning.Orchestrator;

/// <summary>Where the deferred manifest is written and which RunOnce entry resumes it. Injectable for tests.</summary>
public sealed record ProvisioningPaths(string PendingManifestPath)
{
    public const string RunOnceSubKey = @"Software\Microsoft\Windows\CurrentVersion\RunOnce";
    public const string RunOnceValueName = "WinProvisionFirstLogon";

    public static ProvisioningPaths Default { get; } =
        new(Path.Combine(@"C:\ProgramData\WinProvision", "Pending", "first-logon.json"));

    /// <summary>
    /// RunOnce command that resumes the pending manifest at first logon. It always points at <see cref="PendingManifestPath"/>,
    /// never at the original profile, which SetupComplete does not guarantee to keep.
    /// </summary>
    public string BuildResumeCommand(string executablePath) =>
        $"\"{executablePath}\" apply \"{PendingManifestPath}\" --phase first-logon";
}

/// <summary>
/// The only public entry point of the Provisioning domain. It interprets a <see cref="ProvisioningProfile"/> for a phase:
/// <list type="bullet">
/// <item><c>SetupComplete</c> (SYSTEM): runs Machine tweaks, Provisioned Appx removal and Office now. User-scoped work
/// (User tweaks, CurrentUser Appx removal) is written to the pending manifest and resumed by a RunOnce entry at first logon.</item>
/// <item><c>FirstLogon</c> (user session): runs the User-scoped work. Machine-scoped items were already handled in <c>SetupComplete</c>
/// and are reported as ignored.</item>
/// <item><c>Interactive</c>: runs everything immediately, nothing is deferred.</item>
/// </list>
/// Deferral is written before anything is applied, so a failure to schedule stops the run with nothing half-applied.
/// </summary>
public sealed class ProvisioningOrchestrator(
    SystemTweakEngine tweaks,
    AppxCleanupService appx,
    OfficeInstaller office,
    IRegistryService registry,
    ProvisioningPaths? paths = null)
{
    private readonly SystemTweakEngine _tweaks = tweaks ?? throw new ArgumentNullException(nameof(tweaks));
    private readonly AppxCleanupService _appx = appx ?? throw new ArgumentNullException(nameof(appx));
    private readonly OfficeInstaller _office = office ?? throw new ArgumentNullException(nameof(office));
    private readonly IRegistryService _registry = registry ?? throw new ArgumentNullException(nameof(registry));
    private readonly ProvisioningPaths _paths = paths ?? ProvisioningPaths.Default;

    /// <param name="firstLogonCommand">
    /// Full command that resumes the pending manifest at first logon (for example <c>"C:\...\winprovision.exe" apply "...first-logon.json" --phase first-logon</c>).
    /// Required only in <c>SetupComplete</c> when something must be deferred.
    /// </param>
    public async Task<OperationResult> ApplyAsync(
        ProvisioningProfile profile,
        ExecutionPhase phase,
        string? firstLogonCommand = null,
        IProgress<OperationProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (!Enum.IsDefined(phase))
            return OperationResult.Fail(OperationErrorCode.InvalidArgument, "Fase de provisionamento inválida.");

        var validation = ProvisioningProfileCodec.Validate(profile);
        if (!validation.IsSuccess)
            return validation;

        var routed = ProvisioningRouting.Route(profile, phase);

        if (!routed.DeferredProfile.IsEmpty)
        {
            if (string.IsNullOrWhiteSpace(firstLogonCommand))
                return OperationResult.Fail(OperationErrorCode.InvalidArgument,
                    "Há tarefas de usuário a diferir, mas o comando do FirstLogon não foi informado.");

            progress?.Report(new OperationProgress("defer", Message: "Agendando tarefas de usuário para o FirstLogon."));
            var scheduled = Schedule(routed.DeferredProfile, firstLogonCommand);
            if (!scheduled.IsSuccess)
                return scheduled;
        }

        var failures = new List<OperationResult>();
        var summary = new List<string>();

        foreach (var tweak in routed.Immediate.Tweaks)
        {
            progress?.Report(new OperationProgress("tweaks", Message: tweak.Id));
            var result = _tweaks.Apply(tweak);
            if (result.IsSuccess)
                summary.Add(result.Value?.Action == TweakAction.AlreadyApplied ? $"{tweak.Id}: já aplicado" : $"{tweak.Id}: aplicado");
            else
                failures.Add(result);
        }

        if (routed.Immediate.Appx is { } appxRequest)
        {
            progress?.Report(new OperationProgress("appx", Message: $"Removendo {appxRequest.Packages.Count} pacote(s) Appx."));
            var cleanup = await _appx.RemoveAsync(appxRequest.Scope, appxRequest.Packages, cancellationToken).ConfigureAwait(false);
            if (!cleanup.IsSuccess || cleanup.Value is null)
            {
                failures.Add(cleanup);
            }
            else
            {
                summary.Add(cleanup.Message ?? "Limpeza Appx concluída.");
                if (cleanup.Value.Failed.Count > 0)
                    failures.Add(OperationResult.Fail(OperationErrorCode.ProcessNonZeroExit,
                        $"Falha ao remover: {string.Join(", ", cleanup.Value.Failed)}."));
            }
        }

        if (routed.Immediate.Office is { } officeRequest)
        {
            progress?.Report(new OperationProgress("office", Message: "Instalando o Office."));
            var installed = await _office.InstallAsync(officeRequest.Tool, officeRequest.Plan, progress, cancellationToken).ConfigureAwait(false);
            if (installed.IsSuccess)
                summary.Add("Office instalado.");
            else
                failures.Add(installed);
        }

        if (routed.IgnoredCount > 0)
            summary.Add($"{routed.IgnoredCount} item(ns) não aplicável(is) nesta fase.");

        if (failures.Count == 0)
        {
            if (phase == ExecutionPhase.FirstLogon)
                RemovePendingManifest();

            return OperationResult.Ok(string.Join(" ", summary));
        }

        var first = failures[0];
        var message = string.Join("; ", failures.Select(f => f.Message ?? f.ErrorCode.ToString()));
        return OperationResult.Fail(first.ErrorCode, message, first.NativeExitCode);
    }

    /// <summary>
    /// Deletes the deferred manifest once FirstLogon has completed without failures. A leftover file would only be
    /// re-run if someone re-registers the RunOnce entry, so a cleanup failure is reported in the log instead of failing the phase.
    /// </summary>
    private void RemovePendingManifest()
    {
        try
        {
            if (File.Exists(_paths.PendingManifestPath))
                File.Delete(_paths.PendingManifestPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Best-effort: the RunOnce value was already consumed by Windows, so the manifest is inert.
        }
    }

    private OperationResult Schedule(ProvisioningProfile deferred, string command)
    {
        try
        {
            var directory = Path.GetDirectoryName(_paths.PendingManifestPath)
                ?? throw new InvalidOperationException("Caminho do manifesto pendente inválido.");
            Directory.CreateDirectory(directory);

            // Write-then-move so a power loss never leaves a truncated manifest for the RunOnce entry to read.
            var temp = _paths.PendingManifestPath + ".tmp";
            File.WriteAllText(temp, ProvisioningProfileCodec.Serialize(deferred));
            File.Move(temp, _paths.PendingManifestPath, overwrite: true);

            _registry.SetString(
                RegistryHive.LocalMachine,
                ProvisioningPaths.RunOnceSubKey,
                ProvisioningPaths.RunOnceValueName,
                command);

            return OperationResult.Ok($"Tarefas de usuário agendadas em {_paths.PendingManifestPath}.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return OperationResult.Fail(OperationErrorCode.RegistryError, $"Falha ao agendar o FirstLogon: {ex.Message}");
        }
    }
}

/// <summary>What runs now in this phase, already typed for the specialists.</summary>
internal sealed record ImmediateWork(
    List<RegistryDWordTweak> Tweaks,
    AppxRequest? Appx,
    OfficeRequest? Office);

internal sealed record AppxRequest(AppxRemovalScope Scope, List<string> Packages);

internal sealed record OfficeRequest(OfficeDeploymentToolSource Tool, OfficeDeploymentPlan Plan);

/// <summary>Immediate work, the user-scoped remainder to defer, and how many items the phase cannot apply.</summary>
internal sealed record RoutedProfile(ImmediateWork Immediate, ProvisioningProfile DeferredProfile, int IgnoredCount);

/// <summary>Pure phase routing: decides what runs now, what is deferred, and what is ignored. Performs no I/O.</summary>
internal static class ProvisioningRouting
{
    public static TweakScope? ParseTweakScope(string? value) => value switch
    {
        "Machine" => TweakScope.Machine,
        "User" => TweakScope.User,
        _ => null
    };

    public static AppxRemovalScope? ParseAppxScope(string? value) => value switch
    {
        "Provisioned" => AppxRemovalScope.Provisioned,
        "CurrentUser" => AppxRemovalScope.CurrentUser,
        _ => null
    };

    public static RoutedProfile Route(ProvisioningProfile profile, ExecutionPhase phase)
    {
        var machine = new List<ProfileTweak>();
        var user = new List<ProfileTweak>();
        foreach (var tweak in profile.Tweaks ?? [])
        {
            if (ParseTweakScope(tweak.Scope) == TweakScope.User) user.Add(tweak); else machine.Add(tweak);
        }

        var ignored = 0;

        // Tweaks: Interactive runs all, SetupComplete runs Machine and defers User, FirstLogon runs User and ignores Machine.
        var (tweaksNow, tweaksLater) = phase switch
        {
            ExecutionPhase.Interactive => (machine.Concat(user).ToList(), new List<ProfileTweak>()),
            ExecutionPhase.SetupComplete => (machine, user),
            _ => (user, new List<ProfileTweak>())
        };
        if (phase == ExecutionPhase.FirstLogon)
            ignored += machine.Count;

        // Appx: the scope decides the phase. Provisioned runs as SYSTEM in SetupComplete; CurrentUser needs the user session.
        ProfileAppxCleanup? appxNowSource = null;
        ProfileAppxCleanup? appxLaterSource = null;
        if (profile.AppxCleanup is { Packages.Count: > 0 } appx)
        {
            var provisioned = ParseAppxScope(appx.Scope) == AppxRemovalScope.Provisioned;
            switch (phase)
            {
                case ExecutionPhase.Interactive:
                    appxNowSource = appx;
                    break;
                case ExecutionPhase.SetupComplete:
                    if (provisioned) appxNowSource = appx; else appxLaterSource = appx;
                    break;
                default: // FirstLogon
                    if (provisioned) ignored += appx.Packages.Count; else appxNowSource = appx;
                    break;
            }
        }

        // Office runs only where SYSTEM or an interactive admin can install it.
        OfficeRequest? officeNow = null;
        if (profile.Office is { } office)
        {
            if (phase is ExecutionPhase.SetupComplete or ExecutionPhase.Interactive)
                officeNow = ToOfficeRequest(office);
            else
                ignored++;
        }

        var immediate = new ImmediateWork(
            tweaksNow.Select(ToDefinition).ToList(),
            appxNowSource is null ? null : new AppxRequest(ParseAppxScope(appxNowSource.Scope)!.Value, appxNowSource.Packages),
            officeNow);

        var deferred = new ProvisioningProfile(
            ProvisioningProfile.CurrentSchemaVersion,
            tweaksLater.Count == 0 ? null : tweaksLater,
            appxLaterSource,
            null);

        return new RoutedProfile(immediate, deferred, ignored);
    }

    private static RegistryDWordTweak ToDefinition(ProfileTweak tweak) =>
        new(tweak.Id, ParseTweakScope(tweak.Scope)!.Value, tweak.SubKey, tweak.ValueName, tweak.Value);

    private static OfficeRequest ToOfficeRequest(ProfileOffice office)
    {
        var tool = new OfficeDeploymentToolSource(new Uri(office.OdtUrl, UriKind.Absolute), office.OdtSha256);
        var plan = new OfficeDeploymentPlan(
            office.ProductId,
            office.Languages ?? new List<string> { "pt-br" },
            office.ExcludedApps ?? new List<string>(),
            office.Channel ?? "Current");
        return new OfficeRequest(tool, plan);
    }
}
