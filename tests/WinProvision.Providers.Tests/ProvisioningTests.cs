using System.Xml.Linq;
using Microsoft.Win32;
using WinProvision.Contracts.Download;
using WinProvision.Contracts.Execution;
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Packages;
using WinProvision.Core.Process;
using WinProvision.Core.Storage;
using WinProvision.Providers.Provisioning.AppxCleanup;
using WinProvision.Providers.Provisioning.Office;
using WinProvision.Providers.Provisioning.Orchestrator;
using WinProvision.Providers.Provisioning.SystemTweaks;
using Xunit;

namespace WinProvision.Providers.Tests;

public sealed class ProvisioningTests
{
    private const string MachineSubKey = @"SOFTWARE\Policies\Microsoft\Windows\DataCollection";
    private const string UserSubKey = @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager";
    private const string Sha = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

    // ---------- SystemTweaks ----------

    [Fact]
    public void SystemTweakAppliesOnceThenSkipsWhenAlreadyApplied()
    {
        var registry = new ProvisioningFakeRegistry();
        var engine = new SystemTweakEngine(registry);

        var first = engine.Apply(Tweak(TweakScope.Machine, 1));
        var second = engine.Apply(Tweak(TweakScope.Machine, 1));

        Assert.Equal(TweakAction.Applied, first.Value!.Action);
        Assert.Equal(TweakAction.AlreadyApplied, second.Value!.Action);
        Assert.Single(registry.Writes);
    }

    [Theory]
    [InlineData(TweakScope.Machine, "LocalMachine")]
    [InlineData(TweakScope.User, "CurrentUser")]
    public void SystemTweakScopeSelectsHive(TweakScope scope, string expectedHive)
    {
        var registry = new ProvisioningFakeRegistry();

        new SystemTweakEngine(registry).Apply(Tweak(scope, 1));

        Assert.StartsWith(expectedHive + "|", Assert.Single(registry.Writes));
    }

    [Fact]
    public void SystemTweakRevertDeletesValueThatDidNotExistBefore()
    {
        var registry = new ProvisioningFakeRegistry();
        var engine = new SystemTweakEngine(registry);
        var tweak = Tweak(TweakScope.Machine, 1);

        var applied = engine.Apply(tweak);
        var reverted = engine.Revert(tweak, applied.Value!);

        Assert.Equal(TweakAction.Reverted, reverted.Value!.Action);
        Assert.Null(registry.GetString(RegistryHive.LocalMachine, tweak.SubKey, tweak.ValueName));
    }

    [Fact]
    public void SystemTweakRevertRestoresPreviousValue()
    {
        var registry = new ProvisioningFakeRegistry();
        registry.SetDWord(RegistryHive.LocalMachine, MachineSubKey, "AllowTelemetry", 5);
        var engine = new SystemTweakEngine(registry);
        var tweak = Tweak(TweakScope.Machine, 1);

        var applied = engine.Apply(tweak);
        engine.Revert(tweak, applied.Value!);

        Assert.Equal("5", registry.GetString(RegistryHive.LocalMachine, tweak.SubKey, tweak.ValueName));
    }

    [Theory]
    [InlineData(@"\Absolute\Path")]
    [InlineData(@"..\Escape")]
    [InlineData(@"C:\Windows")]
    [InlineData("")]
    public void SystemTweakRejectsUnsafeSubKeysWithoutWriting(string subKey)
    {
        var registry = new ProvisioningFakeRegistry();

        var result = new SystemTweakEngine(registry).Apply(new RegistryDWordTweak("t", TweakScope.Machine, subKey, "V", 1));

        Assert.Equal(OperationErrorCode.InvalidArgument, result.ErrorCode);
        Assert.Empty(registry.Writes);
    }

    // ---------- AppxCleanup ----------

    [Fact]
    public async Task AppxAllowlistProtectsSystemPackagesEvenWhenRequested()
    {
        var runner = new FakeProcessRunner(_ => new ProcessRunResult(0, "", "", false));
        var service = new AppxCleanupService(runner);

        var result = await service.RemoveAsync(AppxRemovalScope.Provisioned,
            ["Microsoft.WindowsStore_8wekyb3d8bbwe", "Microsoft.BingWeather_8wekyb3d8bbwe", "Microsoft.VCLibs.140.00_8wekyb3d8bbwe"]);

        Assert.Equal(["Microsoft.BingWeather_8wekyb3d8bbwe"], result.Value!.Removed);
        Assert.Equal(2, result.Value.Skipped.Count);
        Assert.Single(runner.Calls);
    }

