// Porte adaptado de UniGetUI (PowerShellGetDependency) — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md (BLOCO-60).
using System.IO.Compression;
using System.Security.Cryptography;
using WinProvision.Contracts.Bootstrap;
using WinProvision.Contracts.Execution;
using WinProvision.Contracts.Operations;
using WinProvision.Core.Elevation;
using WinProvision.Providers.PowerShell.Interop;

namespace WinProvision.Providers.PowerShell.Bootstrap;

/// <summary>A pinned gallery package; the SHA-512 is the PackageHash the gallery publishes for it.</summary>
public sealed record GalleryModulePin(string Name, string Version, string Sha512Base64)
{
    public Uri Source => new($"https://www.powershellgallery.com/api/v2/package/{Name}/{Version}");
}

/// <summary>
/// Windows PowerShell ships with Windows, but some builds ship it without PowerShellGet/PackageManagement, and then it
/// cannot install them itself. This specialist downloads the pinned packages, verifies every hash before extracting
/// anything and copies them to the module folder (all users when elevated, the current user otherwise). It also installs
/// the NuGet provider, without which <c>Install-Module</c> stops at a confirmation that a non-interactive run cannot answer.
/// </summary>
public sealed class WindowsPowerShellBootstrap : IEngineBootstrap
{
    // The last PowerShellGet 2 release and the PackageManagement version it requires.
    public static IReadOnlyList<GalleryModulePin> Pins { get; } =
    [
        new("PackageManagement", "1.4.8.1", "WJa/auhJbq/YGt0y3CEhbe0PrQtIOVmPbJsEquqKH5A+bMUZ1+pDKRe0ZBSC11a9ULyUc9NiTpWWTjnz/Gm6OQ=="),
        new("PowerShellGet", "2.2.5", "Wkr3qmG2/w9Envo4To1EzXiZ1YZRWvnPe6JmwmpiWr8zwMDb4NR2zReYCvOaXHZNTKci51K+wD7UeKc6ODl8PA=="),
    ];

    public static Version MinimumNuGetProvider { get; } = new(2, 8, 5, 201);

    private readonly Func<IReadOnlyList<string>> _providerRoots;
    private readonly WindowsPowerShellHost _host;
    private readonly IExecutionEnvironment _environment;
    private readonly HttpClient _http;
    private readonly Func<IReadOnlyList<string>> _moduleRoots;

    public WindowsPowerShellBootstrap(WindowsPowerShellHost host, IExecutionEnvironment environment, HttpClient http,
        Func<IReadOnlyList<string>>? moduleRoots = null, Func<IReadOnlyList<string>>? providerRoots = null)
    {
        _host = host ?? throw new ArgumentNullException(nameof(host));
        _environment = environment ?? throw new ArgumentNullException(nameof(environment));
        _http = http ?? throw new ArgumentNullException(nameof(http));
        _moduleRoots = moduleRoots ?? DefaultModuleRoots;
        _providerRoots = providerRoots ?? DefaultProviderRoots;
    }

    public string EngineId => WindowsPowerShellIdentity.ProviderId;

    public Task<OperationResult<bool>> CheckHealthAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (_host.ResolveExecutable() is null)
            return Task.FromResult(OperationResults.Ok(false, "Missing"));

