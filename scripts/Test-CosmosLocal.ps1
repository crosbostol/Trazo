# Windows only. No Azure identity, connection string or backup path is accepted.
[CmdletBinding()]
param([switch]$Scale, [switch]$CheckOnly)

$ErrorActionPreference = 'Stop'
$previousDotnet = $env:DOTNET_EXECUTABLE
$previousKey = $env:TRAZO_EMULATOR_KEY
$previousTelemetry = $env:DOTNET_CLI_TELEMETRY_OPTOUT
$previousUpdates = $env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE
$started = $false
Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    $env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
    $env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE = '1'
    $sdk = if (Test-Path 'artifacts/tooling/dotnet/dotnet.exe') {
        (Resolve-Path 'artifacts/tooling/dotnet/dotnet.exe').Path
    } else { (Get-Command dotnet -CommandType Application).Source }
    $env:DOTNET_EXECUTABLE = $sdk
    & $sdk restore tests/CosmosLocal --source "$HOME/.nuget/packages" -p:NuGetAudit=false -v:q
    if ($LASTEXITCODE) { throw 'Check the local NuGet cache.' }
    & $sdk build tests/CosmosLocal -c Release --no-restore -p:UseAppHost=false -v:q
    if ($LASTEXITCODE) { throw 'Build failed.' }
    & $sdk tests/CosmosLocal/bin/Release/net10.0/CosmosLocal.dll --check
    if ($LASTEXITCODE) { throw 'Local isolation checks failed.' }
    if ($CheckOnly) { return }

    $module = Join-Path $env:ProgramFiles 'Azure Cosmos DB Emulator\PSModules\Microsoft.Azure.CosmosDB.Emulator'
    if (!(Test-Path -LiteralPath $module)) { throw 'Install the Windows Cosmos DB emulator first.' }
    Import-Module $module
    if ((Get-CosmosDbEmulatorStatus) -ne 'Stopped') { throw 'Expected a stopped emulator. Existing session left untouched.' }
    $bytes = New-Object byte[] 64
    $rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
    try { $rng.GetBytes($bytes) } finally { $rng.Dispose() }
    $env:TRAZO_EMULATOR_KEY = [Convert]::ToBase64String($bytes)
    [Array]::Clear($bytes, 0, $bytes.Length)
    $data = (New-Item -ItemType Directory -Force -Path 'artifacts/cosmos-local/data').FullName
    Start-CosmosDbEmulator -DataPath $data -NoUI -NoTelemetry -NoFirewall -Key $env:TRAZO_EMULATOR_KEY -Port 8081
    $started = $true
    if ((Get-CosmosDbEmulatorStatus) -ne 'Running') { throw 'Emulator did not start.' }
    $options = @()
    if ($Scale) { $options += '--scale' }
    & node tests/cosmos-local.mjs @options
    if ($LASTEXITCODE) { throw 'Cosmos local integration failed.' }
}
finally {
    $env:TRAZO_EMULATOR_KEY = $previousKey
    $env:DOTNET_EXECUTABLE = $previousDotnet
    $env:DOTNET_CLI_TELEMETRY_OPTOUT = $previousTelemetry
    $env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE = $previousUpdates
    Pop-Location
    if ($started) {
        Stop-CosmosDbEmulator
        if ((Get-CosmosDbEmulatorStatus) -ne 'Stopped') { throw 'Check emulator shutdown.' }
    }
}
