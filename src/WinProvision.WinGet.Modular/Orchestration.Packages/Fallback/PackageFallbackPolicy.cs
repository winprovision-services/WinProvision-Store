using WinProvision.Packages.Contracts;

namespace WinProvision.Orchestration.Packages.Fallback;

public sealed class PackageFallbackPolicy(Predicate<PackageOperationResult>? temporaryFallback = null)
{
    [ExhaustiveDecisionTable(typeof(PackageOperationEffect))]
    public bool CanContinue(bool allowed, PackageOperationEffect effect, PackageOperationResult result) =>
        allowed && (effect == PackageOperationEffect.ChangesState
            && IsTemporaryFallback(result)
            || result.Category == PackageResultCategory.EngineFailure && (effect switch
        {
            PackageOperationEffect.ReadOnly => true,
            PackageOperationEffect.ChangesState => result.OperationStarted == PackageOperationStarted.No,
            PackageOperationEffect.Unknown => false,
            _ => false
        }));

    public bool IsTemporaryFallback(PackageOperationResult result) => temporaryFallback?.Invoke(result) == true;
}