    [Theory]
    [InlineData("Microsoft.WindowsStore_8wekyb3d8bbwe", true)]
    [InlineData("Microsoft.VCLibs.140.00", true)]
    [InlineData("Microsoft.UI.Xaml.2.8_8wekyb3d8bbwe", true)]
    [InlineData("Microsoft.WindowsStoreExtra_1", false)]
    public void AllowlistMatchesOnlyExactFamilyBoundaries(string name, bool expected) =>
        Assert.Equal(expected, AppxAllowlist.IsProtected(name));

    [Fact]
    public async Task AppxInvalidNameNeverReachesTheShell()
    {
        var runner = new FakeProcessRunner(_ => new ProcessRunResult(0, "", "", false));

        var result = await new AppxCleanupService(runner).RemoveAsync(AppxRemovalScope.Provisioned,
            ["Foo'; Remove-Item C:\\ #"]);

        Assert.Empty(runner.Calls);
        Assert.Single(result.Value!.Failed);
    }

    [Fact]
    public async Task AppxBuildsScopeSpecificCommand()
    {
        var runner = new FakeProcessRunner(_ => new ProcessRunResult(0, "", "", false));
        var service = new AppxCleanupService(runner);

        await service.RemoveAsync(AppxRemovalScope.Provisioned, ["Contoso.App_1"]);
        await service.RemoveAsync(AppxRemovalScope.CurrentUser, ["Contoso.App_1"]);

        Assert.Contains("Remove-AppxProvisionedPackage -Online -PackageName 'Contoso.App_1'", runner.Calls[0].Arguments[^1]);
        Assert.Contains("Remove-AppxPackage -Package 'Contoso.App_1'", runner.Calls[1].Arguments[^1]);
    }

    // ---------- Office ----------

    [Fact]
    public void OfficeConfigurationXmlIsSilentAndCarriesThePlan()
    {
        var built = OfficeConfigurationBuilder.Build(new OfficeDeploymentPlan("O365ProPlusRetail", ["pt-br"], ["Teams"]));

        var doc = XDocument.Parse(built.Value!);
        Assert.Equal("O365ProPlusRetail", doc.Descendants("Product").Single().Attribute("ID")!.Value);
        Assert.Equal("pt-br", doc.Descendants("Language").Single().Attribute("ID")!.Value);
        Assert.Equal("Teams", doc.Descendants("ExcludeApp").Single().Attribute("ID")!.Value);
        Assert.Equal("None", doc.Descendants("Display").Single().Attribute("Level")!.Value);
    }

    [Fact]
    public void OfficeConfigurationXmlCarriesArchitectureRemoveMsiUpdatesAndCanonicalNames()
    {
        var plan = new OfficeDeploymentPlan(
            "ProPlus2024Volume", ["pt-br", "matchos"], ["onedrive"], "PerpetualVL2024", "32", RemoveMsi: true, UpdatesEnabled: false);

        var doc = XDocument.Parse(OfficeConfigurationBuilder.Build(plan, @"D:\cache").Value!);

        var add = doc.Descendants("Add").Single();
        Assert.Equal("32", add.Attribute("OfficeClientEdition")!.Value);
        Assert.Equal(@"D:\cache", add.Attribute("SourcePath")!.Value);
        Assert.Equal(["pt-br", "MatchOS"], doc.Descendants("Language").Select(e => e.Attribute("ID")!.Value));
        Assert.Equal("OneDrive", doc.Descendants("ExcludeApp").Single().Attribute("ID")!.Value);
        Assert.Single(doc.Descendants("RemoveMSI"));
        Assert.Equal("FALSE", doc.Descendants("Updates").Single().Attribute("Enabled")!.Value);
    }

    [Fact]
    public void OfficeRejectsUnknownArchitecture()
    {
        var built = OfficeConfigurationBuilder.Build(new OfficeDeploymentPlan("O365ProPlusRetail", ["pt-br"], [], Architecture: "86"));

        Assert.Equal(OperationErrorCode.InvalidArgument, built.ErrorCode);
    }

