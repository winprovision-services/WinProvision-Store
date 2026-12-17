// Porte adaptado de UniGetUI (PowerShell.PrepareProcessEnvironment e WindowsPowerShellModulePath) — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md (BLOCO-60).
using WinProvision.Core.Process;
using WinProvision.Engine.Base.PowerShell;

namespace WinProvision.Providers.PowerShell.Interop;

public static class WindowsPowerShellIdentity
{
    public const string ProviderId = "winps";

    /// <summary>Folder under Documents and Program Files that holds this edition's modules.</summary>
    public const string ModulesFolder = "WindowsPowerShell";
}

/// <summary>Windows PowerShell 5.x, always the copy under System32.</summary>
public sealed class WindowsPowerShellHost(IProcessRunner runner) : PowerShellHost(runner)
{
    public override string? ResolveExecutable()
    {
        if (ResolveCustomExecutable() is { } custom)
            return custom;

        var path = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
        return File.Exists(path) ? path : null;
    }

    // Started from PowerShell 7, 5.1 inherits its module path and loads incompatible modules. PowerShellGet's
    // Add-Type also fails with the inherited Windows temp directory.
    protected override string Prologue =>
        "$env:PSModulePath = (@($env:PSModulePath -split ';' | Where-Object { $_ -and $_ -notmatch '(?<!Windows)PowerShell\\\\(7[^\\\\]*\\\\)?Modules\\\\?$' }) -join ';'); "
        + "if ($env:TEMP -eq (Join-Path $env:windir 'Temp')) { $env:TEMP = Join-Path $env:LOCALAPPDATA 'Temp'; $env:TMP = $env:TEMP }; "
        + "[Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12; ";
}
