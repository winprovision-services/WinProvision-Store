using WinProvision.Packages.Contracts;

namespace WinProvision.Orchestration.Packages.Fallback;

public sealed class PackageFallbackPolicy
{
    [ExhaustiveDecisionTable(typeof(PackageOperationEffect))]
    public bool CanContinue(bool allowed, PackageOperationEffect effect, PackageOperationResult result) =>
        allowed && result.Category == PackageResultCategory.EngineFailure && (effect switch
        {
            PackageOperationEffect.ReadOnly => true,
            PackageOperationEffect.ChangesState => result.OperationStarted == PackageOperationStarted.No,
            PackageOperationEffect.Unknown => false,
            _ => false
        });

}
