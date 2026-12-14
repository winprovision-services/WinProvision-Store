<#
.SYNOPSIS
    Simula o ciclo completo de provisionamento do winprovision: doctor, fase SetupComplete e fase FirstLogon.

.DESCRIPTION
    Sem -Live, o script só faz verificações estáticas: localiza o executável, executa `doctor --json` e valida
    a estrutura do perfil de exemplo. Nada do sistema é alterado.

    Com -Live, executa o ciclo real, que GRAVA no sistema (HKLM, RunOnce, C:\ProgramData\WinProvision e,
    se o perfil de exemplo tiver Appx, remove o pacote Microsoft.BingWeather). Use somente em uma VM descartável
    rodando como Administrador. Passos:
      1. winprovision doctor --json                                   (aceita código 0 ou 1)
      2. winprovision apply samples\workstation-profile.json --phase setup-complete --json   (deve ser 0)
         - confere se o manifesto pendente existe e se o RunOnce aponta para ele
      3. winprovision apply <Pending>\first-logon.json --phase first-logon --json           (deve ser 0)
         - confere se o manifesto pendente foi removido ao concluir
    Ao final, o script remove o RunOnce e o manifesto pendente criados pelo teste. Os tweaks e a remoção Appx
    NÃO são revertidos: a VM deve ser descartada depois do teste.

.PARAMETER Exe
    Caminho para winprovision.exe. Padrão: o build publicado em scripts\..\publish ou o build Release x64.

.PARAMETER Live
    Executa as fases reais. Exige Administrador (sem ele, sai com código 5).

.PARAMETER PendingPath
    Manifesto pendente esperado. Padrão: C:\ProgramData\WinProvision\Pending\first-logon.json.

.EXAMPLE
    pwsh -File scripts/Test-ProvisioningPhases.ps1
.EXAMPLE
    pwsh -File scripts/Test-ProvisioningPhases.ps1 -Live -Exe C:\publish\winprovision.exe
