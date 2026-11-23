using WinProvision.Orchestration.Packages.Selection;
using WinProvision.Packages.Contracts;

namespace WinProvision.Orchestration.Packages.Execution;

public interface IPackageMutationConcurrencyPolicy
{
    bool ShouldSerialize(PackageOperationRequest request,
        IReadOnlyList<PackageModuleRegistration> compatibleModules);
}

public sealed class PackageMutationConcurrencyPolicy(bool serializeChanges) : IPackageMutationConcurrencyPolicy
{
    public bool ShouldSerialize(PackageOperationRequest request,
        IReadOnlyList<PackageModuleRegistration> compatibleModules) => serializeChanges
        && compatibleModules.Any(registration =>
        {
            PackageOperationDescriptor operation = PackageModuleSelection.Describe(registration.Descriptor, request);
            PackageOperationEffect effect = PackageModuleSelection.DescribeAction(operation, request)?.Effect ?? operation.Effect;
            return effect != PackageOperationEffect.ReadOnly;
        });
}
