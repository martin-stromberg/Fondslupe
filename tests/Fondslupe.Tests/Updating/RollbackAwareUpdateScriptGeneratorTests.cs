using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Fondslupe.Web.Updating;
using msTools.Updater;

namespace Fondslupe.Tests.Updating;

public sealed class RollbackAwareUpdateScriptGeneratorTests : TempDirectoryTest
{
    [Fact]
    public async Task WindowsServiceScript_ContainsFullBackupHealthCheckRollbackAndLockReconciliation()
    {
        var script = await GenerateAsync(
            platform: "windows",
            target: new AutoUpdateInstallationTarget("windows", "fondslupe-test", Path.Combine(TempRoot, "app", "Fondslupe.Web.exe"), string.Empty, string.Empty, null, string.Empty));

        Assert.Contains("Move-Item -LiteralPath $appRoot -Destination $backupAppDir", script);
        Assert.Contains("Move-Item -LiteralPath $backupAppDir -Destination $appRoot", script);
        Assert.Contains("same volume as the application parent directory", script);
        Assert.Contains("[guid]::NewGuid().ToString('N')", script);
        Assert.Contains("Test-Path -LiteralPath $backupAppDir", script);
        Assert.Contains("Restore-PreviousInstallation", script);
        Assert.Contains("Stop-Service -Name $serviceName", script);
        Assert.Contains("Start-Service -Name $serviceName", script);
        Assert.Contains("no duplicate process is started", script);
        Assert.Contains("Test-UpdateHealth", script);
        Assert.Contains("$response.status -eq 'ok' -and $response.version -eq $expectedVersion", script);
        Assert.Contains("Set-Content -LiteralPath $failedMarkerPath", script);
        Assert.Contains("Write-InstallationResultMarker", script);
        Assert.Contains("rollbackAttempted", script);
        Assert.Contains("databaseBackup", script);
        Assert.Contains("Remove-Item -LiteralPath $lockPath", script);
        Assert.Contains("Remove-Item -LiteralPath $descriptorPath", script);
        Assert.Contains("appsettings.Production.json", script);
        Assert.DoesNotContain("__ZIP_PATH__", script);
        Assert.DoesNotContain("__USE_IIS__", script);
        Assert.DoesNotContain("__", script);
        Assert.DoesNotContain("__BACKEND_PID__", script);
        Assert.DoesNotContain("__BACKEND_PATH__", script);
        Assert.DoesNotContain("__IIS_HOSTING_MODEL__", script);
        Assert.DoesNotContain("__DATABASE_BACKUP_PATH__", script);
        Assert.DoesNotContain("__DATABASE_BACKUP_SHA256__", script);
    }

    [Fact]
    public async Task WindowsIisScript_UsesOfflineFileAndDoesNotRequireApplicationPoolControl()
    {
        var script = await GenerateAsync(
            platform: "windows",
            target: new AutoUpdateInstallationTarget("windows", string.Empty, Path.Combine(TempRoot, "app", "Fondslupe.Web.exe"), string.Empty, "Fondslupe", AutoUpdateIisHostingModel.InProcess, string.Empty));

        Assert.Contains("$useIis = $true", script);
        Assert.Contains("app_offline.htm", script);
        Assert.Contains("Join-Path $stagingDir 'app_offline.htm'", script);
        Assert.Contains("$iisHostingModel = 'InProcess'", script);
        Assert.Contains("$backendPid =", script);
        Assert.Contains("Wait-UpdateBackendExit", script);
        Assert.DoesNotContain("Stop-WebAppPool", script);
        Assert.Contains("Move-Item -LiteralPath $backupAppDir -Destination $appRoot", script);
    }

    [Fact]
    public async Task WindowsIisScript_UsesQualifiedIisPhysicalPathAsApplicationRootWhenAvailable()
    {
        var physicalPath = Path.Combine(TempRoot, "iis-physical");
        Directory.CreateDirectory(physicalPath);
        var script = await GenerateAsync(
            platform: "windows",
            target: new AutoUpdateInstallationTarget("windows", string.Empty, string.Empty, string.Empty, "Fondslupe", AutoUpdateIisHostingModel.OutOfProcess, physicalPath));

        Assert.Contains($"$appRoot = '{physicalPath}'", script);
        Assert.Contains("$iisHostingModel = 'OutOfProcess'", script);
    }

