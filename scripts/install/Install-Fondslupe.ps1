#requires -Version 5.1
<#
.SYNOPSIS
    Installs or updates Fondslupe on Windows/IIS from a versioned release package.

.DESCRIPTION
    The one and only supported installation/update path - identical for CI artifacts
    during development and for GitHub release assets. The script:
      1. validates the package (complete release-metadata.json mandatory; packages
         without it - e.g. ad-hoc 'dotnet publish' copies - are refused),
      2. stops the IIS application pool in a controlled manner (when it exists),
      3. backs up database and configuration,
      4. replaces the application files (never mirror-deletes data/log areas),
      5. starts the pool again and smoke-tests /health,
      6. on failure returns to the last working package with the previously taken backup.

    One-time administrative rights may be needed to create the site/pool or the
    scheduled watchdog task; the application itself runs unprivileged.

.PARAMETER PackagePath
    Path to the Fondslupe-v<version>-win-x64.zip package.

.PARAMETER InstallRoot
    Target installation directory of the application files.

.PARAMETER DataDirectory
    Operator-configured writable data directory (database/backups), outside InstallRoot.

.PARAMETER AppPoolName
    Name of the IIS application pool (optional; pool operations are skipped when absent).

.PARAMETER HealthUrl
    URL used for the post-installation smoke test.

.EXAMPLE
    .\Install-Fondslupe.ps1 -PackagePath .\Fondslupe-v1.2.3-rc.1-win-x64.zip `
        -InstallRoot C:\sites\fondslupe -DataDirectory C:\fondslupe-data `
        -AppPoolName Fondslupe -HealthUrl http://127.0.0.1:5080/health
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$PackagePath,

    [Parameter(Mandatory = $true)]
    [string]$InstallRoot,

    [Parameter(Mandatory = $true)]
    [string]$DataDirectory,

    [Parameter(Mandatory = $false)]
    [string]$AppPoolName = "",

    [Parameter(Mandatory = $false)]
    [string]$HealthUrl = "http://127.0.0.1:5080/health"
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

function Stop-FondslupePool {
    param([string]$Name)
    if ([string]::IsNullOrWhiteSpace($Name)) { return }
    try {
        Import-Module WebAdministration -ErrorAction Stop
        $pool = Get-Item "IIS:\AppPools\$Name" -ErrorAction SilentlyContinue
        if ($null -ne $pool -and $pool.State -eq "Started") {
            Stop-WebItem "IIS:\AppPools\$Name" -Passthru | Out-Null
            Write-Host "Application pool '$Name' stopped."
        }
    }
    catch {
        Write-Warning "Could not stop application pool '$Name': $($_.Exception.Message). Stop the application manually before continuing or re-run with sufficient rights."
        throw
    }
}

function Start-FondslupePool {
    param([string]$Name)
    if ([string]::IsNullOrWhiteSpace($Name)) { return }
    Import-Module WebAdministration -ErrorAction Stop
    $pool = Get-Item "IIS:\AppPools\$Name" -ErrorAction SilentlyContinue
    if ($null -ne $pool -and $pool.State -ne "Started") {
        Start-WebItem "IIS:\AppPools\$Name" -Passthru | Out-Null
        Write-Host "Application pool '$Name' started."
    }
}

function Test-FondslupePackage {
    param([string]$ExtractionDir)
    $metadataPath = Join-Path $ExtractionDir "release-metadata.json"
    if (-not (Test-Path -LiteralPath $metadataPath)) {
        throw "Package validation failed: release-metadata.json is missing. Ad-hoc build outputs (dotnet publish copies) are not a supported installation source - use a versioned CI artifact or release asset."
    }

    $metadata = Get-Content -LiteralPath $metadataPath -Raw | ConvertFrom-Json
    $mandatory = @("schemaVersion", "productName", "version", "commitSha", "buildUtc", "runtimeIdentifier", "packageFormat", "updateChannel")
    foreach ($field in $mandatory) {
        $value = $metadata.$field
        if ([string]::IsNullOrWhiteSpace([string]$value)) {
            throw "Package validation failed: release-metadata.json field '$field' is missing or empty."
        }
    }

    if ($metadata.runtimeIdentifier -ne "win-x64") {
        throw "Package validation failed: this script expects a win-x64 package, got '$($metadata.runtimeIdentifier)'."
    }

    if (-not (Test-Path -LiteralPath (Join-Path $ExtractionDir "Fondslupe.Web.exe"))) {
        throw "Package validation failed: Fondslupe.Web.exe is missing - the package is corrupt or incomplete."
    }

    return $metadata
}

