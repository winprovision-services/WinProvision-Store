using System.Text.Json;
using WinProvision.Adapters.WinGet.Com;
using WinProvision.Modules.WinGet.Com;
using WinProvision.Packages.Contracts;
using Xunit;

namespace WinProvision.Modules.WinGet.Com.Tests;

public sealed class WinGetComModuleTests
{
    [Fact]
    public async Task Catalog_cause_requires_an_explicit_engine_treatment()
    {
        using var catalog = JsonDocument.Parse(File.ReadAllText(
            Path.Combine(AppContext.BaseDirectory, "winget-causas-v1.29.380.json")));
        foreach (JsonElement entry in catalog.RootElement.GetProperty("entries").EnumerateArray())
        {
            Assert.False(string.IsNullOrWhiteSpace(entry.GetProperty("emission").GetProperty("file").GetString()));
            Assert.True(entry.GetProperty("emission").GetProperty("line").GetInt32() > 0);
            if (entry.GetProperty("hresult").ValueKind == JsonValueKind.Null)
            {
                Assert.False(string.IsNullOrWhiteSpace(entry.GetProperty("observabilityLimit").GetString()));
                continue;
            }

            uint code = Convert.ToUInt32(entry.GetProperty("hresult").GetString(), 16);
            var expected = Enum.Parse<PackageResultCategory>(entry.GetProperty("expectedCategory").GetProperty("com").GetString()!);
            Assert.NotEqual(PackageResultCategory.Unknown, expected);
            var module = new WinGetComModule(new FakeApi(new PackageApiResult(2, "CatalogError",
                unchecked((int)code), StatusDomain: PackageApiStatusDomain.InstallResult)));
            foreach (var value in entry.GetProperty("operations").EnumerateArray())
            {
                var operation = Enum.Parse<PackageOperation>(value.GetString()!, ignoreCase: true);
                var result = await module.ExecuteAsync(new(operation, PackageId: "package.synthetic"),
                    null, CancellationToken.None);
                Assert.Equal(expected, result.Category);
                Assert.Equal(code, result.ExtendedRawCode?.Value);
            }
        }
    }


    [Theory]
    [InlineData("1,2,3", "1", 0)]
    [InlineData("1,2,3", "3", 2)]
    [InlineData("", "3", -1)]
    [InlineData("1,2,1", "1", 0)]
    public void Explicit_version_is_selected_without_querying_the_iterable_interface(
        string versions, string requested, int expectedIndex)
    {
        var vector = new IndexOnlyVersions(versions.Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select((version, index) => new SyntheticVersion(version, index)).ToArray());
        var result = WinGetComApiAdapterBase.FindVersionByIndex(vector, version => version.Version == requested);
        Assert.Equal(expectedIndex, result?.Index ?? -1);
    }

    private sealed record SyntheticVersion(string Version, int Index);

    private sealed class IndexOnlyVersions(SyntheticVersion[] versions) : IReadOnlyList<SyntheticVersion>
    {
        public int Count => versions.Length;
        public SyntheticVersion this[int index] => versions[index];
        public IEnumerator<SyntheticVersion> GetEnumerator() =>
            throw new InvalidCastException("E_NOINTERFACE");
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    public static IEnumerable<object[]> ManifestDenialCodes()
    {
        using var catalog = JsonDocument.Parse(File.ReadAllText(
            Path.Combine(AppContext.BaseDirectory, "winget-causas-v1.29.380.json")));
        var entry = catalog.RootElement.GetProperty("entries").EnumerateArray().Single(row =>
            row.GetProperty("symbol").GetString() == "APPINSTALLER_CLI_ERROR_INSTALL_UPGRADE_NOT_SUPPORTED");
        yield return [Convert.ToUInt32(entry.GetProperty("hresult").GetString(), 16)];
    }

    [Theory]
    [MemberData(nameof(ManifestDenialCodes))]
    public async Task Upgrade_denied_by_manifest_preserves_native_catalog_status_and_hresult(uint upgradeDenied)
    {
        var api = new FakeApi(new PackageApiResult(2, "CatalogError", unchecked((int)upgradeDenied),
            StatusDomain: PackageApiStatusDomain.InstallResult));
        var module = new WinGetComModule(api);

        PackageOperationResult result = await module.ExecuteAsync(
            new(PackageOperation.Upgrade, PackageId: "package.synthetic"), null, CancellationToken.None);

        Assert.Equal(PackageResultCategory.NoApplicableUpgrade, result.Category);
        Assert.Equal("CatalogError", result.RawCode?.Symbol);
        Assert.Equal(upgradeDenied, (uint?)result.ExtendedRawCode?.Value);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("second.synthetic")]
    public async Task Install_passes_requested_catalog_name_to_com(string? source)
    {
        var api = new FakeApi(new PackageApiResult(0, "Ok", 0, StatusDomain: PackageApiStatusDomain.InstallResult));
        var module = new WinGetComModule(api);

        PackageOperationResult result = await module.ExecuteAsync(
            new(PackageOperation.Install, PackageId: "package.synthetic", Source: source), null, CancellationToken.None);

        Assert.Equal(PackageResultCategory.Success, result.Category);
        Assert.NotNull(api.Request);
        Assert.Equal(source, api.Request.Source);
    }

    [Theory]
    [InlineData(PackageOperation.List, true, false, true)]
    [InlineData(PackageOperation.List, true, true, false)]
    [InlineData(PackageOperation.List, false, false, false)]
    [InlineData(PackageOperation.Upgrade, true, false, true)]
    [InlineData(PackageOperation.Install, true, false, false)]
    [InlineData(PackageOperation.Uninstall, true, false, true)]
    [InlineData(PackageOperation.Repair, true, false, true)]
    [InlineData(PackageOperation.Search, true, false, false)]
    public void Installed_id_uses_cli_exact_filter_without_overriding_explicit_selectors(
        PackageOperation operation, bool hasId, bool hasSelector, bool addsIdFilter)
    {
        const string id = "package.synthetic";
        var originalFilter = new PackageMatchCriterion(PackageSearchField.Name, PackageMatchMode.ContainsIgnoreCase, "synthetic");
        var request = new PackageApiRequest(operation, PackageId: hasId ? id : null,
            Selectors: hasSelector ? [originalFilter] : null, Filters: [originalFilter]);

        PackageApiRequest actual = WinGetComApiAdapterBase.WithInstalledIdFilter(request);

        if (addsIdFilter)
        {
            Assert.Null(actual.PackageId);
            Assert.Equal(new[] { originalFilter, new PackageMatchCriterion(PackageSearchField.Id, PackageMatchMode.Exact, id) },
                actual.Filters);
        }
        else
        {
            Assert.Same(request, actual);
        }
    }