    [Fact]
    public async Task LinuxSystemdScript_ContainsFullBackupHealthCheckRollbackAndLockReconciliation()
    {
        var script = await GenerateAsync(
            platform: "linux",
            target: new AutoUpdateInstallationTarget("linux", "fondslupe", string.Empty, string.Empty, string.Empty, null, string.Empty));

        Assert.Contains("mv \"$APP_ROOT\" \"$BACKUP_APP_DIR\"", script);
        Assert.Contains("mv \"$BACKUP_APP_DIR\" \"$APP_ROOT\"", script);
        Assert.Contains("same filesystem as the application parent directory", script);
        Assert.Contains("application-backup-$(date -u +%Y%m%d-%H%M%S)-$$", script);
        Assert.Contains("[ ! -e \"$BACKUP_APP_DIR\" ]", script);
        Assert.Contains("restore_previous", script);
        Assert.Contains("systemctl stop \"$SERVICE_NAME\"", script);
        Assert.Contains("systemctl start \"$SERVICE_NAME\"", script);
        Assert.Contains("DATABASE_BACKUP_SHA256=", script);
        Assert.Contains("hashlib.sha256", script);
        Assert.Contains("p.get(\"status\")==\"ok\" and p.get(\"version\")==os.environ[\"EXPECTED_VERSION\"]", script);
        Assert.Contains("FAILED_MARKER_PATH", script);
        Assert.Contains("write_result_marker", script);
        Assert.Contains("rollbackAttempted", script);
        Assert.Contains("databaseBackup", script);
        Assert.Contains("RESULT_MARKER_PATH", script);
        Assert.Contains("rm -f \"$LOCK_PATH\" \"$DESCRIPTOR_PATH\"", script);
        Assert.DoesNotContain("__ZIP_PATH__", script);
        Assert.DoesNotContain("__DATABASE_BACKUP_PATH__", script);
        Assert.DoesNotContain("__DATABASE_BACKUP_SHA256__", script);
        Assert.DoesNotContain("__", script);
    }

    [Fact]
    public async Task ScriptGeneration_EscapesSingleQuotesInEmbeddedPaths()
    {
        var appDirectory = Path.Combine(TempRoot, "o'share", "app");
        var script = await GenerateAsync(
            platform: "linux",
            target: new AutoUpdateInstallationTarget("linux", "fondslupe", string.Empty, string.Empty, string.Empty, null, string.Empty),
            applicationDirectory: appDirectory);

        Assert.Contains("o'\\''share", script);
    }

    [Fact]
    public async Task LinuxScriptGeneration_WithoutSystemdServiceTarget_FailsClosed()
    {
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => GenerateAsync(
            platform: "linux",
            target: new AutoUpdateInstallationTarget("linux", string.Empty, string.Empty, string.Empty, string.Empty, null, string.Empty)));

