using WinProvision.Packages.Contracts;
using WinProvision.Orchestration.Packages.Fallback;
using WinProvision.Orchestration.Packages.Privilege;
using WinProvision.Orchestration.Packages.Selection;
using WinProvision.Orchestration.Packages.Translation;

namespace WinProvision.Orchestration.Packages.Execution;

public sealed class PackageCoordinator(
    IPackageDescriptorReader descriptors,
    IPackageModuleInvoker invoker,
    IPackageScopePolicy scopePolicy,
    IPackageExecutionPort privilegedExecution,
    PackageFallbackPolicy fallback,
    IReadOnlyList<string> priority,
    IPackageMutationConcurrencyPolicy? mutationConcurrency = null,
    IPackageEngineInformationReader? engineInformation = null)
{
    private readonly SemaphoreSlim _mutationGate = new(1, 1);
    private readonly IPackageMutationConcurrencyPolicy _mutationConcurrency = mutationConcurrency
        ?? new PackageMutationConcurrencyPolicy(serializeChanges: true);

    public async ValueTask<PackageCoordinatorResult> ExecuteAsync(PackageOperationRequest request,
        IProgress<PackageProgress>? progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        request = PackageSourceSelection.Resolve(request);
        IReadOnlyList<PackageModuleRegistration> registrations = await descriptors.ReadAsync(
            request.Operation, cancellationToken).ConfigureAwait(false);
        List<PackageModuleRegistration> ordered = PackageModuleSelection.Order(registrations, priority)
            .Where(registration => PackageModuleSelection.Supports(registration.Descriptor, request)).ToList();
        bool serialize = _mutationConcurrency.ShouldSerialize(request, ordered);
        if (serialize) await _mutationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await ExecuteOrderedAsync(request, ordered, progress, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            if (serialize) _mutationGate.Release();
        }
    }

    private async ValueTask<PackageCoordinatorResult> ExecuteOrderedAsync(PackageOperationRequest request,
        IReadOnlyList<PackageModuleRegistration> ordered, IProgress<PackageProgress>? progress,
        CancellationToken cancellationToken)
    {
        PackageCoordinatorResult last = PackageCoordinatorResult.NotSupported;
        bool previousAttemptElevated = false;
        foreach (PackageModuleRegistration registration in ordered)
        {
            PackageOperationDescriptor operation = PackageModuleSelection.Describe(registration.Descriptor, request);
            PackageActionDescriptor? action = PackageModuleSelection.DescribeAction(operation, request);
            if (!await SupportsVersionAsync(registration.Key, operation, action, request, cancellationToken).ConfigureAwait(false))
                return Translate(new(PackageResultCategory.UnsupportedOption,
                    DiagnosticKey: PackageMessageKey.VersionOptionUnsupported,
                    OperationStarted: PackageOperationStarted.No), registration.Key);

            PackageOperationRequirements requirements = await invoker.EvaluateRequirementsAsync(
                registration.Key, request, cancellationToken).ConfigureAwait(false);
            PackageOperationEffect effect = action?.Effect ?? operation.Effect;
            if (effect == PackageOperationEffect.Unknown || requirements.Effect == PackageOperationEffect.ChangesState)
                effect = requirements.Effect;

            PackageOperationResult result;
            if (requirements.FailureCategory is { } failedRequirement)
            {
                result = new(failedRequirement, requirements.RawCode, OperationStarted: PackageOperationStarted.No);
            }
            else
            {
                PackageExecutionPrivilege dynamic = PackagePrivilegeDecision.Resolve(requirements.PrivilegeRequirement);
                PackageExecutionPrivilege declared = PackagePrivilegeDecision.Resolve(
                    action?.PrivilegeRequirement ?? operation.PrivilegeRequirement);
                PackageExecutionPrivilege privilege = dynamic == PackageExecutionPrivilege.Undetermined ? declared : dynamic;
                bool conflict = dynamic != PackageExecutionPrivilege.Undetermined
                    && declared != PackageExecutionPrivilege.Undetermined && dynamic != declared;

                if (privilege == PackageExecutionPrivilege.Prohibited)
                    return new(PackageCoordinatorResultKind.PrivilegeContextRejected,
                        new PackageOperationResult(PackageResultCategory.PrivilegeContextProhibited,
                            OperationStarted: PackageOperationStarted.No), registration.Key,
                        MessageKey: conflict ? PackageMessageKey.PrivilegeRequirementConflict
                            : PackageMessageKey.PrivilegeContextProhibited);

                bool unknown = privilege == PackageExecutionPrivilege.Undetermined;
                bool policyRequiresElevation = await scopePolicy.RequiresElevationAsync(
                    request, requirements.Installer, cancellationToken).ConfigureAwait(false);
                conflict |= policyRequiresElevation && privilege == PackageExecutionPrivilege.Normal;
                bool elevated = privilege == PackageExecutionPrivilege.Required
                    || (unknown && (policyRequiresElevation || previousAttemptElevated));
                result = elevated
                    ? await ExecutePrivilegedAsync(registration.Key, request, progress, cancellationToken).ConfigureAwait(false)
                    : await invoker.ExecuteAsync(registration.Key, request, progress, cancellationToken).ConfigureAwait(false);

                if (unknown && !elevated && result.Category == PackageResultCategory.PrivilegeInsufficient
                    && result.OperationStarted == PackageOperationStarted.No)
                {
                    elevated = true;
                    result = await ExecutePrivilegedAsync(registration.Key, request, progress, cancellationToken).ConfigureAwait(false);
                }
                previousAttemptElevated = elevated;
                if (elevated && requirements.InstallerElevationProhibited
                    && result.RawCode is not null
                    && result.Category is PackageResultCategory.PrivilegeContextProhibited or PackageResultCategory.PrivilegeInsufficient)
                {
                    result = result with { Category = PackageResultCategory.InstallerFailure, DiagnosticKey = null };
                }

                else if (conflict)
                    result = result with { DiagnosticKey = PackageMessageKey.PrivilegeRequirementConflict };
            }

            if (result.Category == PackageResultCategory.InvalidRequest
                && result.DiagnosticKey == PackageMessageKey.ArgumentsRejectedByEngine
                && result.RawCode is not null && PackageEngineVersionPolicy.HasUndatedOption(operation, action, request))
            {
                result = result with { Category = PackageResultCategory.UnsupportedOption,
                    DiagnosticKey = PackageMessageKey.OptionUnsupported };
            }

            last = Translate(result, registration.Key);
            if (!fallback.CanContinue(registration.AllowInfrastructureFallback, effect, result))
                break;
        }

        return last;
    }

    private async ValueTask<bool> SupportsVersionAsync(string registrationKey, PackageOperationDescriptor operation,
        PackageActionDescriptor? action, PackageOperationRequest request, CancellationToken cancellationToken)
    {
        Version? minimum = PackageEngineVersionPolicy.MinimumVersion(operation, action, request);
        if (minimum is null && request.EngineTarget is null)
            return true;
        if (engineInformation is null)
            return false;

        PackageEngineInformation? actual = await engineInformation.ReadAsync(registrationKey, request.EngineTarget,
            cancellationToken).ConfigureAwait(false);
        return actual is not null && (minimum is null || actual.Version >= minimum)
            && (request.EngineTarget?.Version is not { } targetVersion || actual.Version == targetVersion)
            && (request.EngineTarget?.Channel is not { } targetChannel
                || string.Equals(actual.Channel, targetChannel, StringComparison.OrdinalIgnoreCase));
    }

    private static PackageCoordinatorResult Translate(PackageOperationResult result, string? registrationKey)
    {
        (PackageDecision decision, PackageMessageKey messageKey) = PackageResultTranslator.Translate(result.Category);
        return new(PackageCoordinatorResultKind.Completed, result, registrationKey, decision, result.DiagnosticKey ?? messageKey);
    }

    private async ValueTask<PackageOperationResult> ExecutePrivilegedAsync(string registrationKey,
        PackageOperationRequest request, IProgress<PackageProgress>? progress, CancellationToken cancellationToken)
    {
        Guid correlationId = Guid.NewGuid();
        IProgress<PackageExecutionProgress>? protocolProgress = progress is null ? null
            : new Progress<PackageExecutionProgress>(update => progress.Report(update.Progress));
        PackageExecutionResponse response = await privilegedExecution.ExecuteAsync(
            new PackageExecutionRequest(correlationId, registrationKey, request), protocolProgress,
            cancellationToken).ConfigureAwait(false);
        return response.Result;
    }

}

public interface IPackageModuleInvoker
{
    ValueTask<PackageOperationRequirements> EvaluateRequirementsAsync(string registrationKey,
        PackageOperationRequest request, CancellationToken cancellationToken);
    ValueTask<PackageOperationResult> ExecuteAsync(string registrationKey, PackageOperationRequest request,
        IProgress<PackageProgress>? progress, CancellationToken cancellationToken);
}
public enum PackageCoordinatorResultKind { NotSupported, Completed, PrivilegeContextRejected }
public sealed record PackageCoordinatorResult(PackageCoordinatorResultKind Kind,
    PackageOperationResult? Result = null, string? RegistrationKey = null, PackageDecision? Decision = null,
    PackageMessageKey? MessageKey = null)
{
    public static PackageCoordinatorResult NotSupported { get; } = new(PackageCoordinatorResultKind.NotSupported);
}

