#requires -Version 5.1
<#
.SYNOPSIS
    Smoke-tests a versioned win-x64 package without a repository checkout or SDK.

.DESCRIPTION
    Extracts the package, validates the embedded release-metadata.json, starts the
    self-contained application on loopback, verifies /health including the expected
    package version, and checks that the process listens only on loopback addresses.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$PackagePath,

    [Parameter(Mandatory = $true)]
    [string]$ExpectedVersion,

    [Parameter(Mandatory = $false)]
    [int]$Port = 5080
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

function Restore-SmokeEnvironment {
    param(
        [string]$DataDirectory,
        [string]$PortValue
    )
    [Environment]::SetEnvironmentVariable("Fondslupe__DataDirectory", $DataDirectory, "Process")
    [Environment]::SetEnvironmentVariable("Fondslupe__Port", $PortValue, "Process")
}

function Write-SmokeLogs {
    param(
        [string]$StdoutPath,
        [string]$StderrPath
    )
    if (Test-Path -LiteralPath $StdoutPath) {
        Write-Host "--- smoke stdout ---"
        Get-Content -LiteralPath $StdoutPath -ErrorAction SilentlyContinue
    }
    if (Test-Path -LiteralPath $StderrPath) {
        Write-Host "--- smoke stderr ---"
        Get-Content -LiteralPath $StderrPath -ErrorAction SilentlyContinue
    }
}

if (-not (Test-Path -LiteralPath $PackagePath)) {
    throw "win-x64 package '$PackagePath' does not exist."
}

$repoRoot = Split-Path -Parent $PSScriptRoot
$resolvedPackage = (Resolve-Path -LiteralPath $PackagePath).Path
$workDir = Join-Path ([System.IO.Path]::GetTempPath()) ("fondslupe-win-smoke-" + [guid]::NewGuid().ToString("N"))
$extractDir = Join-Path $workDir "package"
New-Item -ItemType Directory -Path $extractDir -Force | Out-Null

$process = $null
$previousDataDirectory = [Environment]::GetEnvironmentVariable("Fondslupe__DataDirectory", "Process")
$previousPort = [Environment]::GetEnvironmentVariable("Fondslupe__Port", "Process")
$stdoutPath = Join-Path $workDir "app.stdout.log"
$stderrPath = Join-Path $workDir "app.stderr.log"