        var state = !HasModules() ? "PowerShellGetMissing" : !HasNuGetProvider() ? "NuGetProviderMissing" : "Available";
        return Task.FromResult(OperationResults.Ok(state == "Available", state));
    }

    public async Task<OperationResult> ProvisionAsync(IProgress<OperationProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        if (_host.ResolveExecutable() is null)
            return OperationResult.Fail(OperationErrorCode.ProviderUnavailable,
                "O Windows PowerShell não está presente; ele faz parte do Windows e precisa ser reativado nos recursos opcionais.");
        if ((await CheckHealthAsync(cancellationToken).ConfigureAwait(false)).Value)
            return OperationResult.Ok("Windows PowerShell pronto.");

        if (!HasModules())
        {
            var modules = await InstallModulesAsync(progress, cancellationToken).ConfigureAwait(false);
            if (!modules.IsSuccess)
                return modules;
        }

        if (!HasNuGetProvider())
        {
            progress?.Report(new OperationProgress("winps.bootstrap", Message: "Instalando o provedor NuGet..."));
            var scope = IsStandardUser ? "CurrentUser" : "AllUsers";
            var run = await _host.RunAsync(
                $"Install-PackageProvider -Name NuGet -MinimumVersion {MinimumNuGetProvider} -Scope {scope} -Force | Out-Null",
                cancellationToken).ConfigureAwait(false);
            if (run.Value is null)
                return OperationResult.Fail(run.ErrorCode, run.Message ?? "Falha ao instalar o provedor NuGet.");
            if (!run.Value.Succeeded)
                return OperationResult.Fail(OperationErrorCode.ProcessNonZeroExit,
                    run.Value.FailureMessage("Install-PackageProvider NuGet"), run.Value.ExitCode);
        }

        return (await CheckHealthAsync(cancellationToken).ConfigureAwait(false)).Value
            ? OperationResult.Ok("Windows PowerShell preparado.")
            : OperationResult.Fail(OperationErrorCode.ProviderUnavailable, "O PowerShellGet continua indisponível após a instalação.");
    }

    private bool IsStandardUser => _environment.GetCurrent().Privilege == PrivilegeLevel.StandardUser;

    private bool HasModules()
    {
        var roots = _moduleRoots();
        return Pins.All(pin => roots.Any(root => HasManifest(root, pin.Name)));
    }

    /// <summary>Provider assemblies live in <c>nuget\&lt;version&gt;</c> folders.</summary>
    private bool HasNuGetProvider()
    {
        try
        {
            return _providerRoots().Select(root => Path.Combine(root, "nuget")).Where(Directory.Exists)
                .SelectMany(Directory.EnumerateDirectories)
                .Any(folder => Version.TryParse(Path.GetFileName(folder), out var version) && version >= MinimumNuGetProvider
                    && Directory.EnumerateFiles(folder, "*.dll").Any());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static IReadOnlyList<string> DefaultProviderRoots() =>
        [.. new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.LocalApplicationData }
            .Select(folder => Path.Combine(Environment.GetFolderPath(folder), "PackageManagement", "ProviderAssemblies"))];

    private async Task<OperationResult> InstallModulesAsync(IProgress<OperationProgress>? progress, CancellationToken cancellationToken)
    {
        var target = Path.Combine(Environment.GetFolderPath(
            IsStandardUser
                ? Environment.SpecialFolder.MyDocuments
                : Environment.SpecialFolder.ProgramFiles), WindowsPowerShellIdentity.ModulesFolder, "Modules");

        var packages = new List<(GalleryModulePin Pin, byte[] Content)>();
        try
        {
            foreach (var pin in Pins)
            {
                progress?.Report(new OperationProgress("winps.bootstrap", Message: $"Baixando {pin.Name} {pin.Version}..."));
                var content = await _http.GetByteArrayAsync(pin.Source, cancellationToken).ConfigureAwait(false);
                if (Convert.ToBase64String(SHA512.HashData(content)) != pin.Sha512Base64)
                    return OperationResult.Fail(OperationErrorCode.HashMismatch,
                        $"O download de {pin.Name} {pin.Version} não confere com o hash publicado. Nada foi instalado.");
                packages.Add((pin, content));
            }

            foreach (var (pin, content) in packages)
            {
                using var archive = new ZipArchive(new MemoryStream(content), ZipArchiveMode.Read);
                archive.ExtractToDirectory(Path.Combine(target, pin.Name, pin.Version), overwriteFiles: true);
            }
        }
        catch (HttpRequestException ex)
        {
            return OperationResult.Fail(OperationErrorCode.NetworkUnavailable, ex.Message);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return OperationResult.Fail(OperationErrorCode.ProviderUnavailable, $"Falha ao instalar o PowerShellGet: {ex.Message}");
        }

        return OperationResult.Ok("PowerShellGet instalado.");
    }

    private static IReadOnlyList<string> DefaultModuleRoots() =>
    [
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), WindowsPowerShellIdentity.ModulesFolder, "Modules"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), WindowsPowerShellIdentity.ModulesFolder, "Modules"),
        Path.Combine(Environment.SystemDirectory, WindowsPowerShellIdentity.ModulesFolder, "v1.0", "Modules"),
    ];

    /// <summary>A module counts when its manifest sits in the module folder or in a version folder.</summary>
    private static bool HasManifest(string root, string module)
    {
        var folder = Path.Combine(root, module);
        try
        {
            return Directory.Exists(folder)
                && (File.Exists(Path.Combine(folder, module + ".psd1"))
                    || Directory.EnumerateDirectories(folder).Any(version => File.Exists(Path.Combine(version, module + ".psd1"))));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
