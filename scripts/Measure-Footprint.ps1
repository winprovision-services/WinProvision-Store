<#
.SYNOPSIS
    Mede o footprint do binário NativeAOT do winprovision: tempo de startup, CPU, pico de RAM (Working Set)
    e arquivos órfãos deixados em disco por comandos somente leitura.

.DESCRIPTION
    Executa `winprovision --help` e `winprovision doctor --json` repetidas vezes, medindo:
      - Startup: tempo de parede médio e máximo de cada execução.
      - CPU: tempo de CPU (user + kernel) médio por execução.
      - RAM: pico de Working Set (PeakWorkingSet64) de cada execução. Limite padrão: 25 MB.
      - SSD: diferença de arquivos nas pastas de estado do winprovision antes e depois da execução.
        Qualquer arquivo novo é tratado como órfão, porque os comandos medidos são somente leitura.
    Gera um relatório (texto no console e, opcionalmente, JSON) e retorna código 0 se todos os limites forem
    atendidos, 1 se algum limite falhar, ou 2 se o executável não for encontrado.

    Observação: `winprovision doctor` retorna 1 quando alguma verificação falha (ex.: pasta Tools/ ausente).
    O script aceita 0 e 1 como execução válida, porque o objetivo é medir o binário, não o estado da máquina.

.PARAMETER Exe
    Caminho para winprovision.exe. Padrão: ..\src\WinProvision.Cli\bin\Release\...\win-x64\winprovision.exe
    ou, se existir, o build publicado em -PublishDir.

.PARAMETER Runs
    Número de execuções por comando. Padrão: 10.

.PARAMETER MaxRamMB
    Limite do pico de Working Set, em MB. Padrão: 25.

.PARAMETER MaxStartupMs
    Limite do tempo médio de startup, em milissegundos. Padrão: 500.

.PARAMETER JsonOut
    Caminho opcional para gravar o relatório em JSON.

.EXAMPLE
    pwsh -File scripts/Measure-Footprint.ps1 -Exe C:\publish\winprovision.exe -JsonOut .\footprint.json
