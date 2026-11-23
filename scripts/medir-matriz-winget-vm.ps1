#requires -Version 7.0
[CmdletBinding()]
param(
    [ValidateSet('antes','depois')][string] $Fase,
    [switch] $Listar,
    [string] $Dados = (Join-Path $PSScriptRoot 'dados/matriz-winget.csv')
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$machine = Get-CimInstance Win32_ComputerSystem

$isVmware = $machine.Manufacturer -match 'VMware'
if (!$isVmware) { Write-Warning 'Máquina real ou fora do VMware detectada. A execução da matriz altera os pacotes da máquina.' }
$cases = @(Import-Csv -LiteralPath $Dados)
if (!$cases.Count) { throw 'Arquivo de casos vazio.' }
if ($Listar) {
    foreach ($case in $cases) {
        foreach ($route in 'com','cli') {
            $install = if ($case.BaseVersion) { "install versão $($case.BaseVersion)" } else { 'install' }
            $upgrade = if ($case.BaseVersion) { ' → upgrade' } else { '' }
            Write-Output "$($case.Class) | $route | $($case.Id) | fonte=$($case.Source) | escopo=$($case.Scope) | verificar ausência → $install → verificar presença${upgrade} → uninstall → verificar ausência"
        }
    }
    return
}
if (!$PSBoundParameters.ContainsKey('Dados')) { throw 'Informe explicitamente -Dados com o CSV aprovado.' }
if (!$Fase) { throw 'Informe -Fase antes ou -Fase depois para executar a matriz.' }
$principal = [Security.Principal.WindowsPrincipal]::new([Security.Principal.WindowsIdentity]::GetCurrent())
if ($principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) { throw 'Abra o PowerShell sem elevação.' }

$root = Split-Path -Parent $PSScriptRoot
$revision = & git -C $root rev-parse HEAD
if ($LASTEXITCODE -ne 0) { throw 'Não foi possível identificar o commit medido.' }
$project = Join-Path $root 'src/WinProvision.WinGet.Modular/tools/WinProvision.Installation.Harness'
$directory = Join-Path $root ('matriz-{0}-{1:yyyy-MM-dd-HHmmss}' -f $Fase, (Get-Date))
New-Item -ItemType Directory -Path $directory | Out-Null
$matrix = [Collections.Generic.List[object]]::new()
dotnet build $project -c Release --nologo
if ($LASTEXITCODE -ne 0) { throw "Build do harness falhou ($LASTEXITCODE)." }

function Invoke-Cell($case, [string] $route, [string] $action, [string] $operation, [string] $version = '') {
    $log = Join-Path $directory "$($matrix.Count)-$($case.Class)-$route-$action.log"
    $arguments = @($action, $case.Id, $route, $log, '--source', $case.Source)
    if ($version) { $arguments += @('--version', $version) }
    if ($case.Scope -and $action -in 'install','upgrade') { $arguments += @('--scope', $case.Scope) }
    & dotnet run --project $project -c Release --no-build -- @arguments | Out-Host
    $code = $LASTEXITCODE
    $result = if (Test-Path -LiteralPath $log) {
        Select-String -LiteralPath $log -Pattern ' bruto=' | Select-Object -Last 1 -ExpandProperty Line
    }
    $matrix.Add([pscustomobject]@{
        Fase = $Fase; Commit = $revision; Operacao = $operation; Rota = $route; Classe = $case.Class; Id = $case.Id
        Fonte = $case.Source; Escopo = $case.Scope; Versao = $version; Exit = $code; ResultadoBruto = $result; Log = $log
    })
    return $code
}

function Add-Blocked($case, [string] $route, [string[]] $operations, [string] $reason) {
    foreach ($operation in $operations) {
        $matrix.Add([pscustomobject]@{
            Fase = $Fase; Commit = $revision; Operacao = $operation; Rota = $route; Classe = $case.Class; Id = $case.Id
            Fonte = $case.Source; Escopo = $case.Scope; Versao = ''; Exit = $null; ResultadoBruto = $reason; Log = $null
        })
    }
}

try {
    foreach ($case in $cases) {
        foreach ($route in 'com','cli') {
            if ((Invoke-Cell $case $route 'absent' 'pre-condição') -ne 0) {
                Add-Blocked $case $route @('install','list','upgrade','uninstall') 'Ausência inicial não confirmada. Caso ignorado.'
                continue
            }
            if ((Invoke-Cell $case $route 'install' 'install' $case.BaseVersion) -ne 0) {
                Add-Blocked $case $route @('list','upgrade','uninstall') 'Instalação de base falhou ou foi cancelada. Consulte o log.'
                continue
            }
            if ((Invoke-Cell $case $route 'present' 'list') -ne 0) {
                Add-Blocked $case $route @('upgrade','uninstall') 'A leitura não confirmou a instalação. Consulte o log.'
                continue
            }
            if ($case.BaseVersion) { [void](Invoke-Cell $case $route 'upgrade' 'upgrade') }
            else { Add-Blocked $case $route @('upgrade') 'O dado não fornece uma versão anterior instalável. Use um snapshot com oferta real de atualização.' }
            if ((Invoke-Cell $case $route 'uninstall' 'uninstall') -eq 0) {
                [void](Invoke-Cell $case $route 'absent' 'pós-condição')
            }
        }
    }
} finally {
    $path = Join-Path $directory 'matriz.csv'
    $matrix | Export-Csv -LiteralPath $path -NoTypeInformation
    Write-Host $path
}
