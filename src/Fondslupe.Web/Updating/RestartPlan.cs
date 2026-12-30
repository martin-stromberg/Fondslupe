namespace Fondslupe.Web.Updating;

/// <summary>Abstract host platform families supported by the controlled restart integration.</summary>
public enum RestartHostPlatform
{
    /// <summary>Windows IIS / ASP.NET Core Module hosting.</summary>
    WindowsIis,

    /// <summary>Linux systemd service hosting.</summary>
    LinuxSystemd,

    /// <summary>Unsupported or not yet identified hosting.</summary>
    Unknown,
}

/// <summary>Machine-local-detail-free restart plan for the updater boundary.</summary>
public sealed record RestartPlan(
    RestartHostPlatform Platform,
    string ControlMechanism,
    string Verification,
    bool UsesMachineLocalPathOrHostName);

/// <summary>Creates platform-aware restart plans without embedding machine-local values.</summary>
public static class RestartPlanner
{
    /// <summary>Creates the abstract restart plan for the described host.</summary>
    public static RestartPlan Create(bool isWindows, bool isIis)
    {
        if (isWindows && isIis)
        {
            return new RestartPlan(
                RestartHostPlatform.WindowsIis,
                "msTools.Updater ANCM/IIS-aware detached installation script with controlled application offline/restart handling",
                "post-update /health response and package version",
                false);
        }

        if (!isWindows)
        {
            return new RestartPlan(
                RestartHostPlatform.LinuxSystemd,
                "msTools.Updater systemd-unit-aware detached installation script with controlled service stop/start",
                "post-update /health response and package version",
                false);
        }

        return new RestartPlan(
            RestartHostPlatform.Unknown,
            "no controlled restart integration available",
            "manual operator verification required",
            false);
    }

    /// <summary>Creates the plan of the current process host.</summary>
    public static RestartPlan ForCurrentProcess()
    {
        var isIis = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ASPNETCORE_PORT"))
            || !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ASPNETCORE_IIS_HTTPAUTH"));
        return Create(OperatingSystem.IsWindows(), isIis);
    }
}