    public static IEnumerable<object?[]> UninstallScopeCases()
    {
        using var document = System.Text.Json.JsonDocument.Parse(
            File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "uninstall-scope.json")));
        foreach (var row in document.RootElement.EnumerateArray())
            yield return [row.TryGetProperty("Operation", out var operation)
                    ? Enum.Parse<PackageOperation>(operation.GetString()!) : PackageOperation.Uninstall,
                row.GetProperty("Scope").GetString(), row.GetProperty("Technology").GetString(),
                row.GetProperty("Prohibited").GetBoolean(),
                Enum.Parse<PackagePrivilegeRequirement>(row.GetProperty("Requirement").GetString()!),
                Enum.Parse<PackagePrivilegeSource>(row.GetProperty("Source").GetString()!)];
    }

    [Theory]
    [MemberData(nameof(UninstallScopeCases))]
    public void Mutations_route_using_effective_scope_and_report_manifest_prohibition(PackageOperation operation,
        string? scope, string? technology,
        bool prohibited, PackagePrivilegeRequirement privilege, PackagePrivilegeSource source)
    {
        if (operation != PackageOperation.Uninstall)
        {
            var installer = WinGetComApiAdapterBase.ReadInstallerElevation(prohibited
                ? Microsoft.Management.Deployment.ElevationRequirement.ElevationProhibited : default);
            Assert.Equal(prohibited, installer.Prohibited);
            var decision = WinGetComApiAdapterBase.ResolveDeclaredScope(
                WinGetComApiAdapterBase.ResolveInstallPrivilege(operation, installer.Requirement,
                    WinGetComApiAdapterBase.InstalledRemovalPrivilege(scope, technology)),
                PackageScopeKind.Unknown);
            Assert.Equal(privilege, decision);
            Assert.True(WinProvision.Orchestration.Packages.Privilege.PackageScopeRouting
                .RequiresElevationForUnknownMutation(operation, decision == PackagePrivilegeRequirement.Unknown, pinnedPortable: false));
            return;
        }
        var requirements = WinGetComApiAdapterBase.ResolveUninstallPrivilege(scope, technology, prohibited);
        Assert.Equal(privilege, requirements.PrivilegeRequirement);
        Assert.Equal(source, requirements.PrivilegeSource);
        Assert.Equal(prohibited, requirements.InstallerElevationProhibited);
        Assert.Equal(requirements.PrivilegeRequirement == PackagePrivilegeRequirement.Unknown,
            WinProvision.Orchestration.Packages.Privilege.PackageScopeRouting.RequiresElevationForUnknownMutation(
                operation, requirements.PrivilegeRequirement == PackagePrivilegeRequirement.Unknown, pinnedPortable: false));
    }

    public static IEnumerable<object?[]> InstalledRemovalCases =>
        File.ReadLines(Path.Combine(AppContext.BaseDirectory, "installed-removal-privilege.txt"))
            .Select(line => line.Split('\t'))
            .Select(row => new object?[] { row[0].Length == 0 ? null : row[0], row[1],
                Enum.Parse<PackagePrivilegeRequirement>(row[2]) });

    [Theory]
    [MemberData(nameof(InstalledRemovalCases))]
    public void Installed_removal_requires_elevation_only_when_metadata_identifies_machine_msi(
        string? scope, string? technology, PackagePrivilegeRequirement expected)
    {
        Assert.Equal(expected, WinGetComApiAdapterBase.InstalledRemovalPrivilege(scope, technology));
        foreach (PackageOperation operation in new[] { PackageOperation.Install, PackageOperation.Upgrade, PackageOperation.Uninstall })
        {
            foreach (PackageScopeKind declaredScope in new[] { PackageScopeKind.User, PackageScopeKind.Machine, PackageScopeKind.Unknown })
            {
                var actual = operation == PackageOperation.Uninstall
                    ? WinGetComApiAdapterBase.InstalledRemovalPrivilege(declaredScope == PackageScopeKind.Unknown ? null : declaredScope.ToString(), technology)
                    : WinGetComApiAdapterBase.ResolveDeclaredScope(
                        WinGetComApiAdapterBase.ResolveInstallPrivilege(operation, PackagePrivilegeRequirement.Unknown, PackagePrivilegeRequirement.Unknown), declaredScope);
                var expectedScope = declaredScope == PackageScopeKind.User
                    ? PackagePrivilegeRequirement.DoesNotRequireElevation
                    : operation == PackageOperation.Uninstall && declaredScope == PackageScopeKind.Machine && (string.Equals(technology, "msi", StringComparison.OrdinalIgnoreCase) || string.Equals(technology, "wix", StringComparison.OrdinalIgnoreCase))
                        ? PackagePrivilegeRequirement.RequiresElevation : PackagePrivilegeRequirement.Unknown;
                Assert.Equal(expectedScope, actual);
            }
        }
    }

    [Theory]
    [InlineData(PackageOperation.Upgrade, PackagePrivilegeRequirement.Unknown, PackagePrivilegeRequirement.RequiresElevation, PackagePrivilegeRequirement.RequiresElevation)]
    [InlineData(PackageOperation.Upgrade, PackagePrivilegeRequirement.ElevatesSelf, PackagePrivilegeRequirement.RequiresElevation, PackagePrivilegeRequirement.RequiresElevation)]
    [InlineData(PackageOperation.Upgrade, PackagePrivilegeRequirement.MustNotBeElevated, PackagePrivilegeRequirement.RequiresElevation, PackagePrivilegeRequirement.MustNotBeElevated)]
    [InlineData(PackageOperation.Upgrade, PackagePrivilegeRequirement.Unknown, PackagePrivilegeRequirement.Unknown, PackagePrivilegeRequirement.Unknown)]
    [InlineData(PackageOperation.Install, PackagePrivilegeRequirement.Unknown, PackagePrivilegeRequirement.RequiresElevation, PackagePrivilegeRequirement.Unknown)]
    [InlineData(PackageOperation.Install, PackagePrivilegeRequirement.ElevatesSelf, PackagePrivilegeRequirement.Unknown, PackagePrivilegeRequirement.RequiresElevation)]
    [InlineData(PackageOperation.Install, PackagePrivilegeRequirement.RequiresElevation, PackagePrivilegeRequirement.Unknown, PackagePrivilegeRequirement.RequiresElevation)]
    public void Upgrade_checks_elevation_for_removal_of_installed_machine_msi(PackageOperation operation,
        PackagePrivilegeRequirement installer, PackagePrivilegeRequirement removal, PackagePrivilegeRequirement expected)
    {
        Assert.Equal(expected, WinGetComApiAdapterBase.ResolveInstallPrivilege(operation, installer, removal));
    }

    private static readonly PackageOperation[] ReadAndInstall =
        [PackageOperation.Search, PackageOperation.Show, PackageOperation.Install];
    public static IEnumerable<object[]> FindStatuses => new[]
    {
        new object[] { 0, "Ok" }, new object[] { 1, "BlockedByPolicy" }, new object[] { 2, "CatalogError" },
        new object[] { 3, "InternalError" }, new object[] { 4, "InvalidOptions" },
        new object[] { 5, "AuthenticationError" }, new object[] { 6, "AccessDenied" }
    }.SelectMany(status => ReadAndInstall.Select(operation => new object[] { operation, status[0], status[1] }));

    public static IEnumerable<object[]> ConnectStatuses => new[]
    {
        new object[] { 0, "Ok", PackageResultCategory.Success },
        new object[] { 1, "CatalogError", PackageResultCategory.CatalogOrSourceFailure },
        new object[] { 2, "SourceAgreementsNotAccepted", PackageResultCategory.AgreementRequired }
    }.SelectMany(status => ReadAndInstall.Select(operation => new object[] { operation, status[0], status[1], status[2] }));

    public static IEnumerable<object[]> InstallStatuses => new[]
    {
        new object[] { 0, "Ok" }, new object[] { 1, "BlockedByPolicy" }, new object[] { 2, "CatalogError" },
        new object[] { 3, "InternalError" }, new object[] { 4, "InvalidOptions" }, new object[] { 5, "DownloadError" },
        new object[] { 6, "InstallError" }, new object[] { 7, "ManifestError" }, new object[] { 8, "NoApplicableInstallers" },
        new object[] { 9, "NoApplicableUpgrade" }, new object[] { 10, "PackageAgreementsNotAccepted" }
    };
    public static IEnumerable<object[]> HResultExamples => new[]
    {
        new object[] { unchecked((int)0x80070070), "ERROR_DISK_FULL" },
        new object[] { unchecked((int)0x80070659), "ERROR_INSTALL_PACKAGE_REJECTED" }
    };

    [Fact]
    public void Documented_status_and_hresult_tables_are_nonempty()
    {
        Assert.NotEmpty(FindStatuses);
        Assert.NotEmpty(ConnectStatuses);
        Assert.NotEmpty(InstallStatuses);
        Assert.NotEmpty(HResultExamples);
    }

    [Theory]
    [MemberData(nameof(FindStatuses))]
    public async Task Each_documented_find_status_is_categorized_and_preserved(
        PackageOperation operation, int value, string name)
    {
        var module = new WinGetComModule(new FakeApi(new PackageApiResult(value, name, 0,
            StatusDomain: PackageApiStatusDomain.FindPackagesResult, OperationStarted: operation == PackageOperation.Install
                ? PackageOperationStarted.No : PackageOperationStarted.Yes)));
        PackageOperationResult result = await module.ExecuteAsync(
            Request(operation), null, CancellationToken.None);
        Assert.Equal(Expected(name), result.Category);
        Assert.Equal(value, result.RawCode?.Value);
        Assert.Equal(name, result.RawCode?.Symbol);
        Assert.Equal(operation == PackageOperation.Install ? PackageOperationStarted.No : PackageOperationStarted.Yes,
            result.OperationStarted);
    }

    [Theory]
    [MemberData(nameof(InstallStatuses))]
    public async Task Each_documented_install_status_is_categorized_and_preserved(int value, string name)
    {
        var module = new WinGetComModule(new FakeApi(new PackageApiResult(value, name, 0,
            StatusDomain: PackageApiStatusDomain.InstallResult, OperationStarted: StartedForInstall(name))));
        PackageOperationResult result = await module.ExecuteAsync(
            new PackageOperationRequest(PackageOperation.Install, PackageId: "pkg.synthetic.example"), null, CancellationToken.None);
        Assert.Equal(Expected(name), result.Category);
        Assert.Equal(value, result.RawCode?.Value);
        Assert.Equal(name, result.RawCode?.Symbol);
        Assert.Equal(StartedForInstall(name), result.OperationStarted);
    }

    [Theory]
    [MemberData(nameof(ConnectStatuses))]
    public async Task Each_documented_connect_status_is_categorized_and_preserved(
        PackageOperation operation, int value, string name, PackageResultCategory expected)
    {
        var module = new WinGetComModule(new FakeApi(new PackageApiResult(value, name, 0,
            StatusDomain: PackageApiStatusDomain.ConnectResult, OperationStarted: operation == PackageOperation.Install
                ? PackageOperationStarted.No : PackageOperationStarted.Yes)));
        PackageOperationResult result = await module.ExecuteAsync(
            Request(operation), null, CancellationToken.None);
        Assert.Equal(expected, result.Category);
        Assert.Equal(value, result.RawCode?.Value);
        Assert.Equal(name, result.RawCode?.Symbol);
        Assert.Equal(operation == PackageOperation.Install ? PackageOperationStarted.No : PackageOperationStarted.Yes,
            result.OperationStarted);
    }

    [Theory]
    [MemberData(nameof(HResultExamples))]
    public async Task Each_hresult_example_from_the_official_specification_is_preserved(int hresult, string symbol)
    {
        var module = new WinGetComModule(new FakeApi(new PackageApiResult(6, "InstallError", hresult,
            StatusDomain: PackageApiStatusDomain.InstallResult)));

        PackageOperationResult result = await module.ExecuteAsync(
            new PackageOperationRequest(PackageOperation.Install, PackageId: "pkg.synthetic.example"), null, CancellationToken.None);

        Assert.Equal(PackageResultCategory.InstallerFailure, result.Category);
        Assert.Equal(unchecked((uint)hresult), result.ExtendedRawCode?.Value);
        Assert.Equal(new RawResultCode(RawResultDomain.HResult, unchecked((uint)hresult)), result.ExtendedRawCode);
        Assert.Equal(PackageOperationStarted.Unknown, result.OperationStarted);
        Assert.NotEmpty(symbol);
    }

    [Fact]
    public async Task Undocumented_future_status_remains_unknown_with_its_raw_value()
    {
        var module = new WinGetComModule(new FakeApi(new PackageApiResult(123456789, "FutureStatus", 0,
            StatusDomain: PackageApiStatusDomain.FindPackagesResult)));
        PackageOperationResult result = await module.ExecuteAsync(
            new PackageOperationRequest(PackageOperation.Search, Query: "query.synthetic"), null, CancellationToken.None);
        Assert.Equal(PackageResultCategory.Unknown, result.Category);
        Assert.Equal(123456789, result.RawCode?.Value);
        Assert.Equal("FutureStatus", result.RawCode?.Symbol);
    }

    [Fact]
    public async Task Undeclared_operation_is_not_sent_to_the_api()
    {
        var api = new FakeApi(new PackageApiResult(0, "Ok", 0));
        var module = new WinGetComModule(api);

        PackageOperationResult result = await module.ExecuteAsync(
            new PackageOperationRequest(PackageOperation.Export), null, CancellationToken.None);

        Assert.Equal(PackageResultCategory.UnsupportedOption, result.Category);
        Assert.Null(api.Request);
    }

    [Fact]
    public async Task Install_requirement_is_evaluated_before_execution_by_the_module_contract()
    {
        var api = new FakeApi(new PackageApiResult(0, "Ok", 0))
        {
            Requirements = new(PackageOperationEffect.ChangesState, PackagePrivilegeRequirement.RequiresElevation)
        };
        var module = new WinGetComModule(api);
        PackageOperationRequirements requirements = await module.EvaluateRequirementsAsync(
            new PackageOperationRequest(PackageOperation.Install, PackageId: "pkg.synthetic.example"), CancellationToken.None);
        Assert.Null(api.Request);
        Assert.Equal(PackagePrivilegeRequirement.RequiresElevation, requirements.PrivilegeRequirement);
        Assert.Equal(PackageOperationEffect.ChangesState, requirements.Effect);
    }

    [Theory]
    [InlineData(PackageOperation.Source, "list")]
    [InlineData(PackageOperation.List, null)]
    [InlineData(PackageOperation.Search, null)]
    [InlineData(PackageOperation.Search, "find")]
    [InlineData(PackageOperation.Version, null)]
    public async Task Read_operations_allow_unfiltered_requests_and_preserve_structured_results(
        PackageOperation operation, string? action)
    {
        PackageEngineInformation? information = operation == PackageOperation.Version
            ? new(new Version(3, 2, 1)) : null;
        var api = new FakeApi(new PackageApiResult(0, "Ok", 0,
            Data: information is null ? "[]" : null, EngineInformation: information));
        var module = new WinGetComModule(api);

        PackageOperationResult result = await module.ExecuteAsync(
            new PackageOperationRequest(operation, Action: action), null, CancellationToken.None);

        Assert.Equal(PackageResultCategory.Success, result.Category);
        Assert.Equal(operation, api.Request?.Operation);
        Assert.Equal(action, api.Request?.Action);
        Assert.Equal(information, result.EngineInformation);
        Assert.Equal(information is null ? "[]" : null, result.StructuredData?.GetRawText());
    }

    [Fact]
    public async Task Status_table_covers_each_member_of_the_pinned_projection()
    {
        await AssertStatuses<Microsoft.Management.Deployment.ConnectResultStatus>(PackageApiStatusDomain.ConnectResult);
        await AssertStatuses<Microsoft.Management.Deployment.FindPackagesResultStatus>(PackageApiStatusDomain.FindPackagesResult);
        await AssertStatuses<Microsoft.Management.Deployment.InstallResultStatus>(PackageApiStatusDomain.InstallResult);
        await AssertStatuses<Microsoft.Management.Deployment.UninstallResultStatus>(PackageApiStatusDomain.UninstallResult);
        await AssertStatuses<Microsoft.Management.Deployment.RepairResultStatus>(PackageApiStatusDomain.RepairResult);
        await AssertStatuses<Microsoft.Management.Deployment.DownloadResultStatus>(PackageApiStatusDomain.DownloadResult);
        await AssertStatuses<Microsoft.Management.Deployment.CheckInstalledStatusResultStatus>(PackageApiStatusDomain.CheckInstalledStatusResult);
        await AssertStatuses<Microsoft.Management.Deployment.RefreshPackageCatalogStatus>(PackageApiStatusDomain.RefreshPackageCatalog);
        await AssertStatuses<Microsoft.Management.Deployment.AddPackageCatalogStatus>(PackageApiStatusDomain.AddPackageCatalog);
        await AssertStatuses<Microsoft.Management.Deployment.RemovePackageCatalogStatus>(PackageApiStatusDomain.RemovePackageCatalog);
        await AssertStatuses<Microsoft.Management.Deployment.EditPackageCatalogStatus>(PackageApiStatusDomain.EditPackageCatalog);
    }

    private static async Task AssertStatuses<T>(PackageApiStatusDomain domain) where T : struct, Enum
    {
        foreach (T status in Enum.GetValues<T>())
        {
            var api = new FakeApi(new PackageApiResult(Convert.ToInt32(status), status.ToString(), 0, StatusDomain: domain));
            var module = new WinGetComModule(api);
            PackageOperationResult result = await module.ExecuteAsync(
                new(PackageOperation.Search), null, CancellationToken.None);
            Assert.True(result.Category != PackageResultCategory.Unknown, $"Missing classification for {domain}.{status}");
        }
    }

    [Theory]
    [InlineData(PackageOperation.Install, PackageApiStatusDomain.InstallResult)]
    [InlineData(PackageOperation.Upgrade, PackageApiStatusDomain.InstallResult)]
    [InlineData(PackageOperation.Uninstall, PackageApiStatusDomain.UninstallResult)]
    [InlineData(PackageOperation.Repair, PackageApiStatusDomain.RepairResult)]
    [InlineData(PackageOperation.Download, PackageApiStatusDomain.DownloadResult)]
    public async Task Declared_mutation_forwards_request_and_preserves_engine_result(
        PackageOperation operation, PackageApiStatusDomain domain)
    {
        string packageId = Guid.NewGuid().ToString();
        var api = new FakeApi(new PackageApiResult(0, "Ok", 0, RebootRequired: false, InstallerErrorCode: 10,
            StatusDomain: domain, OperationStarted: PackageOperationStarted.Yes));
        var module = new WinGetComModule(api);

        PackageOperationResult result = await module.ExecuteAsync(
            new(operation, PackageId: packageId), null, CancellationToken.None);

        Assert.Equal(operation, api.Request?.Operation);
        Assert.Equal(packageId, api.Request?.PackageId);
        Assert.Equal(PackageResultCategory.Success, result.Category);
        Assert.Equal(PackageOperationStarted.Yes, result.OperationStarted);
        Assert.Equal(new RawResultCode(RawResultDomain.InstallerExitCode, 10), result.InstallerRawCode);
    }

    [Theory]
    [InlineData(PackageOperation.Settings, "read", PackageApiStatusDomain.FindPackagesResult)]
    [InlineData(PackageOperation.Show, "install-progress", PackageApiStatusDomain.InstallResult)]
    [InlineData(PackageOperation.Show, "uninstall-progress", PackageApiStatusDomain.UninstallResult)]
    [InlineData(PackageOperation.Show, "download-progress", PackageApiStatusDomain.DownloadResult)]
    [InlineData(PackageOperation.Show, "installer", PackageApiStatusDomain.FindPackagesResult)]
    [InlineData(PackageOperation.Show, "installed-status", PackageApiStatusDomain.CheckInstalledStatusResult)]
    [InlineData(PackageOperation.Show, "installed-status-sync", PackageApiStatusDomain.CheckInstalledStatusResult)]
    public async Task Inspection_actions_preserve_structured_results(PackageOperation operation, string action, PackageApiStatusDomain domain)
    {
        string id = Guid.NewGuid().ToString();
        var api = new FakeApi(new PackageApiResult(0, "Ok", 0, Data: "{}", StatusDomain: domain));
        var module = new WinGetComModule(api);
        PackageOperationResult result = await module.ExecuteAsync(
            new(operation, PackageId: id, Action: action), null, CancellationToken.None);

        Assert.Equal(action, api.Request?.Action);
        Assert.Equal(id, api.Request?.PackageId);
        Assert.Equal("{}", result.StructuredData?.GetRawText());
        Assert.Equal(PackageResultCategory.Success, result.Category);
    }

    [Theory]
    [InlineData("add", PackageApiStatusDomain.AddPackageCatalog)]
    [InlineData("remove", PackageApiStatusDomain.RemovePackageCatalog)]
    [InlineData("edit", PackageApiStatusDomain.EditPackageCatalog)]
    [InlineData("update", PackageApiStatusDomain.RefreshPackageCatalog)]
    public async Task Catalog_changes_are_declared_as_mutations(string action, PackageApiStatusDomain domain)
    {
        var api = new FakeApi(new PackageApiResult(0, "Ok", 0, StatusDomain: domain));
        var module = new WinGetComModule(api);
        var request = new PackageOperationRequest(PackageOperation.Source, Source: Guid.NewGuid().ToString(),
            Action: action, Options: action == "add" ? [new("uri", $"https://{Guid.NewGuid():N}.invalid")] : null);

        PackageOperationRequirements requirements = await module.EvaluateRequirementsAsync(request, CancellationToken.None);
        PackageOperationResult result = await module.ExecuteAsync(request, null, CancellationToken.None);

        Assert.Equal(PackageOperationEffect.ChangesState, requirements.Effect);
        Assert.Equal(PackageResultCategory.Success, result.Category);
        Assert.Equal(request.Source, api.Request?.Source);
        Assert.Equal(action, api.Request?.Action);
    }

    [Theory]
    [InlineData("open", PackageOperationEffect.ReadOnly)]
    [InlineData("history", PackageOperationEffect.ReadOnly)]
    [InlineData("details", PackageOperationEffect.ReadOnly)]
    [InlineData("test", PackageOperationEffect.ReadOnly)]
    [InlineData("apply", PackageOperationEffect.ChangesState)]
    [InlineData("validate", PackageOperationEffect.ReadOnly)]
    [InlineData("discover", PackageOperationEffect.ChangesState)]
    [InlineData("conflicts", PackageOperationEffect.ReadOnly)]
    [InlineData("units", PackageOperationEffect.ReadOnly)]
    [InlineData("unit-details", PackageOperationEffect.ChangesState)]
    [InlineData("unit-settings", PackageOperationEffect.ReadOnly)]
    [InlineData("all-unit-settings", PackageOperationEffect.ReadOnly)]
    [InlineData("apply-unit", PackageOperationEffect.ChangesState)]
    [InlineData("test-unit", PackageOperationEffect.ReadOnly)]
    [InlineData("serialize-set", PackageOperationEffect.ReadOnly)]
    [InlineData("copy-unit", PackageOperationEffect.ReadOnly)]
    [InlineData("unit-environments", PackageOperationEffect.ReadOnly)]
    [InlineData("remove-history", PackageOperationEffect.ChangesState)]
    [InlineData("create-set", PackageOperationEffect.ReadOnly)]
    [InlineData("create-unit", PackageOperationEffect.ReadOnly)]
    [InlineData("create-processor", PackageOperationEffect.ReadOnly)]
    [InlineData("create-factory", PackageOperationEffect.ReadOnly)]
    [InlineData("ensure-available", PackageOperationEffect.ChangesState)]
    [InlineData("create-parameter", PackageOperationEffect.ReadOnly)]
    [InlineData("create-discovery-options", PackageOperationEffect.ReadOnly)]
    [InlineData("provider-set", PackageOperationEffect.ReadOnly)]
    [InlineData("provider-unit", PackageOperationEffect.ChangesState)]
    [InlineData("provider-unit-details", PackageOperationEffect.ReadOnly)]
    [InlineData("provider-apply", PackageOperationEffect.ChangesState)]
    [InlineData("provider-test", PackageOperationEffect.ChangesState)]
    [InlineData("provider-get", PackageOperationEffect.ChangesState)]
    [InlineData("provider-get-all", PackageOperationEffect.ChangesState)]
    [InlineData("provider-get-units", PackageOperationEffect.ChangesState)]
    [InlineData("provider-discover", PackageOperationEffect.ChangesState)]
    [InlineData("provider-apply-group", PackageOperationEffect.ChangesState)]
    [InlineData("provider-test-group", PackageOperationEffect.ChangesState)]
    public async Task Configuration_actions_forward_inputs_and_declared_effect(string action, PackageOperationEffect effect)
    {
        var api = new FakeApi(new PackageApiResult(0, "Ok", 0, Data: "[]"));
        var module = new WinGetComModule(api);
        var descriptor = module.Descriptor.Operations.Single(item => item.Operation == PackageOperation.Configure);
        var options = descriptor.Actions!.Single(item => item.Name == action).RequiredOptions
            .Select(name => new PackageOption(name, Path.GetRandomFileName())).ToArray();
        var request = new PackageOperationRequest(PackageOperation.Configure, Options: options, Action: action);

        PackageOperationRequirements requirements = await module.EvaluateRequirementsAsync(request, CancellationToken.None);
        PackageOperationResult result = await module.ExecuteAsync(request, null, CancellationToken.None);

        Assert.Equal(effect, requirements.Effect);
        Assert.Equal(action, api.Request?.Action);
        Assert.Equal(options, api.Request?.Options);
        Assert.Equal(PackageResultCategory.Success, result.Category);
        Assert.Equal("[]", result.StructuredData?.GetRawText());
    }

    [Theory]
    [InlineData(Microsoft.Management.Configuration.ConfigurationTestResult.Unknown, PackageResultCategory.Unknown)]
    [InlineData(Microsoft.Management.Configuration.ConfigurationTestResult.Positive, PackageResultCategory.Success)]
    [InlineData(Microsoft.Management.Configuration.ConfigurationTestResult.Negative, PackageResultCategory.NothingApplicable)]
    [InlineData(Microsoft.Management.Configuration.ConfigurationTestResult.Failed, PackageResultCategory.InternalFailure)]
    [InlineData(Microsoft.Management.Configuration.ConfigurationTestResult.NotRun, PackageResultCategory.NothingApplicable)]
    public async Task Configuration_test_classifies_the_official_result(
        Microsoft.Management.Configuration.ConfigurationTestResult status, PackageResultCategory category)
    {
        var module = new WinGetComModule(new FakeApi(new PackageApiResult((int)status, status.ToString(), 0,
            StatusDomain: PackageApiStatusDomain.ConfigurationTestResult)));
        PackageOperationResult result = await module.ExecuteAsync(new(PackageOperation.Configure, Action: "test",
            Options: [new("file", Path.GetRandomFileName()), new("handler", Guid.NewGuid().ToString())]),
            null, CancellationToken.None);
        Assert.Equal(category, result.Category);
        Assert.Equal(status.ToString(), result.RawCode?.Symbol);
    }

    [Theory]
    [InlineData(PackageOperation.Install, null, "authentication-mode", typeof(Microsoft.Management.Deployment.AuthenticationMode))]
    [InlineData(PackageOperation.Install, null, "scope", typeof(Microsoft.Management.Deployment.PackageInstallScope))]
    [InlineData(PackageOperation.Install, null, "install-mode", typeof(Microsoft.Management.Deployment.PackageInstallMode))]
    [InlineData(PackageOperation.Install, null, "installer-type", typeof(Microsoft.Management.Deployment.PackageInstallerType))]
    [InlineData(PackageOperation.Uninstall, null, "scope", typeof(Microsoft.Management.Deployment.PackageUninstallScope))]
    [InlineData(PackageOperation.Uninstall, null, "uninstall-mode", typeof(Microsoft.Management.Deployment.PackageUninstallMode))]
    [InlineData(PackageOperation.Repair, null, "scope", typeof(Microsoft.Management.Deployment.PackageRepairScope))]
    [InlineData(PackageOperation.Repair, null, "repair-mode", typeof(Microsoft.Management.Deployment.PackageRepairMode))]
    [InlineData(PackageOperation.Download, null, "platform", typeof(Microsoft.Management.Deployment.WindowsPlatform))]
    [InlineData(PackageOperation.Source, "add", "trust-level", typeof(Microsoft.Management.Deployment.PackageCatalogTrustLevel))]
    [InlineData(PackageOperation.Show, "installed-status", "check-type", typeof(Microsoft.Management.Deployment.InstalledStatusType))]
    [InlineData(PackageOperation.Configure, "discover", "unit-detail-flags", typeof(Microsoft.Management.Configuration.ConfigurationUnitDetailFlags))]
    [InlineData(PackageOperation.Search, "composite", "composite-search-behavior", typeof(Microsoft.Management.Deployment.CompositeSearchBehavior))]
    [InlineData(PackageOperation.Search, "composite", "installed-scope", typeof(Microsoft.Management.Deployment.PackageInstallScope))]
    [InlineData(PackageOperation.Source, "predefined", "catalog", typeof(Microsoft.Management.Deployment.PredefinedPackageCatalog))]
    [InlineData(PackageOperation.Source, "local", "catalog", typeof(Microsoft.Management.Deployment.LocalPackageCatalog))]
    [InlineData(PackageOperation.Show, "metadata", "metadata-field", typeof(Microsoft.Management.Deployment.PackageVersionMetadataField))]
    [InlineData(PackageOperation.Configure, "apply", "apply-flags", typeof(Microsoft.Management.Configuration.ApplyConfigurationSetFlags))]
    [InlineData(PackageOperation.Configure, "test", "diagnostic-level", typeof(Microsoft.Management.Configuration.DiagnosticLevel))]
    [InlineData(PackageOperation.Configure, "copy-unit", "intent", typeof(Microsoft.Management.Configuration.ConfigurationUnitIntent))]
    [InlineData(PackageOperation.Configure, "copy-unit", "security-context", typeof(Microsoft.Management.Configuration.SecurityContext))]
    public void Mapped_input_enums_list_all_projected_values(PackageOperation operation, string? action, string option, Type inputEnum)
    {
        var module = new WinGetComModule(new FakeApi(new PackageApiResult(0, "Ok", 0)));
        var descriptor = Assert.Single(module.Descriptor.Operations, item => item.Operation == operation);
        var options = action is null ? descriptor.Options
            : Assert.Single(descriptor.Actions!, item => item.Name == action).Options;
        var found = Assert.Single(options, item => item.Name == option);
        Assert.Equal(Enum.GetNames(inputEnum).Order(), found.AllowedValues!.Order());
    }

    [Theory]
    [InlineData(PackageApiStatusDomain.AddPackageCatalog, true)]
    [InlineData(PackageApiStatusDomain.RemovePackageCatalog, true)]
    [InlineData(PackageApiStatusDomain.EditPackageCatalog, true)]
    [InlineData(PackageApiStatusDomain.InstallResult, false)]
    public async Task Catalog_privilege_hresult_only_proves_start_for_documented_domains(PackageApiStatusDomain domain, bool preflight)
    {
        const int admin = unchecked((int)0x8A150019);
        var module = new WinGetComModule(new FakeApi(new PackageApiResult(0, "InternalError", admin, StatusDomain: domain)));
        PackageOperationResult result = await module.ExecuteAsync(new(PackageOperation.Search), null, CancellationToken.None);

        Assert.Equal(preflight ? PackageResultCategory.PrivilegeInsufficient : PackageResultCategory.InternalFailure, result.Category);
        Assert.Equal(preflight ? PackageOperationStarted.No : PackageOperationStarted.Unknown, result.OperationStarted);
        Assert.Equal(unchecked((uint)admin), result.ExtendedRawCode?.Value);
    }

    [Theory]
    [InlineData(PackageOperation.Install, "version", 1u)]
    [InlineData(PackageOperation.Install, "version-catalog-id", 1u)]
    [InlineData(PackageOperation.Install, "version-channel", 1u)]
    [InlineData(PackageOperation.Install, "authentication-mode", 12u)]
    [InlineData(PackageOperation.Install, "authentication-account", 12u)]
    [InlineData(PackageOperation.Download, "version", 7u)]
    [InlineData(PackageOperation.Download, "authentication-mode", 12u)]
    [InlineData(PackageOperation.Download, "target-os-version", 13u)]
    [InlineData(PackageOperation.Repair, "version", 11u)]
    [InlineData(PackageOperation.Repair, "authentication-account", 12u)]
    [InlineData(PackageOperation.Uninstall, "version", 4u)]
    [InlineData(PackageOperation.Uninstall, "scope", 5u)]
    public async Task Projection_options_carry_contract_revision_and_request_value(PackageOperation operation, string option, uint revision)
    {
        var api = new FakeApi(new PackageApiResult(0, "Ok", 0));
        var module = new WinGetComModule(api);
        var descriptor = Assert.Single(module.Descriptor.Operations, item => item.Operation == operation);
        var optionDescriptor = Assert.Single(descriptor.Options, item => item.Name == option);
        Assert.Equal(revision, optionDescriptor.NativeContractVersion);
        if (option is "authentication-mode" or "authentication-account")
            Assert.Equal(10u, optionDescriptor.NativeDeclaringContractVersion);

        var supplied = new PackageOption(option, Guid.NewGuid().ToString());
        var result = await module.ExecuteAsync(new(operation, PackageId: Guid.NewGuid().ToString(),
            Options: [supplied]), null, CancellationToken.None);

        Assert.Equal(PackageResultCategory.Success, result.Category);
        Assert.Equal(supplied, Assert.Single(api.Request!.Options!));
    }

    [Theory]
    [InlineData("by-name", 1u)]
    [InlineData("connect", 1u)]
    [InlineData("connect-async", 1u)]
    [InlineData("add", 12u)]
    [InlineData("remove", 12u)]
    [InlineData("edit", 28u)]
    public async Task Catalog_name_property_is_versioned_and_forwarded(string action, uint revision)
    {
        var api = new FakeApi(new PackageApiResult(0, "Ok", 0));
        var module = new WinGetComModule(api);
        var descriptor = Assert.Single(module.Descriptor.Operations, item => item.Operation == PackageOperation.Source);
        var selectedAction = Assert.Single(descriptor.Actions!, item => item.Name == action);
        Assert.Equal(revision, Assert.Single(selectedAction.Options, option => option.Name == "name").NativeContractVersion);

        string name = Guid.NewGuid().ToString();
        var options = new List<PackageOption> { new("name", name) };
        if (action == "add") options.Add(new("uri", $"https://{Guid.NewGuid():N}.invalid"));
        var result = await module.ExecuteAsync(new(PackageOperation.Source, Action: action, Options: options),
            null, CancellationToken.None);

        Assert.Equal(PackageResultCategory.Success, result.Category);
        Assert.Equal(name, api.Request?.Source);
    }

    [Theory]
    [InlineData("selectors", PackageRequestField.Selectors)]
    [InlineData("filters", PackageRequestField.Filters)]
    [InlineData("result-limit", PackageRequestField.ResultLimit)]
    public async Task Search_options_describe_typed_request_fields(string option, PackageRequestField field)
    {
        var api = new FakeApi(new PackageApiResult(0, "Ok", 0));
        var module = new WinGetComModule(api);
        var descriptor = Assert.Single(module.Descriptor.Operations, item => item.Operation == PackageOperation.Search);
        var input = Assert.Single(descriptor.Options, item => item.Name == option);
        Assert.Equal(field, input.RequestField);
        Assert.Equal(1u, input.NativeContractVersion);

        var criterion = new PackageMatchCriterion(PackageSearchField.Id, PackageMatchMode.Exact, Guid.NewGuid().ToString());
        var request = new PackageOperationRequest(PackageOperation.Search,
            Selectors: field == PackageRequestField.Selectors ? [criterion] : null,
            Filters: field == PackageRequestField.Filters ? [criterion] : null,
            ResultLimit: field == PackageRequestField.ResultLimit ? 1u : null);
        var result = await module.ExecuteAsync(request, null, CancellationToken.None);

        Assert.Equal(PackageResultCategory.Success, result.Category);
        Assert.Same(request.Selectors, api.Request?.Selectors);
        Assert.Same(request.Filters, api.Request?.Filters);
        Assert.Equal(request.ResultLimit, api.Request?.ResultLimit);
    }

    [Theory]
    [InlineData("field", typeof(Microsoft.Management.Deployment.PackageMatchField))]
    [InlineData("match", typeof(Microsoft.Management.Deployment.PackageFieldMatchOption))]
    [InlineData("value", null)]
    public void Search_filter_members_are_described_for_selectors_and_filters(string name, Type? nativeEnum)
    {
        var module = new WinGetComModule(new FakeApi(new PackageApiResult(0, "Ok", 0)));
        var search = Assert.Single(module.Descriptor.Operations, item => item.Operation == PackageOperation.Search);

        foreach (var option in search.Options.Where(item => item.RequestField is PackageRequestField.Filters or PackageRequestField.Selectors))
        {
            var member = Assert.Single(option.Members!, item => item.Name == name);
            Assert.Equal(1u, member.NativeContractVersion);
            if (nativeEnum is null)
                Assert.Null(member.AllowedValues);
            else
                Assert.Equal(Enum.GetNames(nativeEnum).Order(), member.AllowedValues!.Order());
        }
        Assert.Equal(2, search.Options.Count(item => item.Members is not null));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task Composite_search_forwards_each_catalog_name(int count)
    {
        var api = new FakeApi(new PackageApiResult(0, "Ok", 0));
        var module = new WinGetComModule(api);
        var options = Enumerable.Range(0, count).Select(_ => new PackageOption("catalog", Guid.NewGuid().ToString())).ToArray();

        var result = await module.ExecuteAsync(new(PackageOperation.Search, Action: "composite", Options: options),
            null, CancellationToken.None);

        Assert.Equal(PackageResultCategory.Success, result.Category);
        Assert.Equal(options, api.Request?.Options);
    }

    [Theory]
    [InlineData("version-info", "version")]
    [InlineData("compare-version", "compare-to")]
    [InlineData("metadata", "metadata-field")]
    [InlineData("catalog-metadata", "preferred-locale")]
    [InlineData("has-installer", "scope")]
    public async Task Version_inspection_actions_forward_their_native_arguments(string action, string option)
    {
        var api = new FakeApi(new PackageApiResult(0, "Ok", 0));
        var module = new WinGetComModule(api);
        var value = new PackageOption(option, Guid.NewGuid().ToString());

        var result = await module.ExecuteAsync(new(PackageOperation.Show, PackageId: Guid.NewGuid().ToString(),
            Action: action, Options: [value]), null, CancellationToken.None);

        Assert.Equal(PackageResultCategory.Success, result.Category);
        Assert.Equal(action, api.Request?.Action);
        Assert.Equal(value, Assert.Single(api.Request!.Options!));
    }

    [Theory]
    [InlineData("caller-identifier", 4u)]
    [InlineData("state-identifier", 4u)]
    [InlineData("user-settings", 4u)]
    [InlineData("can-unload", 28u)]
    [InlineData("monitor-termination", 28u)]
    public async Task Settings_method_arguments_are_versioned_and_forwarded(string option, uint revision)
    {
        var api = new FakeApi(new PackageApiResult(0, "Ok", 0));
        var module = new WinGetComModule(api);
        var settings = Assert.Single(module.Descriptor.Operations, item => item.Operation == PackageOperation.Settings);
        var action = Assert.Single(settings.Actions!, item => item.Name == "set");
        Assert.Equal(revision, Assert.Single(action.Options, item => item.Name == option).NativeContractVersion);

        var value = new PackageOption(option, Guid.NewGuid().ToString());
        var result = await module.ExecuteAsync(new(PackageOperation.Settings, Action: "set", Options: [value]),
            null, CancellationToken.None);
        Assert.Equal(PackageResultCategory.Success, result.Category);
        Assert.Equal(value, Assert.Single(api.Request!.Options!));
    }

    private sealed class FakeApi(PackageApiResult result) : IPackageApiPort
    {
        public PackageApiRequest? Request { get; private set; }
        public PackageOperationRequirements Requirements { get; set; } = new(PackageOperationEffect.Unknown,
            PackagePrivilegeRequirement.Unknown);
        public ValueTask<PackageOperationRequirements> EvaluateRequirementsAsync(PackageApiRequest request,
            CancellationToken cancellationToken) => ValueTask.FromResult(Requirements);
        public ValueTask<PackageApiResult> InvokeAsync(PackageApiRequest request,
            IProgress<PackageProgress>? progress, CancellationToken cancellationToken)
        {
            Request = request;
            return ValueTask.FromResult(result);
        }
    }

    private static PackageResultCategory Expected(string status) => status switch
    {
        "Ok" => PackageResultCategory.Success,
        "BlockedByPolicy" => PackageResultCategory.PolicyBlocked,
        "CatalogError" => PackageResultCategory.CatalogOrSourceFailure,
        "InternalError" => PackageResultCategory.InternalFailure,
        "InvalidOptions" => PackageResultCategory.InvalidRequest,
        "AuthenticationError" => PackageResultCategory.AuthenticationRequired,
        "AccessDenied" => PackageResultCategory.PrivilegeInsufficient,
        "SourceAgreementsNotAccepted" or "PackageAgreementsNotAccepted" => PackageResultCategory.AgreementRequired,
        "DownloadError" => PackageResultCategory.DownloadFailure,
        "InstallError" => PackageResultCategory.InstallerFailure,
        "ManifestError" => PackageResultCategory.ManifestFailure,
        "NoApplicableInstallers" => PackageResultCategory.NoApplicableInstaller,
        "NoApplicableUpgrade" => PackageResultCategory.NoApplicableUpgrade,
        _ => PackageResultCategory.Unknown
    };

    private static PackageOperationStarted StartedForInstall(string status) => status switch
    {
        "Ok" => PackageOperationStarted.Yes,
        "BlockedByPolicy" or "CatalogError" or "InvalidOptions" or "DownloadError" or "ManifestError"
            or "NoApplicableInstallers" or "NoApplicableUpgrade" or "PackageAgreementsNotAccepted"
            => PackageOperationStarted.No,
        _ => PackageOperationStarted.Unknown
    };

    private static PackageOperationRequest Request(PackageOperation operation) =>
        operation == PackageOperation.Install
            ? new PackageOperationRequest(operation, PackageId: "pkg.synthetic.example")
            : new PackageOperationRequest(operation, Query: "query.synthetic");
}
