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
$executablePath = '__EXECUTABLE_PATH__'
$backendPid = [int]'__BACKEND_PID__'
$backendPath = '__BACKEND_PATH__'
$iisHostingModel = '__IIS_HOSTING_MODEL__'
$useIis = __USE_IIS__
$useExecutable = (-not $useIis) -and [string]::IsNullOrWhiteSpace($serviceName) -and (-not [string]::IsNullOrWhiteSpace($executablePath))
$healthProbeAttempts = [int]'__HEALTH_PROBE_ATTEMPTS__'
$backupAppDir = $null
$previousMoved = $false

function Write-UpdateLog {
    param([string]$Message)
    $line = "$(Get-Date -Format 'o') $Message"
    Write-Host $line
    try { Add-Content -LiteralPath $logPath -Value $line -Encoding utf8 } catch { }
}

function Complete-UpdateFailure {
    param([string]$Message)
    Write-UpdateLog "ERROR: $Message"
    try {
        $payload = @{ message = $Message; failedAtUtc = (Get-Date).ToUniversalTime().ToString('o'); rollback = 'previous application directory restore was attempted when the exchange had started' } | ConvertTo-Json -Compress
        Set-Content -LiteralPath $failedMarkerPath -Value $payload -Encoding utf8
    } catch { }
    Remove-Item -LiteralPath $lockPath -Force -ErrorAction SilentlyContinue
    Remove-Item -LiteralPath $descriptorPath -Force -ErrorAction SilentlyContinue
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
            Start-Process -FilePath $executablePath -WorkingDirectory $appRoot -ErrorAction Stop
        }
        else {
            Write-UpdateLog "Executable '$executablePath' is already running; no duplicate process is started."
        }
    }
}

function Restore-PreviousInstallation {
    Write-UpdateLog 'Restoring the complete previous application directory backup.'
    try { Stop-ApplicationForExchange } catch { Write-UpdateLog "WARNING: rollback stop phase failed: $($_.Exception.Message)" }
    if ($null -ne $backupAppDir -and (Test-Path -LiteralPath $backupAppDir)) {
        if (Test-Path -LiteralPath $appRoot) {
            Remove-Item -LiteralPath $appRoot -Recurse -Force -ErrorAction Stop
        }
        Move-Item -LiteralPath $backupAppDir -Destination $appRoot -ErrorAction Stop
        $script:previousMoved = $false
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
    try { Start-ApplicationAfterExchange } catch { Write-UpdateLog "ERROR: rollback restart failed: $($_.Exception.Message)" }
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

    Remove-Item -LiteralPath $lockPath -Force -ErrorAction SilentlyContinue
    Remove-Item -LiteralPath $descriptorPath -Force -ErrorAction SilentlyContinue
    Write-UpdateLog "Fondslupe $expectedVersion installed successfully; previous complete application backup retained at '$backupAppDir'."
    exit 0
}
catch {
    $failure = $_.Exception.Message
    if ($previousMoved) {
        try { Restore-PreviousInstallation } catch { Write-UpdateLog "ERROR: rollback itself failed: $($_.Exception.Message)" }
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