    [Fact]
    public async Task OfficeDownloadRunsSetupDownloadIntoTheRequestedFolder()
    {
        var root = NewTempRoot();
        try
        {
            var work = Path.Combine(root, "work");
            var cache = Path.Combine(root, "cache");
            string? configXml = null;
            var runner = new FakeProcessRunner(o =>
            {
                if (o.FileName.EndsWith("setup.exe", StringComparison.OrdinalIgnoreCase))
                    configXml = File.ReadAllText(o.Arguments[1]);
                return new ProcessRunResult(0, "", "", false);
            });
            var installer = new OfficeInstaller(new ProvisioningFakeDownloads(), runner, work);

            var result = await installer.DownloadAsync(
                new OfficeDeploymentToolSource(new Uri("https://example.invalid/odt.exe"), Sha),
                new OfficeDeploymentPlan("O365ProPlusRetail", ["pt-br"], []),
                cache);

            Assert.True(result.IsSuccess);
            Assert.Equal("/download", runner.Calls[1].Arguments[0]);
            Assert.Equal(cache, XDocument.Parse(configXml!).Descendants("Add").Single().Attribute("SourcePath")!.Value);
            Assert.True(Directory.Exists(cache));
            Assert.Empty(Directory.GetFileSystemEntries(work));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task OfficeDownloadRejectsRelativeFolder()
    {
        var installer = new OfficeInstaller(
            new ProvisioningFakeDownloads(), new FakeProcessRunner(_ => new ProcessRunResult(0, "", "", false)), Path.GetTempPath());

        var result = await installer.DownloadAsync(
            new OfficeDeploymentToolSource(new Uri("https://example.invalid/odt.exe"), Sha),
            new OfficeDeploymentPlan("O365ProPlusRetail", ["pt-br"], []),
            "cache");

        Assert.Equal(OperationErrorCode.InvalidArgument, result.ErrorCode);
    }

    [Fact]
    public void OfficeRejectsInjectedMarkupInProductId()
    {
        var built = OfficeConfigurationBuilder.Build(new OfficeDeploymentPlan("X\"/><Evil", ["pt-br"], []));

        Assert.Equal(OperationErrorCode.InvalidArgument, built.ErrorCode);
    }

    [Fact]
    public async Task OfficeRequiresHttpsAndSha256BeforeAnyDownload()
    {
        var downloads = new ProvisioningFakeDownloads();
        var installer = new OfficeInstaller(downloads, new FakeProcessRunner(_ => new ProcessRunResult(0, "", "", false)), Path.GetTempPath());
        var plan = new OfficeDeploymentPlan("O365ProPlusRetail", ["pt-br"], []);

        var http = await installer.InstallAsync(new OfficeDeploymentToolSource(new Uri("http://example.invalid/odt.exe"), Sha), plan);
        var noHash = await installer.InstallAsync(new OfficeDeploymentToolSource(new Uri("https://example.invalid/odt.exe"), "abc"), plan);

        Assert.Equal(OperationErrorCode.InvalidArgument, http.ErrorCode);
        Assert.Equal(OperationErrorCode.InvalidArgument, noHash.ErrorCode);
        Assert.Empty(downloads.Requests);
    }

    [Fact]
    public async Task OfficeVerifiedDownloadThenExtractThenConfigureLeavesNothingOnDisk()
    {
        var root = NewTempRoot();
        try
        {
            var downloads = new ProvisioningFakeDownloads();
            var configExistedDuringSetup = false;
            string? configXml = null;
            var runner = new FakeProcessRunner(o =>
            {
                if (o.FileName.EndsWith("setup.exe", StringComparison.OrdinalIgnoreCase))
                {
                    configExistedDuringSetup = File.Exists(o.Arguments[1]);
                    configXml = File.ReadAllText(o.Arguments[1]);
                }
                return new ProcessRunResult(0, "", "", false);
            });
            var installer = new OfficeInstaller(downloads, runner, root);

            var result = await installer.InstallAsync(
                new OfficeDeploymentToolSource(new Uri("https://example.invalid/odt.exe"), Sha),
                new OfficeDeploymentPlan("O365ProPlusRetail", ["pt-br"], []));

            Assert.True(result.IsSuccess);
            Assert.Equal(Sha, downloads.Requests.Single().ExpectedSha256);
            Assert.Equal(2, runner.Calls.Count);
            Assert.StartsWith("/extract:", runner.Calls[0].Arguments[0]);
            Assert.True(configExistedDuringSetup);
            Assert.Contains("O365ProPlusRetail", configXml);
            Assert.Empty(Directory.GetFileSystemEntries(root));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    // ---------- Orchestrator ----------

    [Theory]
    [InlineData("choco", "--ignore-checksums")]
    [InlineData("winget", "/x --IGNORE-SECURITY-HASH")]
    public void ProfileCannotDisableIntegrityChecks(string provider, string arguments)
    {
        var profile = new ProvisioningProfile(1, null, null, null,
            [new ProfilePackage(provider, "git", CustomArguments: arguments)]);

        Assert.Equal(OperationErrorCode.InvalidArgument, ProvisioningProfileCodec.Validate(profile).ErrorCode);
    }

    [Fact]
    public void ProfileParsesCamelCaseAndRoundTrips()
    {
        var json = ProvisioningProfileCodec.Serialize(SampleProfile());

        var parsed = ProvisioningProfileCodec.Parse(json);

        Assert.True(parsed.IsSuccess);
        Assert.Equal(2, parsed.Value!.Tweaks!.Count);
        Assert.Contains("\"schemaVersion\"", json);
        Assert.DoesNotContain("isEmpty", json, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ProfileRejectsMalformedJsonAndUnknownScopes()
    {
        Assert.Equal(OperationErrorCode.InvalidArgument, ProvisioningProfileCodec.Parse("{").ErrorCode);

        var badScope = new ProvisioningProfile(1, [new ProfileTweak("t", "Everyone", MachineSubKey, "V", 1)]);
        Assert.Equal(OperationErrorCode.InvalidArgument, ProvisioningProfileCodec.Validate(badScope).ErrorCode);
    }

    [Fact]
    public async Task SetupCompleteRunsMachineWorkNowAndDefersUserWorkToFirstLogon()
    {
        await WithRig(async rig =>
        {
            const string command = "\"C:\\WinProvision\\winprovision.exe\" apply first-logon.json --phase first-logon";

            var result = await rig.Orchestrator.ApplyAsync(SampleProfile(), ExecutionPhase.SetupComplete, command);

            Assert.True(result.IsSuccess, result.Message);
            Assert.Equal("0", rig.Registry.GetString(RegistryHive.LocalMachine, MachineSubKey, "AllowTelemetry"));
            Assert.Null(rig.Registry.GetString(RegistryHive.CurrentUser, UserSubKey, "SubscribedContent-338389Enabled"));
            Assert.Equal(command, rig.Registry.GetString(RegistryHive.LocalMachine, ProvisioningPaths.RunOnceSubKey, ProvisioningPaths.RunOnceValueName));

            var manifest = File.ReadAllText(rig.PendingPath);
            Assert.Contains("SubscribedContent-338389Enabled", manifest);
            Assert.DoesNotContain("AllowTelemetry", manifest);

            Assert.Single(rig.Runner.Calls); // Provisioned Appx removal runs now as SYSTEM.
            Assert.Contains("Remove-AppxProvisionedPackage", rig.Runner.Calls[0].Arguments[^1]);
        });
    }

    [Fact]
    public async Task SetupCompleteFailsBeforeApplyingAnythingWhenDeferralHasNoCommand()
    {
        await WithRig(async rig =>
        {
            var result = await rig.Orchestrator.ApplyAsync(SampleProfile(), ExecutionPhase.SetupComplete, firstLogonCommand: null);

            Assert.Equal(OperationErrorCode.InvalidArgument, result.ErrorCode);
            Assert.Empty(rig.Registry.Writes);
            Assert.Empty(rig.Runner.Calls);
            Assert.False(File.Exists(rig.PendingPath));
        });
    }

    [Fact]
    public async Task SetupCompleteDefersCurrentUserAppxRemoval()
    {
        await WithRig(async rig =>
        {
            var profile = new ProvisioningProfile(1, null, new ProfileAppxCleanup("CurrentUser", ["Contoso.App_1"]));

            var result = await rig.Orchestrator.ApplyAsync(profile, ExecutionPhase.SetupComplete, "cmd");

            Assert.True(result.IsSuccess);
            Assert.Empty(rig.Runner.Calls);
            Assert.Contains("Contoso.App_1", File.ReadAllText(rig.PendingPath));
        });
    }

    [Fact]
    public async Task FirstLogonRunsUserWorkAndIgnoresMachineWork()
    {
        await WithRig(async rig =>
        {
            var result = await rig.Orchestrator.ApplyAsync(SampleProfile(), ExecutionPhase.FirstLogon);

            Assert.True(result.IsSuccess, result.Message);
            Assert.Equal("0", rig.Registry.GetString(RegistryHive.CurrentUser, UserSubKey, "SubscribedContent-338389Enabled"));
            Assert.Null(rig.Registry.GetString(RegistryHive.LocalMachine, MachineSubKey, "AllowTelemetry"));
            Assert.Empty(rig.Runner.Calls); // Provisioned Appx is machine work: not repeated at first logon.
            Assert.Contains("não aplicável", result.Message);
        });
    }

    [Fact]
    public async Task InteractiveRunsEverythingWithoutDeferring()
    {
        await WithRig(async rig =>
        {
            var result = await rig.Orchestrator.ApplyAsync(SampleProfile(), ExecutionPhase.Interactive);

            Assert.True(result.IsSuccess, result.Message);
            Assert.Equal("0", rig.Registry.GetString(RegistryHive.LocalMachine, MachineSubKey, "AllowTelemetry"));
            Assert.Equal("0", rig.Registry.GetString(RegistryHive.CurrentUser, UserSubKey, "SubscribedContent-338389Enabled"));
            Assert.False(File.Exists(rig.PendingPath));
            Assert.Null(rig.Registry.GetString(RegistryHive.LocalMachine, ProvisioningPaths.RunOnceSubKey, ProvisioningPaths.RunOnceValueName));
        });
    }

    [Fact]
    public async Task FailureIsReportedAndRemainingStepsStillRun()
    {
        await WithRig(async rig =>
        {
            var profile = new ProvisioningProfile(1,
                [
                    new ProfileTweak("bad", "Machine", @"\Absolute", "V", 1),
                    new ProfileTweak("good", "Machine", MachineSubKey, "AllowTelemetry", 0)
                ]);

            var result = await rig.Orchestrator.ApplyAsync(profile, ExecutionPhase.SetupComplete, "cmd", continueOnError: true);

            Assert.False(result.IsSuccess);
            Assert.Equal("0", rig.Registry.GetString(RegistryHive.LocalMachine, MachineSubKey, "AllowTelemetry"));
        });
    }

    [Fact]
    public async Task DefaultStopsAtFirstFailedStepAndSkipsTheRest()
    {
        await WithRig(async rig =>
        {
            var profile = new ProvisioningProfile(1,
                [
                    new ProfileTweak("bad", "Machine", @"\Absolute", "V", 1),
                    new ProfileTweak("good", "Machine", MachineSubKey, "AllowTelemetry", 0)
                ],
                null,
                null,
                [new ProfilePackage("winget", "Contoso.App")]);

            var result = await rig.Orchestrator.ApplyAsync(profile, ExecutionPhase.Interactive);

            Assert.False(result.IsSuccess);
            Assert.Null(rig.Registry.GetString(RegistryHive.LocalMachine, MachineSubKey, "AllowTelemetry"));
            Assert.Empty(rig.Packages.Calls);
        });
    }

    // ---------- Packages (BLOCO-18) ----------

    [Fact]
    public async Task SetupCompleteInstallsMachinePackagesNowAndDefersMsStoreAndUserScope()
    {
        await WithRig(async rig =>
        {
            var profile = new ProvisioningProfile(1, null, null, null,
                [
                    new ProfilePackage("winget", "Git.Git", Scope: "Machine"),
                    new ProfilePackage("choco", "7zip"),
                    new ProfilePackage("winget", "Contoso.UserApp", Scope: "User"),
                    new ProfilePackage("msstore", "9N0DX20HK701")
                ]);

            var result = await rig.Orchestrator.ApplyAsync(profile, ExecutionPhase.SetupComplete, "resume");

            Assert.True(result.IsSuccess, result.Message);
            Assert.Equal(["Git.Git", "7zip"], rig.Packages.Calls.Select(c => c.PackageId));
            var manifest = File.ReadAllText(rig.PendingPath);
            Assert.Contains("Contoso.UserApp", manifest);
            Assert.Contains("9N0DX20HK701", manifest);
            Assert.DoesNotContain("Git.Git", manifest);
        });
    }

    [Fact]
    public async Task FirstLogonInstallsOnlyUserContextPackages()
    {
        await WithRig(async rig =>
        {
            var profile = new ProvisioningProfile(1, null, null, null,
                [
                    new ProfilePackage("winget", "Git.Git", Scope: "Machine"),
                    new ProfilePackage("msstore", "9N0DX20HK701")
                ]);

            var result = await rig.Orchestrator.ApplyAsync(profile, ExecutionPhase.FirstLogon);

            Assert.True(result.IsSuccess, result.Message);
            Assert.Equal(["9N0DX20HK701"], rig.Packages.Calls.Select(c => c.PackageId));
            Assert.Contains("não aplicável", result.Message);
        });
    }

    [Fact]
    public async Task InteractiveInstallsEveryPackageWithoutDeferring()
    {
        await WithRig(async rig =>
        {
            var profile = new ProvisioningProfile(1, null, null, null,
                [
                    new ProfilePackage("winget", "Git.Git", Scope: "Machine"),
                    new ProfilePackage("msstore", "9N0DX20HK701")
                ]);

            var result = await rig.Orchestrator.ApplyAsync(profile, ExecutionPhase.Interactive);

            Assert.True(result.IsSuccess, result.Message);
            Assert.Equal(["Git.Git", "9N0DX20HK701"], rig.Packages.Calls.Select(c => c.PackageId));
            Assert.False(File.Exists(rig.PendingPath));
        });
    }

    [Fact]
    public async Task PackageItemCarriesProviderScopeVersionAndArguments()
    {
        await WithRig(async rig =>
        {
            var profile = new ProvisioningProfile(1, null, null, null,
                [new ProfilePackage("choco", "git", Version: "2.45.0", Scope: "Machine", CustomArguments: "--params=/x")]);

            await rig.Orchestrator.ApplyAsync(profile, ExecutionPhase.SetupComplete, "resume");

            var call = Assert.Single(rig.Packages.Calls);
            Assert.Equal("choco", call.Provider);
            Assert.Equal("2.45.0", call.Version);
            Assert.Equal(PackageScope.Machine, call.Scope);
            Assert.Equal("--params=/x", call.CustomArguments);
        });
    }

    [Fact]
    public async Task PackageFailureStopsTheRestByDefault()
    {
        await WithRig(async rig =>
        {
            rig.Packages.Respond = item => item.PackageId == "bad"
                ? OperationResult.Fail(OperationErrorCode.PackageNotFound, "não encontrado")
                : OperationResult.Ok();
            var profile = new ProvisioningProfile(1, null, null, null,
                [new ProfilePackage("winget", "bad"), new ProfilePackage("winget", "good")]);

            var result = await rig.Orchestrator.ApplyAsync(profile, ExecutionPhase.Interactive);

            Assert.False(result.IsSuccess);
            Assert.Equal(OperationErrorCode.PackageNotFound, result.ErrorCode);
            Assert.Equal(["bad"], rig.Packages.Calls.Select(c => c.PackageId));
        });
    }

    [Fact]
    public async Task ContinueOnErrorInstallsEveryPackageAndReportsTheFailure()
    {
        await WithRig(async rig =>
        {
            rig.Packages.Respond = item => item.PackageId == "bad"
                ? OperationResult.Fail(OperationErrorCode.PackageNotFound, "não encontrado")
                : OperationResult.Ok();
            var profile = new ProvisioningProfile(1, null, null, null,
                [new ProfilePackage("winget", "bad"), new ProfilePackage("winget", "good")]);

            var result = await rig.Orchestrator.ApplyAsync(profile, ExecutionPhase.Interactive, continueOnError: true);

            Assert.False(result.IsSuccess);
            Assert.Equal(["bad", "good"], rig.Packages.Calls.Select(c => c.PackageId));
            Assert.Contains("'bad'", result.Message);
        });
    }

    [Fact]
    public async Task PackagesWithoutInstallerFailBeforeAnythingIsApplied()
    {
        var root = NewTempRoot();
        try
        {
            var registry = new ProvisioningFakeRegistry();
            var runner = new FakeProcessRunner(_ => new ProcessRunResult(0, "", "", false));
            var orchestrator = new ProvisioningOrchestrator(
                new SystemTweakEngine(registry),
                new AppxCleanupService(runner),
                new OfficeInstaller(new ProvisioningFakeDownloads(), runner, root),
                registry,
                new ProvisioningPaths(Path.Combine(root, "first-logon.json")));

            var profile = new ProvisioningProfile(1,
                [new ProfileTweak("good", "Machine", MachineSubKey, "AllowTelemetry", 0)],
                null,
                null,
                [new ProfilePackage("winget", "Git.Git")]);

            var result = await orchestrator.ApplyAsync(profile, ExecutionPhase.Interactive);

            Assert.Equal(OperationErrorCode.ProviderUnavailable, result.ErrorCode);
            Assert.Null(registry.GetString(RegistryHive.LocalMachine, MachineSubKey, "AllowTelemetry"));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void ProfileRoundTripsPackagesAndCountsThemAsContent()
    {
        var profile = new ProvisioningProfile(1, null, null, null,
            [new ProfilePackage("choco", "git", Version: "2.45.0", Scope: "Machine", CustomArguments: "--x")]);

        var parsed = ProvisioningProfileCodec.Parse(ProvisioningProfileCodec.Serialize(profile));

        Assert.True(parsed.IsSuccess, parsed.Message);
        var package = Assert.Single(parsed.Value!.Packages!);
        Assert.Equal("git", package.Id);
        Assert.Equal("--x", package.CustomArguments);
        Assert.False(profile.IsEmpty);
    }

    [Theory]
    [InlineData("apt", "Default", "git")]
    [InlineData("winget", "Everyone", "git")]
    [InlineData("winget", "Machine", "  ")]
    public void ProfileRejectsInvalidPackageEntries(string provider, string scope, string id)
    {
        var profile = new ProvisioningProfile(1, null, null, null, [new ProfilePackage(provider, id, Scope: scope)]);

        Assert.Equal(OperationErrorCode.InvalidArgument, ProvisioningProfileCodec.Validate(profile).ErrorCode);
    }

    [Fact]
    public void ProfileWithoutPackagesStillParsesAsBeforeSchemaOne()
    {
        var parsed = ProvisioningProfileCodec.Parse("{\"schemaVersion\": 1, \"tweaks\": []}");

        Assert.True(parsed.IsSuccess, parsed.Message);
        Assert.Null(parsed.Value!.Packages);
        Assert.True(parsed.Value.IsEmpty);
    }

    [Fact]
    public async Task SetupCompleteResumeCommandPointsAtPendingManifestNotOriginalProfile()
    {
        await WithRig(async rig =>
        {
            var command = new ProvisioningPaths(rig.PendingPath)
                .BuildResumeCommand(@"C:\Program Files\WinProvision\winprovision.exe");

            var result = await rig.Orchestrator.ApplyAsync(SampleProfile(), ExecutionPhase.SetupComplete, command);

            Assert.True(result.IsSuccess, result.Message);
            var registered = rig.Registry.GetString(RegistryHive.LocalMachine, ProvisioningPaths.RunOnceSubKey, ProvisioningPaths.RunOnceValueName);
            Assert.Equal(command, registered);
            Assert.Contains($"\"{rig.PendingPath}\"", registered);
            Assert.Contains("--phase first-logon", registered);
        });
    }

    [Fact]
    public async Task FirstLogonFromPendingManifestRemovesItOnSuccess()
    {
        await WithRig(async rig =>
        {
            var setup = await rig.Orchestrator.ApplyAsync(SampleProfile(), ExecutionPhase.SetupComplete, "resume");
            Assert.True(setup.IsSuccess, setup.Message);
            Assert.True(File.Exists(rig.PendingPath));

            var pending = ProvisioningProfileCodec.Parse(File.ReadAllText(rig.PendingPath));
            Assert.True(pending.IsSuccess, pending.Message);

            var firstLogon = await rig.Orchestrator.ApplyAsync(pending.Value!, ExecutionPhase.FirstLogon);

            Assert.True(firstLogon.IsSuccess, firstLogon.Message);
            Assert.Equal("0", rig.Registry.GetString(RegistryHive.CurrentUser, UserSubKey, "SubscribedContent-338389Enabled"));
            Assert.False(File.Exists(rig.PendingPath));
        });
    }

    [Fact]
    public async Task FirstLogonKeepsPendingManifestWhenAStepFails()
    {
        await WithRig(async rig =>
        {
            await rig.Orchestrator.ApplyAsync(SampleProfile(), ExecutionPhase.SetupComplete, "resume");
            var failing = new ProvisioningOrchestrator(
                new SystemTweakEngine(new ThrowingRegistry(rig.Registry)),
                new AppxCleanupService(rig.Runner),
                new OfficeInstaller(new ProvisioningFakeDownloads(), rig.Runner, Path.GetTempPath()),
                new ThrowingRegistry(rig.Registry),
                new ProvisioningPaths(rig.PendingPath));

            var pending = ProvisioningProfileCodec.Parse(File.ReadAllText(rig.PendingPath));
            var result = await failing.ApplyAsync(pending.Value!, ExecutionPhase.FirstLogon);

            Assert.False(result.IsSuccess);
            Assert.True(File.Exists(rig.PendingPath));
        });
    }

    [Fact]
    public async Task SamplesWorkstationProfileRunsMachineWorkNowAndDefersUserWork()
    {
        var parsed = ProvisioningProfileCodec.Parse(File.ReadAllText(FindSampleProfile()));
        Assert.True(parsed.IsSuccess, parsed.Message);

        await WithRig(async rig =>
        {
            var setup = await rig.Orchestrator.ApplyAsync(parsed.Value!, ExecutionPhase.SetupComplete, "resume");

            Assert.True(setup.IsSuccess, setup.Message);
            Assert.Equal("1", rig.Registry.GetString(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "AllowTelemetry"));
            Assert.Null(rig.Registry.GetString(RegistryHive.CurrentUser, UserSubKey, "SubscribedContent-338389Enabled"));
            Assert.Single(rig.Runner.Calls); // Provisioned Appx removal runs now as SYSTEM.
            Assert.Equal(["Git.Git", "7zip"], rig.Packages.Calls.Select(c => c.PackageId)); // winget/choco Machine run now.

            var manifest = File.ReadAllText(rig.PendingPath);
            Assert.Contains("SubscribedContent-338389Enabled", manifest);
            Assert.Contains("9N0DX20HK701", manifest); // msstore is deferred to first logon.
            Assert.DoesNotContain("AllowTelemetry", manifest);
        });
    }

    private static string FindSampleProfile()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "samples", "workstation-profile.json");
            if (File.Exists(candidate))
                return candidate;
            dir = dir.Parent;
        }

        throw new FileNotFoundException("samples/workstation-profile.json não encontrado acima de " + AppContext.BaseDirectory);
    }

    // ---------- helpers ----------

    /// <summary>Registry that fails every write, to prove a failed FirstLogon keeps the manifest.</summary>
    private sealed class ThrowingRegistry(ProvisioningFakeRegistry inner) : IRegistryService
    {
        public string? GetString(RegistryHive hive, string subKey, string valueName, RegistryView view = RegistryView.Default) =>
            inner.GetString(hive, subKey, valueName, view);

        public void SetString(RegistryHive hive, string subKey, string valueName, string value, RegistryView view = RegistryView.Default) =>
            throw new IOException("simulated registry failure");

        public void SetDWord(RegistryHive hive, string subKey, string valueName, int value, RegistryView view = RegistryView.Default) =>
            throw new IOException("simulated registry failure");

        public void DeleteValue(RegistryHive hive, string subKey, string valueName, RegistryView view = RegistryView.Default) =>
            throw new IOException("simulated registry failure");

        public IReadOnlyList<string> GetSubKeyNames(RegistryHive hive, string subKey, RegistryView view = RegistryView.Default) => [];
    }

    private static RegistryDWordTweak Tweak(TweakScope scope, int value) =>
        new("test-tweak", scope, scope == TweakScope.Machine ? MachineSubKey : UserSubKey, "AllowTelemetry", value);

    private static ProvisioningProfile SampleProfile() => new(1,
        [
            new ProfileTweak("machine-telemetry", "Machine", MachineSubKey, "AllowTelemetry", 0),
            new ProfileTweak("user-tips", "User", UserSubKey, "SubscribedContent-338389Enabled", 0)
        ],
        new ProfileAppxCleanup("Provisioned", ["Microsoft.BingWeather_8wekyb3d8bbwe"]));

    private sealed record Rig(
        ProvisioningOrchestrator Orchestrator,
        ProvisioningFakeRegistry Registry,
        FakeProcessRunner Runner,
        string PendingPath,
        ProvisioningFakePackages Packages);

    private static async Task WithRig(Func<Rig, Task> body)
    {
        var root = NewTempRoot();
        try
        {
            var registry = new ProvisioningFakeRegistry();
            var runner = new FakeProcessRunner(_ => new ProcessRunResult(0, "", "", false));
            var pending = Path.Combine(root, "Pending", "first-logon.json");
            var packages = new ProvisioningFakePackages();
            var orchestrator = new ProvisioningOrchestrator(
                new SystemTweakEngine(registry),
                new AppxCleanupService(runner),
                new OfficeInstaller(new ProvisioningFakeDownloads(), runner, root),
                registry,
                new ProvisioningPaths(pending),
                packages);

            await body(new Rig(orchestrator, registry, runner, pending, packages));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static string NewTempRoot()
    {
        var root = Path.Combine(Path.GetTempPath(), "WinProvision-Tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return root;
    }
}

/// <summary>In-memory registry. Records every write so tests can assert idempotency and hive selection.</summary>
internal sealed class ProvisioningFakeRegistry : IRegistryService
{
    private readonly Dictionary<string, string> _values = new(StringComparer.OrdinalIgnoreCase);

    public List<string> Writes { get; } = [];

    private static string Key(RegistryHive hive, string subKey, string valueName) => $"{hive}|{subKey}|{valueName}";

    public string? GetString(RegistryHive hive, string subKey, string valueName, RegistryView view = RegistryView.Default) =>
        _values.TryGetValue(Key(hive, subKey, valueName), out var value) ? value : null;

    public void SetString(RegistryHive hive, string subKey, string valueName, string value, RegistryView view = RegistryView.Default)
    {
        _values[Key(hive, subKey, valueName)] = value;
        Writes.Add(Key(hive, subKey, valueName));
    }

    public void SetDWord(RegistryHive hive, string subKey, string valueName, int value, RegistryView view = RegistryView.Default)
    {
        _values[Key(hive, subKey, valueName)] = value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        Writes.Add(Key(hive, subKey, valueName));
    }

    public void DeleteValue(RegistryHive hive, string subKey, string valueName, RegistryView view = RegistryView.Default)
    {
        _values.Remove(Key(hive, subKey, valueName));
        Writes.Add("delete " + Key(hive, subKey, valueName));
    }

    public IReadOnlyList<string> GetSubKeyNames(RegistryHive hive, string subKey, RegistryView view = RegistryView.Default) => [];
}

/// <summary>Records every package install. <see cref="Respond"/> decides each outcome; success by default.</summary>
internal sealed class ProvisioningFakePackages : IProfilePackageApplier
{
    public List<PackageApplyItem> Calls { get; } = [];

    public Func<PackageApplyItem, OperationResult> Respond { get; set; } = _ => OperationResult.Ok();

    public Task<OperationResult> InstallAsync(
        PackageApplyItem item,
        IProgress<OperationProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        Calls.Add(item);
        return Task.FromResult(Respond(item));
    }
}

internal sealed class ProvisioningFakeDownloads : IDownloadService
{
    public List<DownloadRequest> Requests { get; } = [];

    public Task<OperationResult> DownloadAsync(
        DownloadRequest request,
        IProgress<OperationProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        Requests.Add(request);
        return Task.FromResult(OperationResult.Ok());
    }
}
