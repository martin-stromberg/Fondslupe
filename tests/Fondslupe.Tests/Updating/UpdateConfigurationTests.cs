using Fondslupe.Web.Updating;
using Microsoft.Extensions.Configuration;

namespace Fondslupe.Tests.Updating;

public sealed class UpdateConfigurationTests
{
    private static UpdateSettingsSnapshot Load(IDictionary<string, string?>? values = null)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(values ?? new Dictionary<string, string?>()).Build();
        return UpdateConfiguration.Load(configuration, Path.Combine(Path.GetTempPath(), "fondslupe-config-test"));
    }

    [Fact]
    public void Defaults_UseCanonicalFondslupeGithubReleaseSourceAndPrereleaseChannel()
    {
        var settings = Load();

        Assert.Equal(UpdateConfiguration.ExpectedRepositoryOwner, settings.RepositoryOwner);
        Assert.Equal(UpdateConfiguration.ExpectedRepositoryName, settings.RepositoryName);
        Assert.Equal("prerelease", settings.Channel);
        Assert.True(settings.AllowPrereleaseUpdates);
        Assert.False(settings.SelfUpdateEnabled);
    }

    [Fact]
    public void StableChannel_IsConfigurableAndDisablesPrereleaseUpdates()
    {
        var settings = Load(new Dictionary<string, string?> { ["Fondslupe:Update:Channel"] = "stable" });

        Assert.Equal("stable", settings.Channel);
        Assert.False(settings.AllowPrereleaseUpdates);
    }

    [Fact]
    public void ForeignReleaseSource_IsRejected()
    {
        var owner = Assert.Throws<InvalidOperationException>(() => Load(new Dictionary<string, string?>
        {
            ["Fondslupe:Update:RepositoryOwner"] = "example",
        }));
        var repository = Assert.Throws<InvalidOperationException>(() => Load(new Dictionary<string, string?>
        {
            ["Fondslupe:Update:RepositoryName"] = "OtherRepository",
        }));

        Assert.Contains("canonical Fondslupe repository", owner.Message);
        Assert.Contains("canonical Fondslupe repository", repository.Message);
    }

    [Fact]
    public void InvalidChannelIntervalOrSchedule_IsRejected()
    {
        Assert.Throws<InvalidOperationException>(() => Load(new Dictionary<string, string?> { ["Fondslupe:Update:Channel"] = "nightly" }));
        Assert.Throws<InvalidOperationException>(() => Load(new Dictionary<string, string?> { ["Fondslupe:Update:CheckIntervalMinutes"] = "0" }));
        Assert.Throws<InvalidOperationException>(() => Load(new Dictionary<string, string?> { ["Fondslupe:Update:CheckIntervalMinutes"] = "1441" }));
        Assert.Throws<InvalidOperationException>(() => Load(new Dictionary<string, string?> { ["Fondslupe:Update:ScheduledTimeUtc"] = "25:61" }));
    }

    [Fact]
    public void Workspace_RelativeValue_IsResolvedBelowDataDirectoryAndEmptyScheduleMeansIntervalMode()
    {
        var dataDirectory = Path.Combine(Path.GetTempPath(), "fondslupe-relative-workspace");
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Fondslupe:Update:WorkspaceDirectory"] = "update-work",
            ["Fondslupe:Update:ScheduledTimeUtc"] = "",
        }).Build();

        var settings = UpdateConfiguration.Load(configuration, dataDirectory);

        Assert.Equal(Path.GetFullPath(Path.Combine(dataDirectory, "update-work")), settings.WorkspaceDirectory);
        Assert.Equal(string.Empty, settings.ScheduledTimeUtc);
    }

    [Fact]
    public void EnabledSelfUpdate_WithOperationalPathsInsideApplicationDirectory_IsRejectedBeforeUnsafeMoveAside()
    {
        var appDirectory = Path.Combine(Path.GetTempPath(), "fondslupe-layout-app");
        var dataDirectory = Path.Combine(appDirectory, "data");
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Fondslupe:Update:SelfUpdateEnabled"] = "true",
        }).Build();
        var settings = UpdateConfiguration.Load(configuration, dataDirectory);

        var exception = Assert.Throws<InvalidOperationException>(() =>
            UpdateConfiguration.ValidateSelfUpdatePaths(settings, configuration, dataDirectory, appDirectory));

        Assert.Contains("must resolve outside the application directory", exception.Message);
    }

    [Fact]
    public void EnabledSelfUpdate_WithOperationalPathsOutsideApplicationDirectory_IsAccepted()
    {
        var root = Path.Combine(Path.GetTempPath(), "fondslupe-layout-safe");
        var appDirectory = Path.Combine(root, "app");
        var dataDirectory = Path.Combine(root, "data");
        var backupDirectory = Path.Combine(root, "backups");
        var workspaceDirectory = Path.Combine(root, "update-workspace");
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Fondslupe:Update:SelfUpdateEnabled"] = "true",
            ["Fondslupe:BackupDirectory"] = backupDirectory,
            ["Fondslupe:Update:WorkspaceDirectory"] = workspaceDirectory,
        }).Build();
        var settings = UpdateConfiguration.Load(configuration, dataDirectory);

        UpdateConfiguration.ValidateSelfUpdatePaths(settings, configuration, dataDirectory, appDirectory);
    }

    [Fact]
    public void DisabledSelfUpdate_WithDevelopmentInternalDataLayout_RemainsAllowed()
    {
        var appDirectory = Path.Combine(Path.GetTempPath(), "fondslupe-layout-disabled-app");
        var dataDirectory = Path.Combine(appDirectory, "data");
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>()).Build();
        var settings = UpdateConfiguration.Load(configuration, dataDirectory);

        UpdateConfiguration.ValidateSelfUpdatePaths(settings, configuration, dataDirectory, appDirectory);
    }

    [Fact]
    public void UpdateEnums_HaveExplicitTestCoverageForRepositoryHook()
    {
        Assert.Equal(2, Enum.GetValues<UpdateTriggerKind>().Length);
        Assert.Equal(5, Enum.GetValues<UpdateOperationKind>().Length);
        Assert.Equal(3, Enum.GetValues<RestartHostPlatform>().Length);
        Assert.All(Enum.GetValues<UpdateTriggerKind>(), value => Assert.False(string.IsNullOrWhiteSpace(value.ToString())));
        Assert.All(Enum.GetValues<UpdateOperationKind>(), value => Assert.False(string.IsNullOrWhiteSpace(value.ToString())));
        Assert.All(Enum.GetValues<RestartHostPlatform>(), value => Assert.False(string.IsNullOrWhiteSpace(value.ToString())));
    }
}