        Assert.Contains("systemd service target is required", exception.Message);
    }

    [Fact]
    public async Task WindowsScriptGeneration_WithoutServiceExecutableOrIisTarget_FailsClosed()
    {
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => GenerateAsync(
            platform: "windows",
            target: new AutoUpdateInstallationTarget("windows", string.Empty, string.Empty, string.Empty, string.Empty, null, string.Empty)));

        Assert.Contains("Windows service, executable or IIS hosting target is required", exception.Message);
    }

    [Fact]
    public async Task ScriptGeneration_WithWorkspaceInsideApplicationDirectory_FailsBeforeUnsafeSelfMove()
    {
        var applicationDirectory = Path.Combine(TempRoot, "unsafe-layout", "app");
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => GenerateAsync(
            platform: "linux",
            target: new AutoUpdateInstallationTarget("linux", "fondslupe-test", string.Empty, string.Empty, string.Empty, null, string.Empty),
            applicationDirectory: applicationDirectory,
            workspace: Path.Combine(applicationDirectory, "data", "update")));

        Assert.Contains("update workspace must be outside", exception.Message);
    }

    [Fact]
    public async Task ScriptGeneration_WithDatabaseBackupInsideApplicationDirectory_FailsBeforeUnsafeSelfMove()
    {
        var applicationDirectory = Path.Combine(TempRoot, "unsafe-backup-layout", "app");
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => GenerateAsync(
            platform: "linux",
            target: new AutoUpdateInstallationTarget("linux", "fondslupe-test", string.Empty, string.Empty, string.Empty, null, string.Empty),
            applicationDirectory: applicationDirectory,
            databaseBackupPath: Path.Combine(applicationDirectory, "data", "backups", "backup.db")));

        Assert.Contains("database backup must be outside", exception.Message);
    }

    [Fact]
    public async Task LinuxScriptExecution_HealthFailureAfterExchange_RestoresPreviousApplicationAndWritesFailureMarker()
    {
        if (!OperatingSystem.IsLinux())
        {
            // Windows hosts cannot execute the POSIX artifact meaningfully; the static contract assertions above
            // remain non-vacuous there. CI executes this behavioural proof on Linux.
            var generated = await GenerateAsync(
                platform: "linux",
                target: new AutoUpdateInstallationTarget("linux", "fondslupe-test", string.Empty, string.Empty, string.Empty, null, string.Empty));
            Assert.Contains("restore_previous", generated);
            return;
        }

        var root = Path.Combine(TempRoot, "linux-rollback-behaviour");
        var appRoot = Path.Combine(root, "app");
        var packageSource = Path.Combine(root, "package-source");
        var workspace = Path.Combine(root, "workspace");
        Directory.CreateDirectory(appRoot);
        Directory.CreateDirectory(packageSource);
        await File.WriteAllTextAsync(Path.Combine(appRoot, "Fondslupe.Web"), "old-executable");
        await File.WriteAllTextAsync(Path.Combine(appRoot, "release-metadata.json"), "{\"version\":\"1.0.0\"}");
        await File.WriteAllTextAsync(Path.Combine(appRoot, "appsettings.Production.json"), "old-production-setting");
        await File.WriteAllTextAsync(Path.Combine(packageSource, "Fondslupe.Web"), "new-executable");
        await File.WriteAllTextAsync(Path.Combine(packageSource, "release-metadata.json"), "{\"version\":\"9.9.9\"}");
        await File.WriteAllTextAsync(Path.Combine(packageSource, "new-only.txt"), "new-file");

        var environment = new FixtureEnvironment(appRoot);
        var packageStore = new FileSystemAutoUpdatePackageStore(environment, new AutoUpdateOptions { DownloadPath = workspace }, TimeProvider.System);
        await packageStore.EnsureAsync(CancellationToken.None);
        var zipPath = packageStore.PendingAssetPath("package.zip");
        ZipFile.CreateFromDirectory(packageSource, zipPath);
        var databasePath = Path.Combine(root, "data", "fondslupe.db");
        Directory.CreateDirectory(Path.GetDirectoryName(databasePath)!);
        await File.WriteAllTextAsync(databasePath, "mutated-during-update");
        var databaseBackupPath = Path.Combine(root, "database-backup.db");
        await File.WriteAllTextAsync(databaseBackupPath, "old-database");
        var databaseBackupSha256 = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(databaseBackupPath))).ToLowerInvariant();
        await File.WriteAllTextAsync(
            Path.Combine(packageStore.RootDirectory, RollbackAwareUpdateScriptGenerator.DatabaseRollbackFileName),
            JsonSerializer.Serialize(new { backupPath = databaseBackupPath, databasePath, sha256 = databaseBackupSha256 }));
        await File.WriteAllTextAsync(packageStore.LockPath, "lock");
        await File.WriteAllTextAsync(packageStore.DescriptorPath, "descriptor");

        var configuration = TestDatabase.CreateConfiguration(appRoot, new Dictionary<string, string?>
        {
            ["Fondslupe:Update:HealthUrl"] = "http://127.0.0.1:1/health",
            ["Fondslupe:Update:HealthProbeAttempts"] = "1",
        });
        var generator = new RollbackAwareUpdateScriptGenerator(environment, packageStore, configuration);
        var package = new AutoUpdatePackageDescriptor(
            "9.9.9",
            "linux",
            "linux-x64",
            "package.zip",
            new Uri("http://fixture.invalid/package.zip"),
            new string('0', 64),
            new FileInfo(zipPath).Length);
        var scriptPath = await generator.GenerateAsync(
            package,
            zipPath,
            new AutoUpdateInstallationTarget("linux", "fondslupe-test", string.Empty, string.Empty, string.Empty, null, string.Empty),
            CancellationToken.None);

        var fakeBin = Path.Combine(root, "fake-bin");
        Directory.CreateDirectory(fakeBin);
        var fakeSystemctl = Path.Combine(fakeBin, "systemctl");
        var systemctlLogPath = Path.Combine(root, "systemctl.log");
        await File.WriteAllTextAsync(fakeSystemctl, "#!/bin/sh\necho \"$1\" >> \"" + systemctlLogPath + "\"\nexit 0\n");
        File.SetUnixFileMode(fakeSystemctl, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        var startInfo = new ProcessStartInfo("bash", scriptPath)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        startInfo.Environment["PATH"] = fakeBin + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH");
        var process = Process.Start(startInfo) ?? throw new InvalidOperationException("bash could not be started.");
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(20));
        await Task.WhenAll(stdout, stderr);
        Assert.NotEqual(0, process.ExitCode);
        Assert.True(File.Exists(packageStore.FailedMarkerPath));
        var resultMarkerPath = UpdateInstallationAudit.GetResultMarkerPath(packageStore.RootDirectory);
        Assert.True(File.Exists(resultMarkerPath));
        using var resultMarker = JsonDocument.Parse(await File.ReadAllTextAsync(resultMarkerPath));
        Assert.Equal(1, resultMarker.RootElement.GetProperty("schemaVersion").GetInt32());
        Assert.Equal("Failed", resultMarker.RootElement.GetProperty("outcome").GetString());
        Assert.True(resultMarker.RootElement.GetProperty("rollbackAttempted").GetBoolean());
        Assert.True(resultMarker.RootElement.GetProperty("rollbackSucceeded").GetBoolean());
        Assert.Equal(databaseBackupPath, resultMarker.RootElement.GetProperty("databaseBackup").GetProperty("path").GetString());
        Assert.False(File.Exists(packageStore.LockPath));
        Assert.False(File.Exists(packageStore.DescriptorPath));
        Assert.True(Directory.Exists(appRoot));
        Assert.Equal("old-executable", await File.ReadAllTextAsync(Path.Combine(appRoot, "Fondslupe.Web")));
        Assert.Equal("old-production-setting", await File.ReadAllTextAsync(Path.Combine(appRoot, "appsettings.Production.json")));
        Assert.False(File.Exists(Path.Combine(appRoot, "new-only.txt")));
        Assert.Equal("old-database", await File.ReadAllTextAsync(databasePath));
        Assert.Equal("stop start stop start", string.Join(' ', await File.ReadAllLinesAsync(systemctlLogPath)));
    }

    private async Task<string> GenerateAsync(string platform, AutoUpdateInstallationTarget target, string? applicationDirectory = null, string? healthUrl = null, int healthProbeAttempts = 30, string? workspace = null, string? databaseBackupPath = null)
    {
        applicationDirectory ??= Path.Combine(TempRoot, platform, "app");
        workspace ??= Path.Combine(TempRoot, platform, "workspace");
        Directory.CreateDirectory(applicationDirectory);
        var environment = new FixtureEnvironment(applicationDirectory);
        var options = new AutoUpdateOptions { DownloadPath = workspace };
        var packageStore = new FileSystemAutoUpdatePackageStore(environment, options, TimeProvider.System);
        await packageStore.EnsureAsync(CancellationToken.None);
        databaseBackupPath ??= Path.Combine(TempRoot, platform + "-backup.db");
        Directory.CreateDirectory(Path.GetDirectoryName(databaseBackupPath)!);
        await File.WriteAllTextAsync(databaseBackupPath, "database-backup");
        var databaseBackupSha256 = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(databaseBackupPath))).ToLowerInvariant();
        await File.WriteAllTextAsync(
            Path.Combine(packageStore.RootDirectory, RollbackAwareUpdateScriptGenerator.DatabaseRollbackFileName),
            JsonSerializer.Serialize(new { backupPath = databaseBackupPath, databasePath = Path.Combine(TempRoot, platform + "-database.db"), sha256 = databaseBackupSha256 }));
        var configuration = TestDatabase.CreateConfiguration(applicationDirectory, new Dictionary<string, string?>
        {
            ["Fondslupe:Update:HealthUrl"] = healthUrl ?? "http://127.0.0.1:5080/health",
            ["Fondslupe:Update:HealthProbeAttempts"] = healthProbeAttempts.ToString(System.Globalization.CultureInfo.InvariantCulture),
        });
        var generator = new RollbackAwareUpdateScriptGenerator(environment, packageStore, configuration);
        var package = new AutoUpdatePackageDescriptor(
            "1.2.3-rc.1",
            platform,
            platform == "windows" ? "win-x64" : "linux-x64",
            "package.zip",
            new Uri("http://fixture.invalid/package.zip"),
            new string('0', 64),
            1234);
        var zipPath = packageStore.PendingAssetPath(package.FileName);
        var scriptPath = await generator.GenerateAsync(package, zipPath, target, CancellationToken.None);
        Assert.True(File.Exists(scriptPath));
        return await File.ReadAllTextAsync(scriptPath);
    }

    private sealed class FixtureEnvironment(string applicationDirectory) : IAutoUpdateEnvironment
    {
        public string ApplicationDirectory { get; } = applicationDirectory;
    }
}