try {
    Expand-Archive -LiteralPath $resolvedPackage -DestinationPath $extractDir -Force

    $metadataPath = Join-Path $extractDir "release-metadata.json"
    if (-not (Test-Path -LiteralPath $metadataPath)) {
        throw "Package validation failed: release-metadata.json is missing."
    }

    & node (Join-Path $repoRoot "scripts/validate-release-metadata.mjs") $metadataPath
    if ($LASTEXITCODE -ne 0) {
        throw "release-metadata.json validation failed."
    }

    $metadata = Get-Content -LiteralPath $metadataPath -Raw | ConvertFrom-Json
    if ($metadata.version -ne $ExpectedVersion) {
        throw "metadata version '$($metadata.version)' does not match expected '$ExpectedVersion'."
    }
    if ($metadata.runtimeIdentifier -ne "win-x64") {
        throw "metadata runtime '$($metadata.runtimeIdentifier)' does not match expected 'win-x64'."
    }

    $executablePath = Join-Path $extractDir "Fondslupe.Web.exe"
    if (-not (Test-Path -LiteralPath $executablePath)) {
        throw "Package validation failed: Fondslupe.Web.exe is missing."
    }

    $cliDataDirectory = Join-Path $extractDir "cli-data"
    New-Item -ItemType Directory -Path $cliDataDirectory -Force | Out-Null
    $cliErrorPath = Join-Path $workDir "client-cli.stderr.log"
    $createOutput = & $executablePath clients create --name smoke-agent --scopes update:control --data-directory $cliDataDirectory 2>$cliErrorPath
    if ($LASTEXITCODE -ne 0) {
        throw "Packaged clients create command failed: $(Get-Content -LiteralPath $cliErrorPath -Raw -ErrorAction SilentlyContinue)"
    }
    $created = ($createOutput | Out-String) | ConvertFrom-Json
    if ($null -eq $created.token -or -not $created.token.StartsWith("flup_")) {
        throw "Packaged clients create did not return a one-time opaque token."
    }

    $listOutput = & $executablePath clients list --data-directory $cliDataDirectory 2>$cliErrorPath
    if ($LASTEXITCODE -ne 0) {
        throw "Packaged clients list command failed: $(Get-Content -LiteralPath $cliErrorPath -Raw -ErrorAction SilentlyContinue)"
    }
    $listRaw = $listOutput | Out-String
    $listed = $listRaw | ConvertFrom-Json
    $matchingClients = @($listed | Where-Object { $_.name -eq "smoke-agent" -and @($_.scopes) -contains "update:control" })
    if ($matchingClients.Count -eq 0) {
        throw "Packaged clients list did not return the provisioned smoke client."
    }
    if ($listRaw.Contains($created.token) -or $listRaw.ToLowerInvariant().Contains("tokenhash")) {
        throw "Packaged clients list exposed token material."
    }
    Write-Host "Packaged client CLI smoke verification passed."

    $dataDirectory = Join-Path $extractDir "smoke-data"
    New-Item -ItemType Directory -Path $dataDirectory -Force | Out-Null
    [Environment]::SetEnvironmentVariable("Fondslupe__DataDirectory", $dataDirectory, "Process")
    [Environment]::SetEnvironmentVariable("Fondslupe__Port", [string]$Port, "Process")

    $process = Start-Process -FilePath $executablePath `
        -WorkingDirectory $extractDir `
        -RedirectStandardOutput $stdoutPath `
        -RedirectStandardError $stderrPath `
        -PassThru
    Write-Host "Started win-x64 smoke app pid $($process.Id) on loopback port $Port."

    $health = $null
    $deadline = (Get-Date).AddSeconds(60)
    while ((Get-Date) -lt $deadline) {
        if ($process.HasExited) {
            Write-SmokeLogs -StdoutPath $stdoutPath -StderrPath $stderrPath
            throw "Smoke application exited before answering /health."
        }

        try {
            $candidate = Invoke-RestMethod -Uri "http://127.0.0.1:$Port/health" -TimeoutSec 3 -ErrorAction Stop
            if ($candidate.status -eq "ok") {
                $health = $candidate
                break
            }
        }
        catch {
            Start-Sleep -Seconds 2
        }
    }

    if ($null -eq $health) {
        Write-SmokeLogs -StdoutPath $stdoutPath -StderrPath $stderrPath
        throw "win-x64 smoke artifact did not answer /health with status 'ok'."
    }

    $health | ConvertTo-Json -Compress
    if ($health.version -ne $ExpectedVersion) {
        throw "/health version '$($health.version)' does not match expected '$ExpectedVersion'."
    }

    $listeners = @(Get-NetTCPConnection -LocalPort $Port -State Listen -ErrorAction SilentlyContinue |
        Where-Object { $_.OwningProcess -eq $process.Id })
    if ($listeners.Count -eq 0) {
        throw "No TCP listener owned by smoke process $($process.Id) found for port $Port."
    }

    foreach ($listener in $listeners) {
        if ($listener.LocalAddress -notin @("127.0.0.1", "::1")) {
            throw "Non-loopback listener '$($listener.LocalAddress):$Port' detected for smoke process $($process.Id)."
        }
    }
    Write-Host "Loopback listener verification passed ($($listeners.Count) listener(s), all loopback)."
    Write-Host "win-x64 package smoke test passed."
}
finally {
    if ($null -ne $process) {
        try {
            if (-not $process.HasExited) {
                Stop-Process -Id $process.Id -Force -ErrorAction SilentlyContinue
            }
        }
        catch {
            Write-Warning "Could not stop smoke process $($process.Id): $($_.Exception.Message)"
        }
    }

    Restore-SmokeEnvironment -DataDirectory $previousDataDirectory -PortValue $previousPort

    if (Test-Path -LiteralPath $workDir) {
        Remove-Item -LiteralPath $workDir -Recurse -Force -ErrorAction SilentlyContinue
    }
}
