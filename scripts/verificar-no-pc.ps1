#requires -Version 7.0
[CmdletBinding()]
param([switch] $ElevatedCom)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$root = Split-Path -Parent $PSScriptRoot
$report = Join-Path $root ('verificacao-{0:yyyy-MM-dd-HHmm}.txt' -f (Get-Date))
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$scratch = Join-Path $tempRoot ('winprovision-verificacao-' + [guid]::NewGuid())
$exitCode = 0

function Invoke-LoggedDotnet {
    param([string[]] $Command, [switch] $Detailed)
    if ($Detailed) {
        & dotnet @Command 2>&1 | Tee-Object -FilePath $report -Append
    } else {
        & dotnet @Command 2>&1 | Tee-Object -FilePath $report -Append | Out-Null
    }
    if ($LASTEXITCODE -ne 0) { throw "dotnet $($Command -join ' ') retornou $LASTEXITCODE." }
}

function Write-VerificationLine([string] $Text) {
    $Text | Tee-Object -FilePath $report -Append
}

function Get-TestCount([string] $Directory) {
    $files = @(Get-ChildItem -LiteralPath $Directory -Filter '*.trx' -File)
    if (!$files.Count) { throw "Nenhum resultado TRX em $Directory." }
    $total = $passed = 0
    foreach ($file in $files) {
        [xml] $result = Get-Content -LiteralPath $file.FullName -Raw
        $counts = $result.TestRun.ResultSummary.Counters
        if (!$counts) { throw "TRX sem contagens em $($file.Name)." }
        $total += [int] $counts.total
        $passed += [int] $counts.passed
    }
    [pscustomobject]@{ Passed = $passed; Total = $total }
}


