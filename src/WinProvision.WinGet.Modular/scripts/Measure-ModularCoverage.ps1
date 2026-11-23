param(
    [Parameter(Mandatory)][string] $UpstreamRoot,
    [ValidateSet('Debug','Release')][string] $Configuration = 'Debug',
    [switch] $ComOnly
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$cliSource = Join-Path $UpstreamRoot 'src/AppInstallerCLICore'
$revision = '000f6b55151cb0f1afd2933bb54c62a4724b9ca8'

function Import-Engine($testProject, $adapter, $engine) {
    $bin = Join-Path $root "tests/$testProject/bin/$Configuration/net10.0-windows10.0.26100.0"
    foreach ($assembly in $adapter, $engine) {
        Add-Type -Path (Join-Path $bin "$assembly.dll")
    }
}

if ($ComOnly) {
    Add-Type -Path (Join-Path $root "Modules/WinGet.Com/bin/$Configuration/net10.0/WinProvision.Packages.Contracts.dll")
} else {
    Add-Type -Path (Join-Path $root "Modules/WinGet.Cli/bin/$Configuration/net10.0/WinProvision.Packages.Contracts.dll")
    Import-Engine 'WinProvision.Modules.WinGet.Cli.Tests' 'WinProvision.Adapters.WinGet.Cli.Process' 'WinProvision.Modules.WinGet.Cli'
    $cli = [WinProvision.Modules.WinGet.Cli.WinGetCliModule]::new(
        [WinProvision.Adapters.WinGet.Cli.Process.WinGetProcessAdapter]::new()).Descriptor.Operations
}
Import-Engine 'WinProvision.Modules.WinGet.Com.Tests' 'WinProvision.Adapters.WinGet.Com' 'WinProvision.Modules.WinGet.Com'
$comDescriptor = [WinProvision.Modules.WinGet.Com.WinGetComModule]::new(
    [WinProvision.Adapters.WinGet.Com.WinGetInProcessComApiAdapter]::new()).Descriptor
$com = $comDescriptor.Operations

$argumentSource = Get-Content -LiteralPath (Join-Path $cliSource 'Argument.cpp') -Raw
$arguments = @{}
foreach ($match in [regex]::Matches($argumentSource, 'case Execution::Args::Type::(\w+):[^\r\n]*\r?\n\s*return\s*\{\s*type,\s*"([^"]+)"_liv')) {
    $arguments[$match.Groups[1].Value] = $match.Groups[2].Value
}
$globals = @([regex]::Matches($argumentSource, 'args\.push_back\(ForType\(Args::Type::(\w+)\)\)') |
    ForEach-Object { $arguments[$_.Groups[1].Value] })
$commandRoot = Get-Content -LiteralPath (Join-Path $cliSource 'Commands/RootCommand.cpp') -Raw
$rootCommands = [regex]::Matches($commandRoot, 'std::make_unique<(\w+)Command>\(FullName\(\)\)') |
    ForEach-Object { $_.Groups[1].Value }
$commandNames = @{
    Dsc = 'Dscv3'
}
$actions = @{
    Source = 'Add Edit List Remove Reset Update Export'
    Settings = 'Set Reset Export'
    Pin = 'Add List Remove Reset'
    Configure = 'Show List Test Validate Export'
    Font = 'List'
    Dsc = 'package source user-settings-file admin-settings'
}
$commandFiles = @{}
Get-ChildItem -LiteralPath (Join-Path $cliSource 'Commands') -Filter '*.cpp' | ForEach-Object {
    $commandFiles[$_.BaseName] = $_.FullName
}
$commandFiles.ConfigureExportCommand = Join-Path $cliSource 'ConfigureExportCommand.cpp'

function Get-OfficialOptions($class, $parent) {
    $sourcePath = $commandFiles[$class]
    if (-not $sourcePath) { $sourcePath = $commandFiles[$parent] }
    if (-not $sourcePath) { throw "No upstream command source for $class" }
    $content = Get-Content -LiteralPath $sourcePath -Raw
    $method = [regex]::Match($content, "(?m)$class`::GetArguments\(\) const\s*\{([\s\S]*?)^    \}")
    $keys = [regex]::Matches($method.Groups[1].Value, '(?:Argument\s*\{|ForType\()(?:\s*)(?:Execution::)?Args::Type::(\w+)')
    foreach ($key in $keys) {
        $symbol = $key.Groups[1].Value
        if (-not $arguments.ContainsKey($symbol)) { throw "No canonical option for $class/$symbol" }
        $arguments[$symbol]
    }
}

function Get-CliRows {
    foreach ($name in $rootCommands) {
        $operation = if ($commandNames.ContainsKey($name)) { $commandNames[$name] } else { $name }
        if ($name -in 'Debug','Test') {
            [pscustomobject]@{ Function=$name; Option=$null; Present=$true; Dated=$false; Evidence='AICLI_DISABLE_TEST_HOOKS in RootCommand.cpp' }
            continue
        }
        $descriptor = $cli | Where-Object Operation -eq $operation
        $variants = @('')
        if ($actions.ContainsKey($name)) { $variants += $actions[$name].Split(' ') }
        foreach ($variant in $variants) {
            $item = if ($variant) { $descriptor.Actions | Where-Object Name -eq $variant } else { $descriptor }
            $function = ("$name $variant").Trim()
            [pscustomobject]@{ Function=$function; Option=$null; Present=($null -ne $item); Dated=($null -ne $item.SinceVersion) }
            $specific = if ($name -eq 'Dsc' -and $variant) {
                'get','set','test','export','schema','manifest','output'
            } elseif ($name -eq 'Dsc') {
                'manifest','output'
            } elseif ($variant) {
                Get-OfficialOptions ("$name${variant}Command") ("${name}Command")
            } else {
                Get-OfficialOptions ("${name}Command") ("${name}Command")
            }
            foreach ($option in @($globals + @($specific) | Sort-Object -Unique)) {
                $matched = $item.Options | Where-Object Name -eq $option
                [pscustomobject]@{ Function=$function; Option=$option; Present=($null -ne $matched); Dated=($null -ne $matched.SinceVersion) }
            }
        }
    }
    foreach ($name in 'Help','Info','Version') {
        $item = $cli | Where-Object Operation -eq $name
        [pscustomobject]@{ Function=$name; Option=$null; Present=($null -ne $item); Dated=($null -ne $item.SinceVersion) }
    }
}

$rows = if (!$ComOnly) { @(Get-CliRows) } else { @() }
$functions = @($rows | Where-Object { $null -eq $_.Option })
$options = @($rows | Where-Object { $null -ne $_.Option })
$codes = (Get-ChildItem -LiteralPath (Join-Path $root 'Modules/WinGet.Cli/Data') -Filter '*return-codes*.json' |
    Get-Content -Raw | ConvertFrom-Json).Entries
$officialCodes = Get-Content -LiteralPath (Join-Path $UpstreamRoot 'doc/windows/package-manager/winget/returnCodes.md') |
    ForEach-Object { if ($_ -match '^\|\s*0x[\da-f]+\s*\|\s*(-?\d+)\s*\|\s*(\w+)') { $Matches[2] } }
$idlEnums = @{}
foreach ($idlPath in 'src/Microsoft.Management.Deployment/PackageManager.idl',
    'src/Microsoft.Management.Configuration/Microsoft.Management.Configuration.idl') {
    $idl = Get-Content -LiteralPath (Join-Path $UpstreamRoot $idlPath) -Raw
    foreach ($enum in [regex]::Matches($idl, '(?m)^    enum (\w+)\s*\{([\s\S]*?)^    \}')) {
        $name = $enum.Groups[1].Value
        $idlEnums[$name] = @([regex]::Matches($enum.Groups[2].Value,
            '(?m)^[ \t]+(\w+)[ \t]*(?:=[ \t]*[^,\r\n]+)?[ \t]*,?[ \t]*(?://[^\r\n]*)?\r?$') |
            ForEach-Object { $_.Groups[1].Value })
    }
}
$mappingFile = Join-Path $root 'Modules/WinGet.Com/WinGetComStatusTables.g.cs'
$mapped = @([regex]::Matches((Get-Content -LiteralPath $mappingFile -Raw),
    'PackageApiStatusDomain\.(\w+), "([^"]+)"\) => PackageResultCategory\.\w+') | Where-Object {
        $domain = $_.Groups[1].Value
        $enumName = if ($idlEnums.ContainsKey($domain)) { $domain } else { $domain + 'Status' }
        $_.Groups[2].Value -in $idlEnums[$enumName]
    })
$allEnumValues = ($idlEnums.Values | ForEach-Object Count | Measure-Object -Sum).Sum

# Output statuses are the values returned by operation result classes. Progress,
# metadata and comparisons are auxiliary. User-selectable enums are input options.
$statusEnums = @('ConnectResultStatus','FindPackagesResultStatus','InstallResultStatus',
    'UninstallResultStatus','RepairResultStatus','DownloadResultStatus','CheckInstalledStatusResultStatus',
    'RefreshPackageCatalogStatus','AddPackageCatalogStatus','RemovePackageCatalogStatus','EditPackageCatalogStatus',
    'ConfigurationTestResult')
$optionEnums = @('PackageCatalogTrustLevel','PackageVersionMetadataField','PackageInstallerType',
    'InstalledStatusType','CompositeSearchBehavior','PackageFieldMatchOption','PackageMatchField',
    'AuthenticationMode','PredefinedPackageCatalog','LocalPackageCatalog','PackageInstallScope','PackageInstallMode',
    'PackageUninstallMode','PackageUninstallScope','WindowsPlatform','PackageRepairMode','PackageRepairScope',
    'ConfigurationUnitDetailFlags','SecurityContext','ConfigurationUnitIntent','DiagnosticLevel','ApplyConfigurationSetFlags')
foreach ($enumName in $statusEnums + $optionEnums) {
    if (-not $idlEnums.ContainsKey($enumName)) { throw "Missing enum in pinned IDLs: $enumName" }
}
$statusValues = ($statusEnums | ForEach-Object { $idlEnums[$_].Count } | Measure-Object -Sum).Sum
$optionValues = ($optionEnums | ForEach-Object { $idlEnums[$_].Count } | Measure-Object -Sum).Sum
$otherValues = $allEnumValues - $statusValues - $optionValues

$deploymentPath = 'src/Microsoft.Management.Deployment/PackageManager.idl'
$deploymentIdl = Get-Content -LiteralPath (Join-Path $UpstreamRoot $deploymentPath) -Raw
$installIdl = [regex]::Match($deploymentIdl, '(?m)^    runtimeclass InstallOptions\s*\{([\s\S]*?)^    \}')
if (-not $installIdl.Success) { throw 'InstallOptions not found in Deployment IDL.' }
$properties = @([regex]::Matches($installIdl.Groups[1].Value,
    '(?m)^ {8,12}[\w.<>, ]+ (\w+)\s*(?:;|\{ get; \};)') | ForEach-Object { $_.Groups[1].Value })
$installNames = @{
    PackageVersionId = 'version'
    AuthenticationArguments = 'authentication-mode'
    PreferredInstallLocation = 'location'
    PackageInstallScope = 'scope'
    PackageInstallMode = 'install-mode'
    LogOutputPath = 'log'
    AllowHashMismatch = 'allow-hash-mismatch'
    ReplacementInstallerArguments = 'replacement-installer-arguments'
    CorrelationData = 'correlation-data'
    AdditionalPackageCatalogArguments = 'additional-package-catalog-arguments'
    AllowedArchitectures = 'architecture'
    AllowUpgradeToUnknownVersion = 'allow-upgrade-to-unknown-version'
    Force = 'force'
    AdditionalInstallerArguments = 'additional-installer-arguments'
    AcceptPackageAgreements = 'accept-package-agreements'
    BypassIsStoreClientBlockedPolicyCheck = 'bypass-store-client-blocked-policy-check'
    SkipDependencies = 'skip-dependencies'
    InstallerType = 'installer-type'
}
$installDescriptor = $com | Where-Object Operation -eq Install
$presentInstallProperties = @($properties | Where-Object { $installNames[$_] -in $installDescriptor.Options.Name })
$contractInstallProperties = @($presentInstallProperties | Where-Object {
    ($installDescriptor.Options | Where-Object Name -eq $installNames[$_]).NativeContractVersion
})

$optionBindings = Get-Content -LiteralPath (Join-Path $root 'Modules/WinGet.Com/WinGetComOptionValues.g.cs') -Raw
$enumCoverage = @{}
foreach ($row in [regex]::Matches($optionBindings, '(?m)\(PackageOperation\.(\w+), (null|"[^"]+"), "([^"]+)"\) => .*// (\w+)')) {
    $operation = $com | Where-Object Operation -eq $row.Groups[1].Value
    $actionName = $row.Groups[2].Value
    $actionDescriptor = if ($actionName -eq 'null') { $operation } else {
        $operation.Actions | Where-Object Name -eq $actionName.Trim('"')
    }
    $option = @($actionDescriptor.Options) + @($actionDescriptor.Options | ForEach-Object Members) | Where-Object Name -eq $row.Groups[3].Value
    $enumName = $row.Groups[4].Value
    $valueSet = @($option.AllowedValues | Where-Object { $_ -cin $idlEnums[$enumName] })
    $enumCoverage[$enumName] = @($enumCoverage[$enumName] + $valueSet | Sort-Object -Unique)
}
$coveredInputValues = ($optionEnums | ForEach-Object { @($enumCoverage[$_] | Where-Object { $_ }).Count } | Measure-Object -Sum).Sum
# Count distinct callable names per IDL type; overloads share a slot.
$callableMembers = @{}
$optionProperties = @{}
foreach ($path in 'src/Microsoft.Management.Deployment/PackageManager.idl',
    'src/Microsoft.Management.Configuration/Microsoft.Management.Configuration.idl') {
    $inputIdl = Get-Content -LiteralPath (Join-Path $UpstreamRoot $path) -Raw
    foreach ($type in [regex]::Matches($inputIdl, '(?m)^    (?:runtimeclass|interface) (\w+)[^\r\n]*\r?\n    \{([\s\S]*?)^    \}')) {
        $typeName = $type.Groups[1].Value
        $body = $type.Groups[2].Value
        $callableMembers[$typeName] = @([regex]::Matches($body,
            '(?m)^ {8,16}[\w.<>, ]+ (\w+)\([^\r\n]*\);') |
            ForEach-Object { $_.Groups[1].Value } | Sort-Object -Unique)
        if ($typeName -match '(Options|Arguments|Filter)$') {
            $optionProperties[$typeName] = @([regex]::Matches($body,
                '(?m)^ {8,16}[\w.<>, ]+ (\w+)\s*(?:;|\{ get; \};)') |
                ForEach-Object { $_.Groups[1].Value } | Sort-Object -Unique)
        }
    }
}
$functionBindings = @(
    'Search::PackageCatalog.FindPackagesAsync',
    'Search:find:PackageCatalog.FindPackages',
    'Search:composite:PackageManager.CreateCompositePackageCatalog',
    'List::PackageManager.GetLocalPackageCatalog',
    'Show:installer:PackageVersionInfo.GetApplicableInstaller',
    'Show:has-installer:PackageVersionInfo.HasApplicableInstaller',
    'Show:metadata:PackageVersionInfo.GetMetadata',
    'Show:catalog-metadata:PackageVersionInfo.GetCatalogPackageMetadata',
    'Show:compare-version:PackageVersionInfo.CompareToVersion',
    'Show:installed-status:CatalogPackage.CheckInstalledStatusAsync',
    'Show:installed-status-sync:CatalogPackage.CheckInstalledStatus',
    'Show:version-info:CatalogPackage.GetPackageVersionInfo',
    'Show:install-progress:PackageManager.GetInstallProgress',
    'Show:uninstall-progress:PackageManager.GetUninstallProgress',
    'Show:download-progress:PackageManager.GetDownloadProgress',
    'Settings:set:PackageManagerSettings.SetCallerIdentifier=caller-identifier',
    'Settings:set:PackageManagerSettings.SetStateIdentifier=state-identifier',
    'Settings:set:PackageManagerSettings.SetUserSettings=user-settings',
    'Source:list:PackageManager.GetPackageCatalogs',
    'Source:connect:PackageCatalogReference.Connect',
    'Source:connect-async:PackageCatalogReference.ConnectAsync',
    'Source:by-name:PackageManager.GetPackageCatalogByName',
    'Source:predefined:PackageManager.GetPredefinedPackageCatalog',
    'Source:add:PackageManager.AddPackageCatalogAsync',
    'Source:remove:PackageManager.RemovePackageCatalogAsync',
    'Source:edit:PackageManager.EditPackageCatalog',
    'Source:update:PackageCatalogReference.RefreshPackageCatalogAsync',
    'Install::PackageManager.InstallPackageAsync',
    'Upgrade::PackageManager.UpgradePackageAsync',
    'Uninstall::PackageManager.UninstallPackageAsync',
    'Repair::PackageManager.RepairPackageAsync',
    'Download::PackageManager.DownloadPackageAsync',
    'Configure:unit-details:ConfigurationProcessor.GetUnitDetailsAsync',
    'Configure:unit-details:ConfigurationProcessor.GetUnitDetails=synchronous',
    'Configure:unit-settings:ConfigurationProcessor.GetUnitSettingsAsync',
    'Configure:unit-settings:ConfigurationProcessor.GetUnitSettings=synchronous',
    'Configure:all-unit-settings:ConfigurationProcessor.GetAllUnitSettingsAsync',
    'Configure:all-unit-settings:ConfigurationProcessor.GetAllUnitSettings=synchronous',
    'Configure:apply-unit:ConfigurationProcessor.ApplyUnitAsync',
    'Configure:apply-unit:ConfigurationProcessor.ApplyUnit=synchronous',
    'Configure:test-unit:ConfigurationProcessor.TestUnitAsync',
    'Configure:test-unit:ConfigurationProcessor.TestUnit=synchronous',
    'Configure:create-parameter:IConfigurationStatics2.CreateConfigurationParameter',
    'Configure:create-discovery-options:IConfigurationStatics3.CreateFindUnitProcessorsOptions',
    'Configure:provider-unit:IConfigurationSetProcessor.CreateUnitProcessor',
    'Configure:provider-unit-details:IConfigurationSetProcessor.GetUnitProcessorDetails',
    'Configure:provider-apply:IConfigurationUnitProcessor.ApplySettings',
    'Configure:provider-test:IConfigurationUnitProcessor.TestSettings',
    'Configure:provider-get:IConfigurationUnitProcessor.GetSettings',
    'Configure:provider-get-all:IGetAllSettingsConfigurationUnitProcessor.GetAllSettings',
    'Configure:provider-get-units:IGetAllUnitsConfigurationUnitProcessor.GetAllUnits',
    'Configure:provider-discover:IFindUnitProcessorsSetProcessor.FindUnitProcessors',
    'Configure:provider-apply-group:IConfigurationGroupProcessor.ApplyGroupSettingsAsync',
    'Configure:provider-test-group:IConfigurationGroupProcessor.TestGroupSettingsAsync',
    'Configure:provider-set:IConfigurationSetProcessorFactory.CreateSetProcessor',
    'Configure:create-set:IConfigurationStatics.CreateConfigurationSet',
    'Configure:create-unit:IConfigurationStatics.CreateConfigurationUnit',
    'Configure:create-processor:IConfigurationStatics.CreateConfigurationProcessor',
    'Configure:create-factory:IConfigurationStatics.CreateConfigurationSetProcessorFactoryAsync',
    'Configure:ensure-available:IConfigurationStatics.EnsureConfigurationAvailableAsync',
    'Configure:open:ConfigurationProcessor.OpenConfigurationSetAsync',
    'Configure:serialize-set:ConfigurationSet.Serialize',
    'Configure:copy-unit:ConfigurationUnit.Copy',
    'Configure:unit-environments:ConfigurationSet.GetUnitEnvironments',
    'Configure:remove-history:ConfigurationSet.Remove',
    'Configure:open:ConfigurationProcessor.OpenConfigurationSet=synchronous',
    'Configure:history:ConfigurationProcessor.GetConfigurationHistoryAsync',
    'Configure:history:ConfigurationProcessor.GetConfigurationHistory=synchronous',
    'Configure:details:ConfigurationProcessor.GetSetDetailsAsync',
    'Configure:details:ConfigurationProcessor.GetSetDetails=synchronous',
    'Configure:apply:ConfigurationProcessor.ApplySetAsync',
    'Configure:apply:ConfigurationProcessor.ApplySet=synchronous',
    'Configure:test:ConfigurationProcessor.TestSetAsync',
    'Configure:test:ConfigurationProcessor.TestSet=synchronous',
    'Configure:conflicts:ConfigurationProcessor.CheckForConflictsAsync',
    'Configure:conflicts:ConfigurationProcessor.CheckForConflicts=synchronous',
    'Configure:discover:ConfigurationProcessor.FindUnitProcessorsAsync',
    'Configure:discover:ConfigurationProcessor.FindUnitProcessors=synchronous',
    'Configure:units:ConfigurationProcessor.GetAllUnitsAsync',
    'Configure:units:ConfigurationProcessor.GetAllUnits=synchronous'
)
$verifiedFunctionBindings = @($functionBindings | Where-Object {
    $operationName, $actionName, $member = $_.Split(':')
    $member, $requiredOption = $member.Split('=')
    $typeName, $method = $member.Split('.')
    $descriptor = $com | Where-Object Operation -eq $operationName
    $action = $descriptor.Actions | Where-Object Name -eq $actionName
    $method -cin $callableMembers[$typeName] -and $descriptor -and (!$actionName -or $action) -and (!$requiredOption -or $requiredOption -in $action.Options.Name)
})
$bindingCount = $verifiedFunctionBindings.Count
$coveredMethods = @($verifiedFunctionBindings | ForEach-Object { (($_ -split ':' )[-1] -split '=')[0] })
$methodCount = ($callableMembers.Values | ForEach-Object Count | Measure-Object -Sum).Sum
$optionPropertyCount = ($optionProperties.Values | ForEach-Object Count | Measure-Object -Sum).Sum

$propertyBindings = @{
    CreateCompositePackageCatalogOptions = @('Search:composite:Catalogs=catalog','Search:composite:CompositeSearchBehavior=composite-search-behavior','Search:composite:InstalledScope=installed-scope')
    AuthenticationArguments = @('Install::AuthenticationAccount=authentication-account','Install::AuthenticationMode=authentication-mode')
    PackageMatchFilter = @('Search::Field=field','Search::Option=match','Search::Value=value')
    FindPackagesOptions = @('Search::Selectors=selectors','Search::Filters=filters','Search::ResultLimit=result-limit')
    UninstallOptions = @('Uninstall::PackageVersionId=version','Uninstall::PackageUninstallScope=scope','Uninstall::PackageUninstallMode=uninstall-mode',
        'Uninstall::LogOutputPath=log','Uninstall::CorrelationData=correlation-data','Uninstall::Force=force')
    RepairOptions = @('Repair::PackageVersionId=version','Repair::AuthenticationArguments=authentication-mode','Repair::PackageRepairScope=scope','Repair::PackageRepairMode=repair-mode',
        'Repair::LogOutputPath=log','Repair::CorrelationData=correlation-data','Repair::Force=force',
        'Repair::AcceptPackageAgreements=accept-package-agreements','Repair::AllowHashMismatch=allow-hash-mismatch',
        'Repair::BypassIsStoreClientBlockedPolicyCheck=bypass-store-client-blocked-policy-check')
    DownloadOptions = @('Download::PackageVersionId=version','Download::AuthenticationArguments=authentication-mode','Download::Scope=scope','Download::InstallerType=installer-type','Download::Architecture=architecture',
        'Download::Locale=locale','Download::DownloadDirectory=download-directory','Download::AllowHashMismatch=allow-hash-mismatch',
        'Download::SkipDependencies=skip-dependencies','Download::AcceptPackageAgreements=accept-package-agreements',
        'Download::CorrelationData=correlation-data','Download::SkipMicrosoftStoreLicense=skip-microsoft-store-license',
        'Download::Platform=platform','Download::TargetOSVersion=target-os-version')
    AddPackageCatalogOptions = @('Source:add:Name=name','Source:add:SourceUri=uri','Source:add:Type=type','Source:add:TrustLevel=trust-level',
        'Source:add:CustomHeader=header','Source:add:Explicit=explicit','Source:add:Priority=priority')
    RemovePackageCatalogOptions = @('Source:remove:Name=name','Source:remove:PreserveData=preserve-data')
    EditPackageCatalogOptions = @('Source:edit:Name=name','Source:edit:Explicit=explicit','Source:edit:Priority=priority')
    FindUnitProcessorsOptions = @('Configure:discover:UnitDetailFlags=unit-detail-flags','Configure:discover:SearchPaths=search-paths',
        'Configure:discover:SearchPathsExclusive=search-paths-exclusive')
}
$coveredProperties = @($presentInstallProperties | ForEach-Object { "InstallOptions.$_" })
$datedProperties = @($contractInstallProperties | ForEach-Object { "InstallOptions.$_" })
foreach ($className in $propertyBindings.Keys) {
    foreach ($binding in $propertyBindings[$className]) {
        $operationName, $actionName, $propertyBinding = $binding.Split(':')
        $property, $optionName = $propertyBinding.Split('=')
        $descriptor = $com | Where-Object Operation -eq $operationName
        if ($actionName) { $descriptor = $descriptor.Actions | Where-Object Name -eq $actionName }
        $declaredOptions = @($descriptor.Options) + @($descriptor.Options | ForEach-Object Members)
        if ($property -cin $optionProperties[$className] -and $optionName -in $declaredOptions.Name) {
            $coveredProperties += "$className.$property"
            $option = $declaredOptions | Where-Object Name -eq $optionName | Select-Object -First 1
            $nativeContractRevision = if ($className -eq 'AuthenticationArguments') { $option.NativeDeclaringContractVersion } else { $option.NativeContractVersion }
            if ($nativeContractRevision) { $datedProperties += "$className.$property" }
        }
    }
}

$coreTests = Get-Content -LiteralPath (Join-Path $root 'tests/WinProvision.Orchestration.Packages.Tests/PackageCoordinatorTests.cs') -Raw
# The flows below are the D3/D4/D6 acceptance cases, not the number of xUnit invocations.
$fallback = 'Fallback_rechecks_privilege_and_each_registration_is_attempted_at_most_once'
$privilege = 'Most_specific_privilege_decision_wins'
$flows = [ordered]@{
    SelectByCapability = 'A_registration_without_operation_capability_is_skipped_before_execution'
    SkipUnsupportedRegistration = 'Unsupported_option_skips_registration_without_execution'
    RejectNewerOption = 'Version_policy_rejects_an_option_introduced_after_the_engine'
    FallbackRead = $fallback
    FallbackMutationBeforeStart = $fallback
    NoFallbackWhenStartUnknown = $fallback
    NoFallbackOnOperationResult = $fallback
    OneAttemptPerEngine = $fallback
    ElevationBeforeStart = 'Required_privilege_is_requested_before_execution'
    OneElevatedResubmission = 'Privilege_failure_after_normal_execution_gets_one_elevated_attempt'
    NoRepeatOfElevatedRequest = 'A_failed_elevated_execution_is_never_submitted_twice'
    NoResubmissionWhenStartUnknown = 'Privilege_failure_with_unknown_start_does_not_request_elevation_again'
    ReevaluateAfterFallback = $fallback
    SerializeMutations = 'Configured_mutation_policy_serializes_state_changes'
    PrivilegePrecedence = $privilege
    EveryPrivilegeDecisionRow = $privilege
}
$tableFlows = @($flows.Keys | Where-Object {
    $method = $flows[$_]
    $method -and $coreTests -match ('(?ms)\[Theory\](?:(?!\[Fact\]|\[Theory\]).)*?public async Task ' + [regex]::Escape($method) + '\(')
})

. (Join-Path $PSScriptRoot 'Get-WinGetComIdlSurface.ps1')
$surface = @(Get-WinGetComIdlSurface $UpstreamRoot)
$bindings = @{}
foreach ($binding in $comDescriptor.NativeMembers) {
    $key = "$($binding.Kind):$($binding.DeclaringType).$($binding.Signature)"
    if ($bindings.ContainsKey($key)) { throw "Duplicate COM descriptor binding: $key" }
    $bindings[$key] = $binding
}
function Get-MissingComMembers($kind) {
    foreach ($item in $surface | Where-Object Kind -eq $kind) {
        $binding = $bindings["${kind}:$($item.Key)"]
        if (!$binding -or $binding.ValueType -cne $item.ValueType -or
            ($binding.ReturnEnums -join ',') -cne ($item.ReturnEnums -join ',')) {
            $item.Key
        }
    }
}
$missingEvents = @(Get-MissingComMembers Event | Sort-Object)
$missingOutputs = @(Get-MissingComMembers ReadProperty | Sort-Object)
$missingOverloads = @(Get-MissingComMembers Overload | Sort-Object)
function Get-ComFraction($kind, $missing) {
    $total = @($surface | Where-Object Kind -eq $kind).Count
    "$($total - $missing.Count)/$total"
}
$output = [ordered]@{
    ComEventsInDescriptors = Get-ComFraction Event $missingEvents
    ComOutputPropertiesInDescriptors = Get-ComFraction ReadProperty $missingOutputs
    ComOverloadSignaturesInDescriptors = Get-ComFraction Overload $missingOverloads
    ComMissingEvents = $missingEvents
    ComMissingOutputProperties = $missingOutputs
    ComMissingOverloadSignatures = $missingOverloads
    Revision = $revision
    CliFunctions = "$(@($functions | Where-Object Present).Count)/$($functions.Count)"
    CliOptionsAndActions = "$(@($options | Where-Object Present).Count + @($functions | Where-Object { $_.Present -and $_.Function.Contains(' ') }).Count)/$($options.Count + @($functions | Where-Object { $_.Function.Contains(' ') }).Count)"
    CliDatedOptions = "$(@($options | Where-Object Dated).Count)/$($options.Count)"
    CliClassifiedCodes = "$(@($codes | Where-Object { $_.Symbol -in $officialCodes -and $_.Category -and $_.Category -ne 'Unknown' }).Count)/$($officialCodes.Count)"
    CliKnownStage = "$(@($codes | Where-Object { $_.StageSource -and $_.StageSymbol -and $_.OperationStarted -in 0,1 }).Count)/$($officialCodes.Count)"
    CliFunctionAndStage = "$(@($codes | Where-Object { $_.StageSource -and $_.StageSymbol -and $_.Operations -and $_.OperationStarted -in 0,1 }).Count)/$($officialCodes.Count)"
    CliMissing = @($rows | Where-Object { -not $_.Present })
    ComClassifiedStatusValues = "$($mapped.Count)/$statusValues"
    ComEnumGroups = @{ Status=$statusValues; OptionOrFilter=$optionValues; Auxiliary=$otherValues }
    ComFunctionsWithVerifiedDescriptorBinding = "$bindingCount/$methodCount"
    ComVerifiedOptionPropertiesLowerBound = "$($coveredProperties.Count)/$optionPropertyCount"
    ComInputValuesInDescriptors = "$coveredInputValues/$optionValues"
    ComInstallOptions = "$($presentInstallProperties.Count)/$($properties.Count)"
    ComAllOptionsWithRecordedNativeContract = "$($datedProperties.Count)/$optionPropertyCount"
    ComInstallNativeContractVersions = "$($contractInstallProperties.Count)/$($properties.Count)"
    CoreTableFlows = "$($tableFlows.Count)/$($flows.Count)"
    CoreMissingTableFlows = @($flows.Keys | Where-Object { $_ -notin $tableFlows })
    ComMissingMethods = @(foreach ($type in ($callableMembers.Keys | Sort-Object)) {
        foreach ($member in $callableMembers[$type]) {
            if ("$type.$member" -notin $coveredMethods) { "$type.$member" }
        }
    })
    ComMissingOptionProperties = @(foreach ($type in ($optionProperties.Keys | Sort-Object)) {
        foreach ($member in $optionProperties[$type]) {
            if ("$type.$member" -notin $coveredProperties) { "$type.$member" }
        }
    })
    ComMissingOptionRevisions = @(foreach ($type in ($optionProperties.Keys | Sort-Object)) {
        foreach ($member in $optionProperties[$type]) {
            if ("$type.$member" -notin $datedProperties) { "$type.$member" }
        }
    })
    ComMissingInputValues = @(foreach ($type in ($optionEnums | Sort-Object)) {
        foreach ($member in $idlEnums[$type]) {
            if ($member -cnotin $enumCoverage[$type]) { "$type.$member" }
        }
    })
    ComDescriptorFunctions = @($com | ForEach-Object { $_.Operation.ToString() })
}
if ($ComOnly) { foreach ($key in @($output.Keys | Where-Object { $_ -like 'Cli*' })) { $output.Remove($key) } }
$output | ConvertTo-Json -Depth 6