#>
[CmdletBinding()]
param(
    [string] $Exe,
    [ValidateRange(1, 1000)]
    [int] $Runs = 10,
    [ValidateRange(1, 1024)]
    [int] $MaxRamMB = 25,
    [ValidateRange(1, 60000)]
    [int] $MaxStartupMs = 500,
    [string] $JsonOut
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

if (-not $Exe) {
    $candidates = @(
        (Join-Path $PSScriptRoot '..\src\WinProvision.Cli\bin\Release\net10.0-windows10.0.26100.0\win-x64\publish\winprovision.exe'),
        (Join-Path $PSScriptRoot '..\src\WinProvision.Cli\bin\Release\net10.0-windows10.0.26100.0\win-x64\winprovision.exe')
    )
    $Exe = $candidates | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
}

if (-not $Exe -or -not (Test-Path -LiteralPath $Exe -PathType Leaf)) {
    Write-Error "winprovision.exe não encontrado. Informe -Exe apontando para o binário NativeAOT publicado."
    exit 2
}

$Exe = (Resolve-Path -LiteralPath $Exe).Path
$exeDir = Split-Path -Parent $Exe

# Pastas de estado que o winprovision pode usar. Somente leitura: o script não cria nem apaga nada nelas.
$stateRoots = @(
    $exeDir,
    (Join-Path $env:ProgramData 'WinProvision'),
    (Join-Path $env:LOCALAPPDATA 'WinProvision')
) | Where-Object { $_ -and (Test-Path -LiteralPath $_) } | Select-Object -Unique

function Get-StateSnapshot {
    param([string[]] $Roots)
    $files = foreach ($root in $Roots) {
        Get-ChildItem -LiteralPath $root -Recurse -File -Force -ErrorAction SilentlyContinue |
            ForEach-Object { $_.FullName }
    }
    return @($files | Sort-Object -Unique)
}

function Invoke-Measured {
    <#
        Executa o binário, lê o pico de Working Set durante a execução e o tempo de CPU ao final.
        stdout/stderr vão para arquivos temporários (sem acumular na RAM do script).
    #>
    param([string[]] $Arguments)

    $outFile = [System.IO.Path]::GetTempFileName()
    $errFile = [System.IO.Path]::GetTempFileName()
    try {
        $stopwatch = [System.Diagnostics.Stopwatch]::StartNew()
        $process = Start-Process -FilePath $Exe -ArgumentList $Arguments -NoNewWindow -PassThru `
            -RedirectStandardOutput $outFile -RedirectStandardError $errFile
        $peak = 0L
        while (-not $process.HasExited) {
            try {
                $process.Refresh()
                if ($process.PeakWorkingSet64 -gt $peak) { $peak = $process.PeakWorkingSet64 }
            } catch {
                # O processo terminou entre a checagem e a leitura: o pico já foi lido na iteração anterior.
            }
            Start-Sleep -Milliseconds 2
        }
        $process.WaitForExit()
        $stopwatch.Stop()
        $process.Refresh()
        if ($process.PeakWorkingSet64 -gt $peak) { $peak = $process.PeakWorkingSet64 }

        [pscustomobject]@{
            ExitCode   = $process.ExitCode
            WallMs     = $stopwatch.Elapsed.TotalMilliseconds
            CpuMs      = $process.TotalProcessorTime.TotalMilliseconds
            PeakRamMB  = [math]::Round($peak / 1MB, 2)
            StdoutLines = (Get-Content -LiteralPath $outFile -ErrorAction SilentlyContinue | Measure-Object).Count
        }
    } finally {
        Remove-Item -LiteralPath $outFile, $errFile -Force -ErrorAction SilentlyContinue
    }
}

function Measure-Command-Set {
    param(
        [string] $Name,
        [string[]] $Arguments,
        [int[]] $AcceptedExitCodes
    )

    $before = Get-StateSnapshot -Roots $stateRoots
    $samples = for ($i = 0; $i -lt $Runs; $i++) { Invoke-Measured -Arguments $Arguments }
    $after = Get-StateSnapshot -Roots $stateRoots

    $invalid = @($samples | Where-Object { $_.ExitCode -notin $AcceptedExitCodes })
    $orphans = @(Compare-Object -ReferenceObject $before -DifferenceObject $after |
        Where-Object SideIndicator -eq '=>' | ForEach-Object { $_.InputObject })

    [pscustomobject]@{
        Command       = "winprovision $($Arguments -join ' ')"
        Runs          = $Runs
        InvalidExits  = $invalid.Count
        ExitCodes     = @($samples | ForEach-Object { $_.ExitCode } | Sort-Object -Unique)
        StartupAvgMs  = [math]::Round((($samples | Measure-Object -Property WallMs -Average).Average), 1)
        StartupMaxMs  = [math]::Round((($samples | Measure-Object -Property WallMs -Maximum).Maximum), 1)
        CpuAvgMs      = [math]::Round((($samples | Measure-Object -Property CpuMs -Average).Average), 1)
        PeakRamMB     = [math]::Round((($samples | Measure-Object -Property PeakRamMB -Maximum).Maximum), 2)
        OrphanFiles   = $orphans
    }
}

$checks = @(
    @{ Name = 'help';   Args = @('--help');            Accepted = @(0) },
    @{ Name = 'doctor'; Args = @('doctor', '--json');  Accepted = @(0, 1) }
)

$results = foreach ($check in $checks) {
    Measure-Command-Set -Name $check.Name -Arguments $check.Args -AcceptedExitCodes $check.Accepted
}

$failures = New-Object System.Collections.Generic.List[string]
foreach ($r in $results) {
    if ($r.InvalidExits -gt 0) { $failures.Add("$($r.Command): $($r.InvalidExits) execução(ões) com código de saída inesperado ($($r.ExitCodes -join ', ')).") }
    if ($r.StartupAvgMs -gt $MaxStartupMs) { $failures.Add("$($r.Command): startup médio $($r.StartupAvgMs) ms acima de $MaxStartupMs ms.") }
    if ($r.PeakRamMB -gt $MaxRamMB) { $failures.Add("$($r.Command): pico de RAM $($r.PeakRamMB) MB acima de $MaxRamMB MB.") }
    if ($r.OrphanFiles.Count -gt 0) { $failures.Add("$($r.Command): $($r.OrphanFiles.Count) arquivo(s) órfão(s) criado(s) em disco.") }
}

$report = [pscustomobject]@{
    Executable   = $Exe
    Runs         = $Runs
    Limits       = [pscustomobject]@{ MaxRamMB = $MaxRamMB; MaxStartupMs = $MaxStartupMs }
    Results      = $results
    Passed       = ($failures.Count -eq 0)
    Failures     = $failures.ToArray()
}

foreach ($r in $results) {
    Write-Host ("{0,-22} startup média {1,8} ms | máx {2,8} ms | CPU média {3,8} ms | pico RAM {4,6} MB | órfãos {5}" -f `
        $r.Command, $r.StartupAvgMs, $r.StartupMaxMs, $r.CpuAvgMs, $r.PeakRamMB, $r.OrphanFiles.Count)
}

if ($JsonOut) {
    $report | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $JsonOut -Encoding utf8
    Write-Host "Relatório gravado em $JsonOut"
}

if ($report.Passed) {
    Write-Host "Footprint APROVADO (RAM <= $MaxRamMB MB, startup <= $MaxStartupMs ms, sem arquivos órfãos)."
    exit 0
}

Write-Host 'Footprint REPROVADO:' -ForegroundColor Red
$failures | ForEach-Object { Write-Host " - $_" -ForegroundColor Red }
exit 1