function Invoke-LoggedElevatedComProbe([string] $Helper, [string] $Worker) {
    $probeOutput = Join-Path $scratch 'worker.stdout'
    $probeError = Join-Path $scratch 'worker.stderr'
    $command = '--direct --loglevel Error "' + $Worker + '" "--probe"'
    $process = Start-Process -FilePath $Helper -ArgumentList $command -PassThru -WindowStyle Hidden `
        -RedirectStandardOutput $probeOutput -RedirectStandardError $probeError
    if (!$process.WaitForExit(120000)) { throw "Sonda COM elevada sem resposta (PID do Elevator $($process.Id))." }
    $lines = @(Get-Content -LiteralPath $probeOutput)
    $lines | ForEach-Object { Write-VerificationLine $_ }
    Get-Content -LiteralPath $probeError | ForEach-Object { Write-VerificationLine $_ }
    if ($process.ExitCode -ne 0 -or !($lines -match '^WINPROVISION_RESULT ')) {
        throw "Sonda COM elevada retornou $($process.ExitCode)."
    }
    Write-VerificationLine "COM elevada, busca de leitura 1/1 (Elevator PID $($process.Id))"
}

Set-Content -LiteralPath $report -Value ('Verificação iniciada em {0:yyyy-MM-dd HH:mm:ss}' -f (Get-Date))
Push-Location -LiteralPath $root
try {
    $branch = & git branch --show-current
    if ($LASTEXITCODE -ne 0) { throw 'Não foi possível ler a branch.' }
    $head = & git rev-parse HEAD
    if ($LASTEXITCODE -ne 0) { throw 'Não foi possível ler o HEAD.' }
    Write-VerificationLine "Branch $branch"
    Write-VerificationLine "HEAD $head"

    $solution = Get-Item -LiteralPath (Join-Path $root 'WinProvision.WinGet.Modular.slnf')
    $modular = Join-Path $root 'src/WinProvision.WinGet.Modular'
    New-Item -ItemType Directory -Path $scratch | Out-Null
    $countsByConfiguration = @{}
    foreach ($configuration in 'Debug', 'Release') {
        Invoke-LoggedDotnet @('clean', $solution.FullName, '-c', $configuration, '--nologo', '-v', 'minimal')
    }
    Invoke-LoggedDotnet @('restore', $solution.FullName, '--nologo', '-warnaserror')
    foreach ($configuration in 'Debug', 'Release') {
        Invoke-LoggedDotnet @('build', $solution.FullName, '-c', $configuration, '--no-restore', '--nologo', '-warnaserror')
        $results = Join-Path $scratch $configuration
        Invoke-LoggedDotnet @('test', $solution.FullName, '-c', $configuration, '--no-build', '--nologo',
            '--filter', 'Category!=WinGet-Environment&Category!=COM-Environment', '--results-directory', $results, '--logger', 'trx')
        $count = Get-TestCount $results
        if ($count.Total -eq 0 -or $count.Passed -ne $count.Total) {
            throw "Gate $configuration $($count.Passed)/$($count.Total)."
        }
        $countsByConfiguration[$configuration] = "$($count.Passed)/$($count.Total)"
    }
    Write-VerificationLine "Debug $($countsByConfiguration.Debug), Release $($countsByConfiguration.Release), avisos 0"

    $revision = '000f6b55151cb0f1afd2933bb54c62a4724b9ca8'
    $archive = Join-Path $scratch 'winget-cli.zip'
    & curl.exe --fail --location --silent --show-error --max-time 45 --output $archive "https://codeload.github.com/microsoft/winget-cli/zip/$revision"
    if ($LASTEXITCODE -ne 0) { throw "Download do código-fonte WinGet retornou $LASTEXITCODE." }
    Expand-Archive -LiteralPath $archive -DestinationPath $scratch
    $upstream = Join-Path $scratch "winget-cli-$revision"
    $measurement = & (Join-Path $modular 'scripts/Measure-ModularCoverage.ps1') -UpstreamRoot $upstream -Configuration Release |
        Tee-Object -FilePath $report -Append | ConvertFrom-Json
    if ($measurement.Revision -ne $revision) { throw 'A medição não retornou a revisão fixada.' }
    foreach ($property in $measurement.PSObject.Properties) {
        if ($property.Value -is [string] -and $property.Value -match '^\d+/\d+$') {
            Write-VerificationLine "$($property.Name) $($property.Value)"
        }
    }

    $cliTests = Join-Path $modular 'tests/WinProvision.Modules.WinGet.Cli.Tests/WinProvision.Modules.WinGet.Cli.Tests.csproj'
    $retryResults = Join-Path $scratch 'D4'
    $retryError = $null
    try {
        Invoke-LoggedDotnet @('test', $cliTests, '-c', 'Release', '--no-build', '--nologo',
            '--filter', 'FullyQualifiedName~D4_elevated_retry_has_no_resume_or_checkpoint_arguments',
            '--results-directory', $retryResults, '--logger', 'trx')
    } catch { $retryError = $_ }
    if (Test-Path -LiteralPath $retryResults) {
        $retry = Get-TestCount $retryResults
        Write-VerificationLine "D4 $($retry.Passed)/$($retry.Total)"
    }
    if ($retryError) { throw $retryError }
    if (!$retry -or $retry.Passed -ne 2 -or $retry.Total -ne 2) { throw 'D4 deve passar exatamente dois casos.' }


    if ($ElevatedCom) {
        $runtime = 'win-' + [System.Runtime.InteropServices.RuntimeInformation]::OSArchitecture.ToString().ToLowerInvariant()
        $workerOutput = Join-Path $scratch 'worker'
        Invoke-LoggedDotnet @('publish', 'src/WinProvision.WinGet.Worker', '-c', 'Release', '-r', $runtime,
            '--self-contained', 'true', '-o', $workerOutput, '-warnaserror')
        $helper = Join-Path $root "Tool/gsudo/win-x64/WinProvision Elevator.exe"
        $worker = Join-Path $workerOutput 'WinProvision.WinGet.Worker.exe'
        Invoke-LoggedElevatedComProbe $helper $worker
    }

} catch {
    $exitCode = 1
    Write-VerificationLine "Falha: $($_.Exception.Message)"
} finally {
    Pop-Location
    $resolvedScratch = [IO.Path]::GetFullPath($scratch)
    if ($resolvedScratch.StartsWith((Join-Path $tempRoot 'winprovision-verificacao-'), [StringComparison]::OrdinalIgnoreCase) -and
        (Test-Path -LiteralPath $resolvedScratch)) {
        Remove-Item -LiteralPath $resolvedScratch -Recurse -Force -ErrorAction SilentlyContinue
    }
    Write-VerificationLine $report
}
exit $exitCode
