Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$zipPath = '__ZIP_PATH__'
$appRoot = '__APP_ROOT__'
$workspaceRoot = '__WORKSPACE_ROOT__'
$stagingDir = '__STAGING_DIR__'
$lockPath = '__LOCK_PATH__'
$descriptorPath = '__DESCRIPTOR_PATH__'
$failedMarkerPath = '__FAILED_MARKER_PATH__'
$logPath = '__LOG_PATH__'
$healthUrl = '__HEALTH_URL__'
$expectedVersion = '__EXPECTED_VERSION__'
$serviceName = '__SERVICE_NAME__'
$databaseBackupPath = '__DATABASE_BACKUP_PATH__'
$databasePath = '__DATABASE_PATH__'
$databaseBackupSha256 = '__DATABASE_BACKUP_SHA256__'
$resultMarkerPath = '__RESULT_MARKER_PATH__'
$installationAttemptId = '__INSTALLATION_ATTEMPT_ID__'
$updateTrigger = '__UPDATE_TRIGGER__'
$databaseBackupManifestPath = '__DATABASE_BACKUP_MANIFEST_PATH__'
$databaseBackupSizeBytes = [long]'__DATABASE_BACKUP_SIZE_BYTES__'
$databaseBackupAppliedMigrations = [long]'__DATABASE_BACKUP_APPLIED_MIGRATIONS__'
$databaseBackupCreatedAtUtc = '__DATABASE_BACKUP_CREATED_AT_UTC__'
$executablePath = '__EXECUTABLE_PATH__'
$backendPid = [int]'__BACKEND_PID__'
$backendPath = '__BACKEND_PATH__'
$iisHostingModel = '__IIS_HOSTING_MODEL__'
$useIis = __USE_IIS__
$useExecutable = (-not $useIis) -and [string]::IsNullOrWhiteSpace($serviceName) -and (-not [string]::IsNullOrWhiteSpace($executablePath))
$healthProbeAttempts = [int]'__HEALTH_PROBE_ATTEMPTS__'
$backupAppDir = $null
$previousMoved = $false
$rollbackAttempted = $false
$rollbackSucceeded = $false
$rollbackFailed = $false
$lastStartedExecutablePid = $null
$startedAtUtc = (Get-Date).ToUniversalTime().ToString('o')

function Write-UpdateLog {
    param([string]$Message)
    $line = "$(Get-Date -Format 'o') $Message"
    Write-Host $line
    try { Add-Content -LiteralPath $logPath -Value $line -Encoding utf8 } catch { }
}

function Write-InstallationResultMarker {
    param([string]$Outcome, [string]$FailureMessage)
    try {
        $payload = [ordered]@{
            schemaVersion = 1
            attemptId = $installationAttemptId
            trigger = $updateTrigger
            outcome = $Outcome
            expectedVersion = $expectedVersion
            startedAtUtc = $startedAtUtc
            completedAtUtc = (Get-Date).ToUniversalTime().ToString('o')
            rollbackAttempted = $rollbackAttempted
            rollbackSucceeded = $rollbackSucceeded
            failureMessage = $(if ([string]::IsNullOrWhiteSpace($FailureMessage)) { $null } else { $FailureMessage })
            applicationBackupDirectory = $(if ($null -eq $backupAppDir) { $null } else { [string]$backupAppDir })
            databaseBackup = [ordered]@{
                path = $databaseBackupPath
                manifestPath = $databaseBackupManifestPath
                sha256 = $databaseBackupSha256
                sizeBytes = $databaseBackupSizeBytes
                appliedMigrations = $databaseBackupAppliedMigrations
                createdAtUtc = $databaseBackupCreatedAtUtc
            }
            databasePath = $databasePath
        }
        $temporaryPath = $resultMarkerPath + '.tmp'
        Set-Content -LiteralPath $temporaryPath -Value ($payload | ConvertTo-Json -Compress -Depth 8) -Encoding utf8
        Move-Item -LiteralPath $temporaryPath -Destination $resultMarkerPath -Force -ErrorAction Stop
        return $true
    } catch {
        Write-UpdateLog "ERROR: the rollback-safe installation-result marker could not be written: $($_.Exception.Message)"
        return $false
    }
}

function Complete-UpdateFailure {
    param([string]$Message)
    Write-UpdateLog "ERROR: $Message"
    $markerWritten = Write-InstallationResultMarker -Outcome 'Failed' -FailureMessage $Message
    try {
        $payload = @{ message = $Message; failedAtUtc = (Get-Date).ToUniversalTime().ToString('o'); rollback = 'previous application directory restore was attempted when the exchange had started' } | ConvertTo-Json -Compress
        Set-Content -LiteralPath $failedMarkerPath -Value $payload -Encoding utf8
    } catch { }
    if ($markerWritten) {
        Remove-Item -LiteralPath $lockPath -Force -ErrorAction SilentlyContinue
        Remove-Item -LiteralPath $descriptorPath -Force -ErrorAction SilentlyContinue
    }
    else {
        Write-UpdateLog 'ERROR: the updater lock is deliberately retained because the installation-result marker is missing.'
    }
    exit 1
}

