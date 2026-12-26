<#
.SYNOPSIS
Deletes the whole development database and fills a new one with the test data. DEVELOPMENT ONLY.

.DESCRIPTION
Works on the running Compose stack of this repo (docker-compose.yml). Everything in Sergin_DB is lost: devices, users, roles,
translations and messages, those added by hand included. Keycloak keeps its logins. After a change of the seed or the settings,
start the stack with "up -d --build" first: the hosts read their settings from their images.
CLAUDE.md in this folder describes the data.

.PARAMETER Force
Does not ask for confirmation.

.PARAMETER TimeoutSeconds
How long to wait for each of the app and the Connector.
#>
[CmdletBinding()]
param(
    [switch] $Force,
    [ValidateRange(1, 3600)] [int] $TimeoutSeconds = 300
)

Set-StrictMode -Version Latest
# Not Stop: Windows PowerShell turns what docker writes to stderr into errors. Every call checks the exit code instead.
$ErrorActionPreference = 'Continue'

$databaseContainer = 'Sergin.Database'
$appContainer = 'Sergin.MeterMinder.Hosts-All'
$connectorContainer = 'Sergin.Connector'
$simulatorContainer = 'Sergin.DeviceSimulator'
$database = 'Sergin_DB'
$seedFolder = Join-Path $PSScriptRoot '.files\seed'
$appUrl = 'http://localhost:5002/'

$devices = 1020
$metersBehindDcus = 800
$devicesExpectingFirmware = 364

function Stop-Reset([string] $Message) {
    Write-Host "Reset failed: $Message" -ForegroundColor Red
    exit 1
}

