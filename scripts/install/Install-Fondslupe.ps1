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

# Operators need a concise actionable failure, not a StrictMode call-site dump.
# The individual validation failures therefore throw structured messages and this
# script-level trap renders exactly that message once while preserving exit code 1.
trap {
    [Console]::Error.WriteLine($_.Exception.Message)
    exit 1
}

function Get-FondslupeFailureMessage {
    param(
        [string]$FailedStep,
        [string]$Cause,
        [string]$NextAction
    )

    return "Fondslupe installation failed - $FailedStep`nCause: $Cause`nNext action: $NextAction"
}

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
        throw (Get-FondslupeFailureMessage `
            -FailedStep "package validation" `
            -Cause "release-metadata.json is missing; the package is incomplete or is an unsupported ad-hoc build output rather than a versioned CI artifact or release asset." `
            -NextAction "Do not install a plain 'dotnet publish' copy. Download the complete versioned CI artifact or release asset again and retry; if the file is still missing, treat the package build as defective.")
    }

    try {
        $metadata = Get-Content -LiteralPath $metadataPath -Raw | ConvertFrom-Json -ErrorAction Stop
    }
    catch {
        throw (Get-FondslupeFailureMessage `
            -FailedStep "package metadata validation" `
            -Cause "release-metadata.json is not valid JSON ($($_.Exception.Message))." `
            -NextAction "Download the versioned package again and verify its expected SHA-256/size before retrying; if the metadata remains invalid, treat the package build as defective.")
    }

    $mandatory = @("schemaVersion", "productName", "version", "commitSha", "buildUtc", "runtimeIdentifier", "packageFormat", "updateChannel")
    foreach ($field in $mandatory) {
        $property = $metadata.PSObject.Properties[$field]
        $value = if ($null -eq $property) { $null } else { $property.Value }
        if ([string]::IsNullOrWhiteSpace([string]$value)) {
            throw (Get-FondslupeFailureMessage `
                -FailedStep "package metadata validation" `
                -Cause "release-metadata.json field '$field' is missing or empty, so the package metadata are incomplete." `
                -NextAction "Do not repair the metadata by hand. Download the complete versioned package again and verify SHA-256/size; if the field is still missing, treat the package build as defective.")
        }
    }

    if ($metadata.runtimeIdentifier -ne "win-x64") {
        throw (Get-FondslupeFailureMessage `
            -FailedStep "package platform validation" `
            -Cause "the Windows installer received runtime '$($metadata.runtimeIdentifier)' but can only install a win-x64 package." `
            -NextAction "Use the win-x64 ZIP on Windows; for a Linux target use the linux-x64 ZIP together with install-fondslupe.sh.")
    }

    if (-not (Test-Path -LiteralPath (Join-Path $ExtractionDir "Fondslupe.Web.exe"))) {
        throw (Get-FondslupeFailureMessage `
            -FailedStep "package content validation" `
            -Cause "Fondslupe.Web.exe is missing, so the package is corrupt or incomplete." `
            -NextAction "Download the complete versioned package again and verify its expected SHA-256/size before retrying; if the executable is still missing, treat the package build as defective.")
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

    Write-Warning "Smoke test FAILED: $Url did not answer with status 'ok' within $TimeoutSeconds seconds. This usually means that the application pool/process did not start, the configured port or binding is wrong, or database initialization failed. Inspect the application stdout/log files, the IIS logs and the Windows event log; verify the port/binding and the data-directory permissions before retrying."
    return $false
}

try {
    $resolvedPackage = (Resolve-Path -LiteralPath $PackagePath -ErrorAction Stop).Path
}
catch {
    throw (Get-FondslupeFailureMessage `
        -FailedStep "package lookup" `
        -Cause "the package '$PackagePath' does not exist or cannot be read ($($_.Exception.Message))." `
        -NextAction "Check the path and read permissions, download the versioned CI artifact or release asset again if necessary, and retry with the complete ZIP file.")
}
Write-Host "Installing Fondslupe from '$resolvedPackage' into '$InstallRoot' (data: '$DataDirectory')."

$stage = Join-Path $env:TEMP ("fondslupe-install-" + [guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $stage | Out-Null

try {
    try {
        Expand-Archive -LiteralPath $resolvedPackage -DestinationPath $stage -Force -ErrorAction Stop
    }
    catch {
        throw (Get-FondslupeFailureMessage `
            -FailedStep "package extraction" `
            -Cause "the ZIP package cannot be extracted, so it is damaged, truncated or not a valid Fondslupe release package ($($_.Exception.Message))." `
            -NextAction "Download the complete versioned package again, verify its expected SHA-256/size, and retry; do not install partially downloaded or manually rebuilt ZIP files.")
    }

    $metadata = Test-FondslupePackage -ExtractionDir $stage
    Write-Host "Package valid: version $($metadata.version), commit $($metadata.commitSha), channel $($metadata.updateChannel)."

    $writeProbe = Join-Path $DataDirectory (".fondslupe-write-test-" + [guid]::NewGuid().ToString("N"))
    try {
        New-Item -ItemType Directory -Path $DataDirectory -Force -ErrorAction Stop | Out-Null
        New-Item -ItemType File -Path $writeProbe -Force -ErrorAction Stop | Out-Null
        Remove-Item -LiteralPath $writeProbe -Force -ErrorAction Stop
    }
    catch {
        if (Test-Path -LiteralPath $writeProbe -ErrorAction SilentlyContinue) {
            Remove-Item -LiteralPath $writeProbe -Force -ErrorAction SilentlyContinue
        }
        throw (Get-FondslupeFailureMessage `
            -FailedStep "data directory validation" `
            -Cause "the data directory '$DataDirectory' cannot be created or written to ($($_.Exception.Message))." `
            -NextAction "Choose a different data directory or grant write access both to the operator running the installer and to the application-pool identity, then retry the installation.")
    }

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
        Write-Warning "Installation/update failed the smoke test - returning to the previous package when one exists."
        Stop-FondslupePool -Name $AppPoolName
        $hadPreviousPackage = $null -ne $previousDir -and (Test-Path -LiteralPath $previousDir)
        if ($hadPreviousPackage) {
            Remove-Item -LiteralPath $InstallRoot -Recurse -Force
            Move-Item -LiteralPath $previousDir -Destination $InstallRoot
            foreach ($file in Get-ChildItem -LiteralPath $backupDir -ErrorAction SilentlyContinue) {
                Copy-Item -LiteralPath $file.FullName -Destination $DataDirectory -Force
            }
            Start-FondslupePool -Name $AppPoolName
        }

        $rollbackExplanation = if ($hadPreviousPackage) {
            "the installation was rolled back because the new version is not operational"
        }
        else {
            "no previous working package existed, so there was no prior version to restore"
        }
        throw (Get-FondslupeFailureMessage `
            -FailedStep "post-installation smoke test of version $($metadata.version)" `
            -Cause "/health did not return status 'ok' after the package start; $rollbackExplanation." `
            -NextAction "Inspect the application stdout/log files, IIS logs and Windows event log; correct the port/binding, data-directory permissions or database initialization failure they identify, then rerun the installer with the same unmodified versioned package.")
    }

    Write-Host "Fondslupe $($metadata.version) successfully installed/updated."
}
finally {
    if ($null -ne $stage -and (Test-Path -LiteralPath $stage)) {
        Remove-Item -LiteralPath $stage -Recurse -Force -ErrorAction SilentlyContinue
    }
}
