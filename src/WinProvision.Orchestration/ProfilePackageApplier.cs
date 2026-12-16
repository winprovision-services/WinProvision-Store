using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Packages;

namespace WinProvision.Orchestration;

/// <summary>
/// Host-side adapter that gives the Provisioning domain an <see cref="IProfilePackageApplier"/> backed by
/// <see cref="MultiProviderOrchestrator"/>. It maps the profile's provider names to canonical provider ids and
/// delegates to the serialized mutation queue, so profile installs share the same lock as interactive commands.
/// </summary>
public sealed class ProfilePackageApplier(MultiProviderOrchestrator packages) : IProfilePackageApplier
{
    private readonly MultiProviderOrchestrator _packages = packages ?? throw new ArgumentNullException(nameof(packages));

    /// <summary>Profile vocabulary to canonical provider id. Unknown names return <c>null</c>.</summary>
    public static string? ProviderIdFor(string provider) => provider switch
    {
        "winget" => ProviderIds.WinGet,
        "msstore" => ProviderIds.MicrosoftStore,
        "choco" => ProviderIds.Chocolatey,
        "winps" => ProviderIds.WindowsPowerShell,
        "pwsh" => ProviderIds.PowerShell7,
        _ => null,
    };

    public Task<OperationResult> InstallAsync(
        PackageApplyItem item,
        IProgress<OperationProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(item);

        var providerId = ProviderIdFor(item.Provider);
        if (providerId is null)
            return Task.FromResult(OperationResult.Fail(OperationErrorCode.InvalidArgument,
                $"Provedor '{item.Provider}' desconhecido no perfil."));

        var request = new InstallRequest(
            new PackageIdentity(providerId, item.PackageId),
            item.Version,
            item.Scope,
            Silent: true,
            CustomArguments: item.CustomArguments);

        return _packages.InstallAsync(request, progress, cancellationToken);
    }
}
