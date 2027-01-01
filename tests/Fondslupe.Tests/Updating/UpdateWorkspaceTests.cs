using Fondslupe.Web.Updating;

namespace Fondslupe.Tests.Updating;

public sealed class UpdateWorkspaceTests : TempDirectoryTest
{
    [Fact]
    public void EnsureWritable_CreatesWorkspace()
    {
        var workspace = Path.Combine(TempRoot, "workspace");

        UpdateWorkspace.EnsureWritable(workspace);

        Assert.True(Directory.Exists(workspace));
    }

    [Fact]
    public void EnsureWritable_UnwritableWorkspace_FailsControlledAndDoesNotInstallSilently()
    {
        Directory.CreateDirectory(TempRoot);
        var blockingFile = Path.Combine(TempRoot, "occupied");
        File.WriteAllText(blockingFile, "file-not-directory");
        var impossibleWorkspace = Path.Combine(blockingFile, "update");

        var exception = Assert.Throws<InvalidOperationException>(() => UpdateWorkspace.EnsureWritable(impossibleWorkspace));

        Assert.Contains("update workspace is not writable", exception.Message);
    }
}
