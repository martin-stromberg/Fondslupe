using msTools.Updater;

namespace Fondslupe.Tests.Updating;

public sealed class UpdateWorkspaceLockTests : TempDirectoryTest
{
    [Fact]
    public async Task ActiveLock_RejectsSecondLockAndStaleLock_HasControlledResetPath()
    {
        var workspace = Path.Combine(TempRoot, "update-workspace");
        var time = new MutableTimeProvider(new DateTimeOffset(2026, 1, 5, 2, 30, 0, TimeSpan.Zero));
        var store = CreateStore(workspace, time);
        await store.EnsureAsync(CancellationToken.None);

        Assert.True(await store.TryCreateLockAsync(CancellationToken.None));
        Assert.False(await store.TryCreateLockAsync(CancellationToken.None));
        var createdAt = await store.GetLockCreatedAtAsync(CancellationToken.None);
        Assert.NotNull(createdAt);
        Assert.False(store.IsLockStale(createdAt!.Value));

        time.Advance(TimeSpan.FromDays(30));
        Assert.True(store.IsLockStale(createdAt!.Value));
        var recovery = await store.RecoverWorkspaceAsync(CancellationToken.None);

        Assert.True(recovery.Succeeded);
        Assert.True(File.Exists(store.LockPath));
        Assert.True(await store.TryCreateLockAsync(CancellationToken.None));
        Assert.True(await store.DeleteLockAsync(CancellationToken.None));
        Assert.True(await store.TryCreateLockAsync(CancellationToken.None));
    }

    [Fact]
    public async Task FreshLock_IsNotResetImplicitlySoConcurrentInstallCannotProceed()
    {
        var workspace = Path.Combine(TempRoot, "fresh-lock-workspace");
        var time = new MutableTimeProvider(new DateTimeOffset(2026, 1, 5, 2, 30, 0, TimeSpan.Zero));
        var store = CreateStore(workspace, time);
        await store.EnsureAsync(CancellationToken.None);
        Assert.True(await store.TryCreateLockAsync(CancellationToken.None));

        var recovery = await store.RecoverWorkspaceAsync(CancellationToken.None);

        Assert.True(recovery.Succeeded);
        Assert.False(await store.TryCreateLockAsync(CancellationToken.None));
    }

    private static FileSystemAutoUpdatePackageStore CreateStore(string workspace, TimeProvider timeProvider)
    {
        var options = new AutoUpdateOptions { DownloadPath = workspace };
        return new FileSystemAutoUpdatePackageStore(new FixtureEnvironment(TempRootStaticFallback(workspace)), options, timeProvider);
    }

    private static string TempRootStaticFallback(string workspace) => Path.GetDirectoryName(workspace) ?? workspace;

    private sealed class FixtureEnvironment(string applicationDirectory) : IAutoUpdateEnvironment
    {
        public string ApplicationDirectory { get; } = applicationDirectory;
    }

    private sealed class MutableTimeProvider(DateTimeOffset initialUtcNow) : TimeProvider
    {
        private DateTimeOffset _utcNow = initialUtcNow;

        public override DateTimeOffset GetUtcNow() => _utcNow;

        public void Advance(TimeSpan duration) => _utcNow = _utcNow.Add(duration);
    }
}
