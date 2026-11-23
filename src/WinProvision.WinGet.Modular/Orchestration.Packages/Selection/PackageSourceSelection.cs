using WinProvision.Packages.Contracts;

namespace WinProvision.Orchestration.Packages.Selection;

public static class PackageSourceSelection
{
    public static PackageOperationRequest Resolve(PackageOperationRequest request)
    {
        if (request.Operation is not (PackageOperation.Install or PackageOperation.Upgrade or PackageOperation.Uninstall
            or PackageOperation.Download or PackageOperation.Repair or PackageOperation.Search or PackageOperation.Show
            or PackageOperation.List or PackageOperation.Pin) || !string.IsNullOrWhiteSpace(request.Source))
            return request;

        IReadOnlyList<PackageOption> options = request.Options ?? [];
        PackageOption[] sourceOptions = options.Where(option =>
            option.Name.Equals(nameof(PackageOperationRequest.Source), StringComparison.OrdinalIgnoreCase)).ToArray();
        if (sourceOptions is [var source] && !string.IsNullOrWhiteSpace(source.Value))
            return request with { Source = source.Value, Options = options.Where(option => option != source).ToArray() };
        if (sourceOptions.Length != 0)
            return request;

        bool hasTarget = request.PackageId is not null || request.Query is not null
            || request.Arguments is { Count: > 0 } || request.Selectors is { Count: > 0 }
            || options.Any(option => option.Name.Equals(PackageSourceDefaults.IdOption, StringComparison.OrdinalIgnoreCase)
                || option.Name.Equals(PackageSourceDefaults.QueryOption, StringComparison.OrdinalIgnoreCase));
        return hasTarget ? request with { Source = PackageSourceDefaults.DefaultSource } : request;
    }
}
