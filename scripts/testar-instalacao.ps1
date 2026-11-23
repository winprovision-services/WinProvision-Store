#requires -Version 7.0
[CmdletBinding()]
param(
    [ValidateNotNullOrEmpty()][string] $PackageId = '7zip.7zip',
    [ValidateNotNullOrEmpty()][string] $Source = 'winget'
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
try {
    if ([Security.Principal.WindowsPrincipal]::new($identity).IsInRole(
        [Security.Principal.WindowsBuiltInRole]::Administrator)) {
        Write-Warning 'Use uma sessão sem elevação. A ativação COM elevada retornou 0x80040154.'
        exit 2
    }
} finally {
    $identity.Dispose()
}

$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root 'src/WinProvision.WinGet.Modular/tools/WinProvision.Installation.Harness/WinProvision.Installation.Harness.csproj'
$log = Join-Path $root ('instalacao-{0:yyyy-MM-dd-HHmmssfff}.log' -f (Get-Date))

function Invoke-Harness([string] $Action, [string] $Route) {
    & dotnet run --project $project -c Release --no-build -- $Action $PackageId $Route $log --source $Source | Out-Host
    return $LASTEXITCODE
}

function Invoke-Cycle([string] $Route) {
    if ((Invoke-Harness 'absent' $Route) -ne 0) {
        Write-Warning "Ciclo $Route pulado. A ausência inicial de $PackageId não foi confirmada."
        return 'falhou'
    }
    if ((Invoke-Harness 'install' $Route) -ne 0) {
        return 'falhou'
    }
    if ((Invoke-Harness 'present' $Route) -ne 0) {
        if ($Route -eq 'com' -and (Invoke-Harness 'present' 'cli') -eq 0) {
            $message = 'COM instalou, verificação divergente'
            $message | Tee-Object -FilePath $log -Append | Out-Host
            return 'instalou, verificação divergente'
        }
        return 'instalou, verificação inconclusiva'
    }
    if ((Invoke-Harness 'uninstall' $Route) -ne 0 -or (Invoke-Harness 'absent' $Route) -ne 0) {
        return 'falhou no ciclo de desinstalação'
    }
    return 'ok'
}

Push-Location -LiteralPath $root
try {
    & dotnet build $project -c Release --nologo
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

    $com = Invoke-Cycle 'com'
    $cli = Invoke-Cycle 'cli'
    Write-Host "COM $com, CLI $cli"
    Write-Host "Log $log"
    if ($com -ne 'ok' -or $cli -ne 'ok') { exit 1 }
    exit 0
} finally {
    Pop-Location
}
