using Fondslupe.Web.Updating;

namespace Fondslupe.Tests.Updating;

public sealed class RestartPlannerTests
{
    [Fact]
    public void IisHostDouble_ReturnsControlledIisAwareRestartPlanWithoutMachineLocalValues()
    {
        var plan = RestartPlanner.Create(isWindows: true, isIis: true);

        Assert.Equal(RestartHostPlatform.WindowsIis, plan.Platform);
        Assert.Contains("ANCM/IIS", plan.ControlMechanism);
        Assert.Contains("/health", plan.Verification);
        Assert.False(plan.UsesMachineLocalPathOrHostName);
        Assert.DoesNotContain(":\\", plan.ControlMechanism);
    }

    [Fact]
    public void LinuxHostDouble_ReturnsControlledSystemdRestartPlanWithoutMachineLocalValues()
    {
        var plan = RestartPlanner.Create(isWindows: false, isIis: false);

        Assert.Equal(RestartHostPlatform.LinuxSystemd, plan.Platform);
        Assert.Contains("systemd", plan.ControlMechanism);
        Assert.Contains("/health", plan.Verification);
        Assert.False(plan.UsesMachineLocalPathOrHostName);
    }

    [Fact]
    public void UnsupportedWindowsNonIisHost_ReturnsExplicitUnknownPlanRatherThanImprovisedRestart()
    {
        var plan = RestartPlanner.Create(isWindows: true, isIis: false);

        Assert.Equal(RestartHostPlatform.Unknown, plan.Platform);
        Assert.Contains("no controlled", plan.ControlMechanism);
    }
}
