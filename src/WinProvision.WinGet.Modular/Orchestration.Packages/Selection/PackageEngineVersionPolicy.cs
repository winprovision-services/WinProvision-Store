using WinProvision.Packages.Contracts;

namespace WinProvision.Orchestration.Packages.Selection;

public interface IPackageEngineInformationReader
{
    ValueTask<PackageEngineInformation?> ReadAsync(string registrationKey, PackageEngineTarget? target,
        CancellationToken cancellationToken);
}

internal static class PackageEngineVersionPolicy
{
    public static Version? MinimumVersion(PackageOperationDescriptor operation, PackageActionDescriptor? action,
        PackageOperationRequest request)
    {
        Version? minimum = Max(operation.SinceVersion, action?.SinceVersion);
        IReadOnlyList<OperationOptionDescriptor> options = action?.Options ?? operation.Options;
        foreach (OperationOptionDescriptor option in options)
        {
            if (IsSupplied(operation, option, request))
                minimum = Max(minimum, option.SinceVersion);
        }
        return minimum;
    }

    public static bool HasUndatedOption(PackageOperationDescriptor operation, PackageActionDescriptor? action,
        PackageOperationRequest request) => (action?.Options ?? operation.Options)
        .Any(option => option.SinceVersion is null && option.NativeContractVersion is null
            && IsSupplied(operation, option, request));

    private static bool IsSupplied(PackageOperationDescriptor operation, OperationOptionDescriptor option,
        PackageOperationRequest request) =>
        (request.Version is not null && string.Equals(option.Name, nameof(request.Version), StringComparison.OrdinalIgnoreCase))
                || (request.Source is not null && string.Equals(option.Name, nameof(request.Source), StringComparison.OrdinalIgnoreCase))
                || (request.Query is not null && string.Equals(option.Name, operation.QueryOptionName, StringComparison.OrdinalIgnoreCase))
                || request.Options?.Any(supplied =>
                    string.Equals(supplied.Name, option.Name, StringComparison.OrdinalIgnoreCase)) == true;

    private static Version? Max(Version? left, Version? right) => right > left || left is null ? right : left;
}