function Invoke-Docker([string] $Failure, [string[]] $Arguments) {
    # Windows PowerShell drops the double quotes inside an argument unless they are escaped; PowerShell 7.3 passes them on.
    if ($PSVersionTable.PSVersion -lt [version] "7.3") {
        $Arguments = $Arguments -replace '"', '\"'
    }

    $output = & docker @Arguments 2>&1 | ForEach-Object { "$_" }
    if ($LASTEXITCODE -ne 0) {
        Stop-Reset "$Failure`n$($output -join "`n")"
    }

    return $output
}

# One value from the database, over the container's local socket, so no password is needed here.
function Get-Value([string] $Sql, [string] $In = $database) {
    return (Invoke-Docker 'a query failed.' @('exec', $databaseContainer, 'psql', '-U', 'postgres', '-d', $In, '-v', 'ON_ERROR_STOP=1', '-Atc', $Sql)) -join "`n"
}

# The file is copied and run inside the container: a PowerShell pipe would damage the Persian texts.
function Invoke-Seed([string] $File) {
    Invoke-Docker "could not copy $File." @('cp', (Join-Path $seedFolder $File), "${databaseContainer}:/tmp/$File") | Out-Null
    return Invoke-Docker "$File failed." @('exec', $databaseContainer, 'psql', '-q', '-U', 'postgres', '-d', $database, '-v', 'ON_ERROR_STOP=1', '-f', "/tmp/$File")
}

# Returns the seconds it took.
function Wait-Until([string] $What, [scriptblock] $Test) {
    $watch = [System.Diagnostics.Stopwatch]::StartNew()
    while (-not (& $Test)) {
        if ($watch.Elapsed.TotalSeconds -ge $TimeoutSeconds) {
            Stop-Reset "gave up after $TimeoutSeconds s waiting for $What The database is incomplete: solve this, then run the script again."
        }

        Start-Sleep -Seconds 2
    }

    return [int] $watch.Elapsed.TotalSeconds
}

# 1. The right stack, complete, before anything is deleted.
$endpoint = "$env:DOCKER_HOST"
if (-not $endpoint) {
    $endpoint = "$(Invoke-Docker 'Docker does not answer. Is Docker Desktop running?' @('context', 'inspect', '--format', '{{.Endpoints.docker.Host}}'))"
}

if ($endpoint -notmatch '^(npipe|unix)://') {
    Stop-Reset "Docker points at $endpoint. This script only works on this machine's Docker."
}

$projects = @()
foreach ($container in $databaseContainer, $appContainer, $connectorContainer, $simulatorContainer) {
    $projects += Invoke-Docker "the container $container does not exist. Start the whole stack first: docker compose -f docker-compose/docker-compose.yml up -d --build" `
        @('inspect', '--type', 'container', '--format', '{{index .Config.Labels "com.docker.compose.project"}}', $container)
}

$project = @($projects | Select-Object -Unique)
if ($project.Count -ne 1 -or -not $project[0]) {
    Stop-Reset "the containers do not belong to one Compose project: $($project -join ', ')."
}

if ((Invoke-Docker 'could not inspect the database.' @('inspect', '--format', '{{.State.Running}}', $databaseContainer)) -ne 'true') {
    Stop-Reset "$databaseContainer is not running."
}

Write-Host "This deletes the database $database of the Compose project '$($project[0])', with everything added by hand:"
Write-Host 'devices, users, roles, translations and messages. Keycloak logins stay.'
if (-not $Force) {
    # A prompt that fails, as under -NonInteractive, must stop here: PowerShell would skip the whole statement and go on.
    try {
        $answer = Read-Host 'Type reset to go on' -ErrorAction Stop
    }
    catch {
        Stop-Reset 'cannot ask for confirmation here. Nothing was changed. Use -Force to skip the question.'
    }

    if ($answer -ne 'reset') {
        Write-Host 'Nothing was changed.'
        exit 1
    }
}

# 2. A new, empty database.
Write-Host 'Recreating the database...'
Invoke-Docker 'could not stop the hosts.' @('stop', $simulatorContainer, $connectorContainer, $appContainer) | Out-Null
Get-Value "DROP DATABASE IF EXISTS ""$database"" WITH (FORCE)" -In 'postgres' | Out-Null
Get-Value "CREATE DATABASE ""$database""" -In 'postgres' | Out-Null

# 3. The app answers only after its migrations.
Write-Host 'Starting the app, which applies the migrations...'
Invoke-Docker 'could not start the app.' @('start', $appContainer) | Out-Null
$seconds = Wait-Until "the app at $appUrl. See: docker logs $appContainer." {
    (& curl.exe -s -o NUL -m 5 -w '%{http_code}' $appUrl) -in '200', '302'
}
Write-Host "The app is up after $seconds s."

# 4. The data. The Connector is still stopped: its DevSeed needs the devices.
Write-Host 'Seeding...'
Invoke-Seed 'dev-seed.sql' | Out-Null
Invoke-Seed 'dev-seed-users.sql' | Out-Null

# 5. The Connector opens a profile for each device, with the keys that SQL cannot write.
Write-Host "Starting the Connector, which opens $devices device profiles..."
Invoke-Docker 'could not start the Connector.' @('start', $connectorContainer) | Out-Null
$seconds = Wait-Until "the Connector to open $devices device profiles. Its image may be older than the settings (up -d --build). See: docker logs $connectorContainer." {
    (Get-Value 'SELECT count(*) || '','' || count(gateway_physical_address) FROM cn.device_profile WHERE deleted_at_utc IS NULL') -eq "$devices,$metersBehindDcus"
}
Write-Host "The profiles are open after $seconds s."

# Again: the expected firmware of the profiles, which exist only now.
$counts = Invoke-Seed 'dev-seed.sql'

# 6. The two sides agree.
$unmatched = Get-Value ('SELECT count(*) FROM (SELECT id FROM dm.device WHERE deleted_at_utc IS NULL) d ' +
    'FULL JOIN (SELECT device_id FROM cn.device_profile WHERE deleted_at_utc IS NULL) p ON p.device_id = d.id WHERE d.id IS NULL OR p.device_id IS NULL')
if ($unmatched -ne '0') {
    Stop-Reset "$unmatched devices or device profiles have no counterpart. The Connector's settings and dev-seed.sql name different devices."
}

$expecting = Get-Value 'SELECT count(*) FROM cn.device_profile WHERE deleted_at_utc IS NULL AND expected_firmware_id IS NOT NULL'
if ($expecting -ne "$devicesExpectingFirmware") {
    Stop-Reset "$expecting device profiles expect a firmware instead of $devicesExpectingFirmware."
}

# 7. The fleet.
Invoke-Docker 'could not start the simulator.' @('start', $simulatorContainer) | Out-Null
$counts | Write-Host
Write-Host "Done. The devices connect in the next minute. Sign in at $appUrl, for example as admin.root (password admin.root)." -ForegroundColor Green
exit 0