#>
[CmdletBinding()]
param(
    [string] $Exe,
    [switch] $Live,
    [string] $PendingPath = (Join-Path $env:ProgramData 'WinProvision\Pending\first-logon.json')
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

$script:Failures = New-Object System.Collections.Generic.List[string]
$profilePath = Join-Path $PSScriptRoot '..\samples\workstation-profile.json'
$runOnceKey = 'HKLM:\Software\Microsoft\Windows\CurrentVersion\RunOnce'
$runOnceName = 'WinProvisionFirstLogon'

function Write-Step([string] $Text) { Write-Host "`n== $Text" -ForegroundColor Cyan }

function Add-Failure([string] $Text) {
    $script:Failures.Add($Text)
    Write-Host "  FALHA: $Text" -ForegroundColor Red
}

function Invoke-Cli {
    <# Executa a CLI, captura stdout (JSON) e devolve código + objeto. stderr vai para o console. #>
    param([string[]] $Arguments)
    $output = & $script:ExeResolved @Arguments 2>&1
    $code = $LASTEXITCODE
    $text = ($output | Where-Object { $_ -is [string] }) -join "`n"
    $json = $null
    try { $json = $text | ConvertFrom-Json } catch { $json = $null }
    [pscustomobject]@{ ExitCode = $code; Json = $json; Text = $text }
}

# ---------- 0. Pré-requisitos ----------

Write-Step 'Pré-requisitos'

if (-not $Exe) {
    $candidates = @(
        (Join-Path $PSScriptRoot '..\publish\winprovision.exe'),
        (Join-Path $PSScriptRoot '..\src\WinProvision.Cli\bin\Release\net10.0-windows10.0.26100.0\win-x64\publish\winprovision.exe'),
        (Join-Path $PSScriptRoot '..\src\WinProvision.Cli\bin\Release\net10.0-windows10.0.26100.0\win-x64\winprovision.exe')
    )
    $Exe = $candidates | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
}
if (-not $Exe -or -not (Test-Path -LiteralPath $Exe -PathType Leaf)) {
    Write-Error 'winprovision.exe não encontrado. Informe -Exe.'
    exit 2
}
$script:ExeResolved = (Resolve-Path -LiteralPath $Exe).Path
Write-Host "Executável: $script:ExeResolved"

if (-not (Test-Path -LiteralPath $profilePath)) {
    Write-Error "Perfil de exemplo ausente: $profilePath"
    exit 2
}
$profileFull = (Resolve-Path -LiteralPath $profilePath).Path

$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole(
    [Security.Principal.WindowsBuiltInRole]::Administrator)
Write-Host "Administrador: $isAdmin"

if ($Live -and -not $isAdmin) {
    Write-Error 'O modo -Live exige Administrador (código 5).'
    exit 5
}

# ---------- 1. Perfil de exemplo (estático) ----------

Write-Step 'Perfil de exemplo (verificação estática)'
$profileObj = Get-Content -LiteralPath $profileFull -Raw | ConvertFrom-Json
if ($profileObj.schemaVersion -ne 1) { Add-Failure "schemaVersion deve ser 1 (encontrado $($profileObj.schemaVersion))." }
$scopes = @($profileObj.tweaks | ForEach-Object { $_.scope })
if ($scopes -notcontains 'Machine' -or $scopes -notcontains 'User') {
    Add-Failure 'O perfil de exemplo precisa de pelo menos um tweak Machine e um User para exercitar as duas fases.'
}
Write-Host "  tweaks: $(@($profileObj.tweaks).Count) | appx: $(@($profileObj.appxCleanup.packages).Count)"

# ---------- 2. doctor ----------

Write-Step '1. winprovision doctor --json'
$doctor = Invoke-Cli -Arguments @('doctor', '--json')
Write-Host "  código de saída: $($doctor.ExitCode)"
if ($doctor.ExitCode -notin 0, 1) { Add-Failure "doctor retornou $($doctor.ExitCode); esperado 0 ou 1." }
if (-not $doctor.Json -or $doctor.Json.command -ne 'doctor') { Add-Failure 'doctor --json não produziu o envelope esperado.' }

if (-not $Live) {
    Write-Step 'Modo seguro'
    Write-Host '  Ciclo SetupComplete/FirstLogon NÃO executado (use -Live em uma VM descartável como Administrador).'
} else {
    # ---------- 3. SetupComplete ----------

    Write-Step '2. apply --phase setup-complete (SYSTEM)'
    $runOnceBefore = (Get-ItemProperty -Path $runOnceKey -Name $runOnceName -ErrorAction SilentlyContinue).$runOnceName
    $pendingBefore = Test-Path -LiteralPath $PendingPath

    $setup = Invoke-Cli -Arguments @('apply', $profileFull, '--phase', 'setup-complete', '--json')
    Write-Host "  código de saída: $($setup.ExitCode)"
    if ($setup.ExitCode -notin 0, 3010) { Add-Failure "apply setup-complete retornou $($setup.ExitCode)." }

    if (-not (Test-Path -LiteralPath $PendingPath)) {
        Add-Failure "Manifesto pendente não foi criado em $PendingPath."
    } else {
        Write-Host "  manifesto pendente: $PendingPath"
    }

    $runOnce = (Get-ItemProperty -Path $runOnceKey -Name $runOnceName -ErrorAction SilentlyContinue).$runOnceName
    if (-not $runOnce) {
        Add-Failure 'Valor RunOnce não foi registrado.'
    } elseif ($runOnce -notlike "*$PendingPath*" -or $runOnce -notlike '*--phase first-logon*') {
        Add-Failure "RunOnce não aponta para o manifesto pendente: $runOnce"
    } else {
        Write-Host "  RunOnce: $runOnce"
    }

    # ---------- 4. FirstLogon ----------

    Write-Step '3. apply <Pending>\first-logon.json --phase first-logon'
    if (Test-Path -LiteralPath $PendingPath) {
        $first = Invoke-Cli -Arguments @('apply', $PendingPath, '--phase', 'first-logon', '--json')
        Write-Host "  código de saída: $($first.ExitCode)"
        if ($first.ExitCode -notin 0, 3010) { Add-Failure "apply first-logon retornou $($first.ExitCode)." }
        if (Test-Path -LiteralPath $PendingPath) { Add-Failure 'Manifesto pendente não foi removido após o FirstLogon.' }
    }

    # ---------- 5. Limpeza do estado de teste ----------

    Write-Step 'Limpeza'
    if (-not $runOnceBefore) {
        Remove-ItemProperty -Path $runOnceKey -Name $runOnceName -ErrorAction SilentlyContinue
        Write-Host '  RunOnce removido (não existia antes do teste).'
    }
    if (-not $pendingBefore -and (Test-Path -LiteralPath $PendingPath)) {
        Remove-Item -LiteralPath $PendingPath -Force
    }
}

# ---------- Resultado ----------

Write-Step 'Resultado'
if ($script:Failures.Count -eq 0) {
    Write-Host 'Simulação APROVADA.' -ForegroundColor Green
    exit 0
}
Write-Host "Simulação REPROVADA ($($script:Failures.Count) falha(s))." -ForegroundColor Red
exit 1
