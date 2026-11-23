using WinProvision.Packages.Contracts;

namespace WinProvision.Orchestration.Packages.Selection;

public sealed record PackageModuleRegistration(string Key, PackageModuleDescriptor Descriptor,
    bool AllowInfrastructureFallback = false);

public interface IPackageDescriptorReader
{
    ValueTask<IReadOnlyList<PackageModuleRegistration>> ReadAsync(PackageOperation operation,
        CancellationToken cancellationToken);
}

public static class PackageModuleSelection
{
    public static List<PackageModuleRegistration> Order(IReadOnlyList<PackageModuleRegistration> registrations,
        IReadOnlyList<string> priority)
    {
        var byKey = registrations.ToDictionary(item => item.Key, StringComparer.Ordinal);
        var result = new List<PackageModuleRegistration>();
        foreach (string key in priority)
            if (byKey.Remove(key, out PackageModuleRegistration? found)) result.Add(found);
        return result;
    }

    public static PackageOperationDescriptor Describe(PackageModuleDescriptor descriptor, PackageOperationRequest request) =>
        descriptor.Operations.Single(item => item.Operation == request.Operation);

    public static PackageActionDescriptor? DescribeAction(PackageOperationDescriptor operation, PackageOperationRequest request) =>
        request.Action is null ? null : operation.Actions?.FirstOrDefault(item =>
            string.Equals(item.Name, request.Action, StringComparison.OrdinalIgnoreCase));

    public static bool Supports(PackageModuleDescriptor descriptor, PackageOperationRequest request)
    {
        PackageOperationDescriptor? operation = descriptor.Operations.FirstOrDefault(item => item.Operation == request.Operation);
        if (operation is null) return false;
        PackageActionDescriptor? action = DescribeAction(operation, request);
        if (action is null && (request.Action is not null || operation.ActionRequired)) return false;
        IReadOnlyList<OperationOptionDescriptor> allowed = action?.Options ?? operation.Options;
        return (request.Options ?? Array.Empty<PackageOption>()).All(option => allowed.Any(item =>
            string.Equals(item.Name, option.Name, StringComparison.OrdinalIgnoreCase)));
    }
}