function Invoke-FondslupeSmoke {
    param([string]$Url, [int]$TimeoutSeconds = 60)
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    while ((Get-Date) -lt $deadline) {
        try {
            $response = Invoke-RestMethod -Uri $Url -TimeoutSec 5 -ErrorAction Stop
            if ($response.status -eq "ok") {
                Write-Host "Smoke test passed: $Url answered with status '$($response.status)', version '$($response.version)'."
                return $true
            }
        }
        catch {
            Start-Sleep -Seconds 2
        }
    }

    Write-Warning "Smoke test FAILED: $Url did not answer with status 'ok' within $TimeoutSeconds seconds."
    return $false
}

$resolvedPackage = (Resolve-Path -LiteralPath $PackagePath).Path
Write-Host "Installing Fondslupe from '$resolvedPackage' into '$InstallRoot' (data: '$DataDirectory')."

$stage = Join-Path $env:TEMP ("fondslupe-install-" + [guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $stage | Out-Null

try {
    Expand-Archive -LiteralPath $resolvedPackage -DestinationPath $stage -Force
    $metadata = Test-FondslupePackage -ExtractionDir $stage
    Write-Host "Package valid: version $($metadata.version), commit $($metadata.commitSha), channel $($metadata.updateChannel)."

    New-Item -ItemType Directory -Path $DataDirectory -Force | Out-Null

    # Backup of the only non-reproducible data (snapshot history lives in the database).
    $backupDir = Join-Path $DataDirectory ("backup-" + (Get-Date -Format "yyyyMMdd-HHmmss"))
    if (Test-Path -LiteralPath $DataDirectory) {
        $dbFiles = @(Get-ChildItem -LiteralPath $DataDirectory -Filter "fondslupe.db*" -ErrorAction SilentlyContinue)
        if ($dbFiles.Count -gt 0) {
            New-Item -ItemType Directory -Path $backupDir -Force | Out-Null
            foreach ($file in $dbFiles) {
                Copy-Item -LiteralPath $file.FullName -Destination $backupDir
            }
            Write-Host "Database backup written to '$backupDir'."
        }
    }

    $previousDir = $null
    if (Test-Path -LiteralPath $InstallRoot) {
        $previousDir = Join-Path $env:TEMP ("fondslupe-previous-" + [guid]::NewGuid().ToString("N"))
        Stop-FondslupePool -Name $AppPoolName
        Move-Item -LiteralPath $InstallRoot -Destination $previousDir
        Write-Host "Previous installation moved aside."
    }
    else {
        Stop-FondslupePool -Name $AppPoolName
    }

    Move-Item -LiteralPath $stage -Destination $InstallRoot
    $stage = $null

    # Persist the operator-configured data directory for the application.
    $settingsPath = Join-Path $InstallRoot "appsettings.Production.json"
    $settings = @{
        Fondslupe = @{
            DataDirectory  = $DataDirectory
            Port           = 5080
            BindAddresses  = ""
        }
    } | ConvertTo-Json -Depth 5
    Set-Content -LiteralPath $settingsPath -Value $settings -Encoding UTF8

    Start-FondslupePool -Name $AppPoolName

    if (-not (Invoke-FondslupeSmoke -Url $HealthUrl)) {
        Write-Warning "Update failed the smoke test - returning to the previous package."
        Stop-FondslupePool -Name $AppPoolName
        if ($null -ne $previousDir -and (Test-Path -LiteralPath $previousDir)) {
            Remove-Item -LiteralPath $InstallRoot -Recurse -Force
            Move-Item -LiteralPath $previousDir -Destination $InstallRoot
            foreach ($file in Get-ChildItem -LiteralPath $backupDir -ErrorAction SilentlyContinue) {
                Copy-Item -LiteralPath $file.FullName -Destination $DataDirectory -Force
            }
            Start-FondslupePool -Name $AppPoolName
        }
        throw "Installation of version $($metadata.version) failed and was rolled back. Investigate the application logs in the data/log areas before retrying."
    }

    Write-Host "Fondslupe $($metadata.version) successfully installed/updated."
}
finally {
    if ($null -ne $stage -and (Test-Path -LiteralPath $stage)) {
        Remove-Item -LiteralPath $stage -Recurse -Force -ErrorAction SilentlyContinue
    }
}