function Wait-UpdateProcessExit {
    param([int]$ProcessId)
    for ($attempt = 0; $attempt -lt 30; $attempt++) {
        if (-not (Get-Process -Id $ProcessId -ErrorAction SilentlyContinue)) { return $true }
        Start-Sleep -Seconds 1
    }
    Write-UpdateLog "Backend process $ProcessId was still observed after the wait window."
    return $false
}

function Wait-UpdateBackendExit {
    if ([string]::IsNullOrWhiteSpace($backendPath)) { return $true }
    for ($attempt = 0; $attempt -lt 30; $attempt++) {
        $running = @(Get-Process -ErrorAction SilentlyContinue | Where-Object {
            try { $_.Path -eq $backendPath } catch { $false }
        })
        if ($running.Count -eq 0) { return $true }
        Start-Sleep -Seconds 1
    }
    Write-UpdateLog "Backend process path $backendPath was still observed after the wait window."
    return $false
}

function Stop-ApplicationForExchange {
    if (-not [string]::IsNullOrWhiteSpace($serviceName)) {
        Write-UpdateLog "Stopping Windows service $serviceName for application file exchange."
        Stop-Service -Name $serviceName -ErrorAction Stop
    }
    if ($useExecutable) {
        $backend = Get-Process -Id $backendPid -ErrorAction SilentlyContinue
        if ($null -ne $backend) {
            if ($backend.Path -ne $executablePath) {
                throw "Executable backend process $backendPid path '$($backend.Path)' does not match expected '$executablePath'; the file exchange is not started."
            }
            Write-UpdateLog "Stopping executable backend $backendPid for application file exchange."
            Stop-Process -Id $backendPid -Force -ErrorAction Stop
        }
        if (-not (Wait-UpdateProcessExit -ProcessId $backendPid)) {
            throw "The executable backend process $backendPid did not exit before the application file exchange."
        }
        if (-not (Wait-UpdateBackendExit)) {
            throw "A second executable backend process for '$backendPath' did not exit before the application file exchange."
        }
    }
    if ($useIis -and (Test-Path -LiteralPath $appRoot)) {
        Write-UpdateLog "Taking IIS application offline through app_offline.htm for application file exchange (hosting model '$iisHostingModel')."
        Set-Content -LiteralPath (Join-Path $appRoot 'app_offline.htm') -Value '<html><body>Fondslupe update in progress.</body></html>' -Encoding utf8
        Start-Sleep -Seconds 3
        if ($iisHostingModel -eq 'InProcess') {
            $backend = Get-Process -Id $backendPid -ErrorAction SilentlyContinue
            if ($null -ne $backend) {
                if ($backend.Path -ne $backendPath) {
                    throw "IIS backend process $backendPid path '$($backend.Path)' does not match expected '$backendPath'; the file exchange is not started."
                }
                Write-UpdateLog "Terminating IIS in-process backend $backendPid after app_offline.htm activation."
                Stop-Process -Id $backendPid -Force -ErrorAction Stop
            }
        }
        if (-not (Wait-UpdateProcessExit -ProcessId $backendPid)) {
            throw "The IIS backend process $backendPid did not exit before the application file exchange."
        }
        if ($iisHostingModel -ne 'InProcess' -and -not (Wait-UpdateBackendExit)) {
            throw "A replacement IIS backend process for '$backendPath' did not exit before the application file exchange."
        }
    }
}

function Start-ApplicationAfterExchange {
    if ($useIis -and (Test-Path -LiteralPath $appRoot)) {
        Remove-Item -LiteralPath (Join-Path $appRoot 'app_offline.htm') -Force -ErrorAction SilentlyContinue
    }
    if (-not [string]::IsNullOrWhiteSpace($serviceName)) {
        Write-UpdateLog "Starting Windows service $serviceName after application file exchange."
        Start-Service -Name $serviceName -ErrorAction Stop
    }
    if ($useExecutable) {
        $alreadyRunning = @(Get-Process -ErrorAction SilentlyContinue | Where-Object {
            try { $_.Path -eq $executablePath } catch { $false }
        })
        if ($alreadyRunning.Count -eq 0) {
            Write-UpdateLog "Starting executable '$executablePath' after application file exchange."
            $startedBackend = Start-Process -FilePath $executablePath -WorkingDirectory $appRoot -PassThru -ErrorAction Stop
            $script:lastStartedExecutablePid = $startedBackend.Id
        }
        else {
            Write-UpdateLog "Executable '$executablePath' is already running; no duplicate process is started."
        }
    }
}

