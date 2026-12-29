# Windows only. No Azure identity, connection string or backup path is accepted.
[CmdletBinding()]
param([switch]$FitScale, [switch]$Scale, [switch]$CheckOnly)

$ErrorActionPreference = 'Stop'
$previousDotnet = $env:DOTNET_EXECUTABLE
$previousKey = $env:TRAZO_EMULATOR_KEY
$previousTelemetry = $env:DOTNET_CLI_TELEMETRY_OPTOUT
$previousUpdates = $env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE
$emulator = $null
function Test-TrazoEmulatorPort {
    $probe = New-Object System.Net.Sockets.TcpClient
    try {
        $task = $probe.ConnectAsync('127.0.0.1', 8081)
        return ($task.Wait(500) -and $probe.Connected)
    } catch { return $false } finally { $probe.Dispose() }
}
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

    $exe = Join-Path $env:ProgramFiles 'Azure Cosmos DB Emulator\Microsoft.Azure.Cosmos.Emulator.exe'
    if (!(Test-Path -LiteralPath $exe)) { throw 'Install the Windows Cosmos DB emulator first.' }
    $signature = Get-AuthenticodeSignature -LiteralPath $exe
    if ($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Subject -notlike 'CN=Microsoft Corporation,*') {
        throw 'Expected a signed Microsoft emulator.'
    }
    if ((Get-Process -Name Microsoft.Azure.Cosmos.Emulator,CosmosDB.Emulator -ErrorAction SilentlyContinue) -or
        (Test-TrazoEmulatorPort)) { throw 'Existing emulator or occupied port. Session left untouched.' }
    $bytes = New-Object byte[] 64
    $rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
    try { $rng.GetBytes($bytes) } finally { $rng.Dispose() }
    $env:TRAZO_EMULATOR_KEY = [Convert]::ToBase64String($bytes)
    [Array]::Clear($bytes, 0, $bytes.Length)
    $data = (New-Item -ItemType Directory -Force -Path 'artifacts/cosmos-local/data').FullName
    # Only elevate the signed emulator. Its status command also triggers UAC, so use local readiness instead.
    $parameters = @('/NoExplorer','/NoUI','/NoTelemetry','/NoFirewall','/Port=8081',
        ('/DataPath="{0}"' -f $data), ('/Key={0}' -f $env:TRAZO_EMULATOR_KEY))
    $emulator = Start-Process -FilePath $exe -ArgumentList $parameters -WindowStyle Hidden -Verb RunAs -PassThru
    $limit = (Get-Date).AddMinutes(3)
    do {
        if ($emulator.HasExited) { throw "Emulator exited with code $($emulator.ExitCode)." }
        if ((Get-Date) -gt $limit) { throw 'Emulator startup timeout.' }
        Start-Sleep -Seconds 2
    } until (Test-TrazoEmulatorPort)
    $options = @()
    if ($FitScale) { $options += '--fit-scale' }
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
    if ($emulator -and !$emulator.HasExited) {
        Start-Process -FilePath $exe -ArgumentList '/Shutdown' -WindowStyle Hidden -Verb RunAs -Wait
        if (!$emulator.WaitForExit(60000) -or (Test-TrazoEmulatorPort)) { throw 'Check emulator shutdown.' }
        Write-Output 'PASS emulator stopped'
    }
}