function Restore-PreviousInstallation {
    Write-UpdateLog 'Restoring the complete previous application directory backup.'
    if ($useExecutable -and $null -ne $script:lastStartedExecutablePid) {
        $startedBackend = Get-Process -Id $script:lastStartedExecutablePid -ErrorAction SilentlyContinue
        if ($null -ne $startedBackend) {
            if ($startedBackend.Path -ne $executablePath) {
                $script:rollbackFailed = $true
                Write-UpdateLog "ERROR: rollback executable process $($script:lastStartedExecutablePid) path '$($startedBackend.Path)' does not match expected '$executablePath'."
            }
            else {
                Write-UpdateLog "Stopping rollback executable backend $($script:lastStartedExecutablePid)."
                try { Stop-Process -Id $script:lastStartedExecutablePid -Force -ErrorAction Stop } catch { $script:rollbackFailed = $true; Write-UpdateLog "ERROR: rollback executable backend could not be stopped: $($_.Exception.Message)" }
                if (-not (Wait-UpdateProcessExit -ProcessId $script:lastStartedExecutablePid)) {
                    $script:rollbackFailed = $true
                    Write-UpdateLog "ERROR: rollback executable backend $($script:lastStartedExecutablePid) did not exit before the file restore."
                }
            }
        }
    }
    try { Stop-ApplicationForExchange } catch { $script:rollbackFailed = $true; Write-UpdateLog "WARNING: rollback stop phase failed: $($_.Exception.Message)" }
    if ($null -ne $backupAppDir -and (Test-Path -LiteralPath $backupAppDir)) {
        if (Test-Path -LiteralPath $appRoot) {
            Remove-Item -LiteralPath $appRoot -Recurse -Force -ErrorAction Stop
        }
        Move-Item -LiteralPath $backupAppDir -Destination $appRoot -ErrorAction Stop
        $script:previousMoved = $false
    }
    else {
        $script:rollbackFailed = $true
        Write-UpdateLog 'ERROR: the complete previous application directory backup is missing during rollback.'
    }
    if (Test-Path -LiteralPath $databaseBackupPath -PathType Leaf) {
        Write-UpdateLog "Restoring the pre-update database backup over '$databasePath'."
        Remove-Item -LiteralPath ($databasePath + '-wal') -Force -ErrorAction SilentlyContinue
        Remove-Item -LiteralPath ($databasePath + '-shm') -Force -ErrorAction SilentlyContinue
        $rollbackTempPath = $databasePath + '.rollback-tmp'
        Remove-Item -LiteralPath $rollbackTempPath -Force -ErrorAction SilentlyContinue
        Copy-Item -LiteralPath $databaseBackupPath -Destination $rollbackTempPath -Force -ErrorAction Stop
        Move-Item -LiteralPath $rollbackTempPath -Destination $databasePath -Force -ErrorAction Stop
    }
    else {
        $script:rollbackFailed = $true
        Write-UpdateLog 'ERROR: the pre-update database backup is missing during rollback.'
    }
    try { Start-ApplicationAfterExchange } catch { $script:rollbackFailed = $true; Write-UpdateLog "ERROR: rollback restart failed: $($_.Exception.Message)" }
}

function Test-UpdateHealth {
    for ($attempt = 0; $attempt -lt $healthProbeAttempts; $attempt++) {
        try {
            $response = Invoke-RestMethod -Uri $healthUrl -TimeoutSec 5 -ErrorAction Stop
            if ($response.status -eq 'ok' -and $response.version -eq $expectedVersion) {
                return $true
            }
        } catch { }
        Start-Sleep -Seconds 2
    }
    return $false
}

try {
    Write-UpdateLog "Starting rollback-aware Fondslupe update to $expectedVersion."
    if (-not (Test-Path -LiteralPath $zipPath -PathType Leaf)) { throw "Downloaded package '$zipPath' does not exist." }
    if (-not (Test-Path -LiteralPath $databaseBackupPath -PathType Leaf)) { throw "Mandatory database backup '$databaseBackupPath' does not exist." }
    $actualDatabaseBackupSha256 = (Get-FileHash -LiteralPath $databaseBackupPath -Algorithm SHA256 -ErrorAction Stop).Hash.ToLowerInvariant()
    if ($actualDatabaseBackupSha256 -ne $databaseBackupSha256.ToLowerInvariant()) { throw "Mandatory database backup SHA-256 does not match the orchestration descriptor." }
    if (Test-Path -LiteralPath $stagingDir) { Remove-Item -LiteralPath $stagingDir -Recurse -Force }
    New-Item -ItemType Directory -Path $stagingDir -Force | Out-Null
    Expand-Archive -LiteralPath $zipPath -DestinationPath $stagingDir -Force -ErrorAction Stop

    $metadataPath = Join-Path $stagingDir 'release-metadata.json'
    if (-not (Test-Path -LiteralPath $metadataPath -PathType Leaf)) { throw 'The package lacks release-metadata.json.' }
    $metadata = Get-Content -LiteralPath $metadataPath -Raw | ConvertFrom-Json -ErrorAction Stop
    if ($metadata.version -ne $expectedVersion) { throw "Package metadata version '$($metadata.version)' does not match expected '$expectedVersion'." }
    if (-not (Test-Path -LiteralPath (Join-Path $stagingDir 'Fondslupe.Web.exe') -PathType Leaf)) { throw 'The package lacks Fondslupe.Web.exe.' }

    $appParentDir = Split-Path -Parent $appRoot
    if ([string]::IsNullOrWhiteSpace($appParentDir) -or -not (Test-Path -LiteralPath $appParentDir -PathType Container)) { throw "Application parent directory '$appParentDir' does not exist." }
    $appVolume = [System.IO.Path]::GetPathRoot([System.IO.Path]::GetFullPath($appParentDir))
    $workspaceVolume = [System.IO.Path]::GetPathRoot([System.IO.Path]::GetFullPath($workspaceRoot))
    if (-not [string]::Equals($appVolume, $workspaceVolume, [System.StringComparison]::OrdinalIgnoreCase)) { throw 'The update workspace must be on the same volume as the application parent directory for atomic move-aside installation.' }

    Stop-ApplicationForExchange

    $backupAppDir = Join-Path $workspaceRoot ('application-backup-' + (Get-Date -Format 'yyyyMMdd-HHmmss') + '-' + [guid]::NewGuid().ToString('N'))
    if (Test-Path -LiteralPath $backupAppDir) { throw "Backup target '$backupAppDir' already exists; the file exchange is not started." }
    Move-Item -LiteralPath $appRoot -Destination $backupAppDir -ErrorAction Stop
    $previousMoved = $true
    Write-UpdateLog "Complete previous application directory moved to backup '$backupAppDir'."

    if ($useIis) {
        # Carry the offline marker inside the staged directory so the atomically moved new application
        # root never becomes visible to IIS without it. Start-ApplicationAfterExchange removes it only
        # after the operator configuration has been restored.
        Set-Content -LiteralPath (Join-Path $stagingDir 'app_offline.htm') -Value '<html><body>Fondslupe update in progress.</body></html>' -Encoding utf8
    }
    Move-Item -LiteralPath $stagingDir -Destination $appRoot -ErrorAction Stop
    foreach ($relativePath in @('web.config', 'appsettings.Production.json')) {
        $oldFile = Join-Path $backupAppDir $relativePath
        if (Test-Path -LiteralPath $oldFile -PathType Leaf) {
            Copy-Item -LiteralPath $oldFile -Destination (Join-Path $appRoot $relativePath) -Force -ErrorAction Stop
        }
    }

    Start-ApplicationAfterExchange
    if (-not (Test-UpdateHealth)) {
        throw "The new version did not answer '$healthUrl' with status ok and version $expectedVersion."
    }

    if (-not (Write-InstallationResultMarker -Outcome 'Success' -FailureMessage '')) {
        Write-UpdateLog 'ERROR: the updater lock is deliberately retained because the installation-result marker is missing.'
        exit 1
    }
    Remove-Item -LiteralPath $lockPath -Force -ErrorAction SilentlyContinue
    Remove-Item -LiteralPath $descriptorPath -Force -ErrorAction SilentlyContinue
    Write-UpdateLog "Fondslupe $expectedVersion installed successfully; previous complete application backup retained at '$backupAppDir'."
    exit 0
}
catch {
    $failure = $_.Exception.Message
    if ($previousMoved) {
        $rollbackAttempted = $true
        $rollbackFailed = $false
        try {
            Restore-PreviousInstallation
            $rollbackSucceeded = -not $rollbackFailed
        }
        catch {
            $rollbackSucceeded = $false
            Write-UpdateLog "ERROR: rollback itself failed: $($_.Exception.Message)"
        }
    }
    else {
        try { Start-ApplicationAfterExchange } catch { Write-UpdateLog "WARNING: restart after pre-exchange failure failed: $($_.Exception.Message)" }
    }
    Complete-UpdateFailure $failure
}
finally {
    if (Test-Path -LiteralPath $stagingDir -ErrorAction SilentlyContinue) {
        Remove-Item -LiteralPath $stagingDir -Recurse -Force -ErrorAction SilentlyContinue
    }
}
