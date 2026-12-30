namespace Fondslupe.Tests.Conventions;

/// <summary>
/// Guards the public-repository hygiene: no committed source/config file may contain
/// machine-local paths, infrastructure hostnames or secret-looking material (AC 1.6).
/// Abstract references like documentation examples with placeholders are allowed.
/// </summary>
public sealed class RepositoryHygieneTests
{
    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Fondslupe.slnx")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);
        return directory!.FullName;
    }

    private static readonly string[] ForbiddenContentPatterns =
    {
        @"C:\Users\",
        @"c:\users\",
        @"D:\Repositories",
        @"d:\repositories",
        "ghp_",
        "github_pat_",
        "-----BEGIN",
        "localhost:88",
        @"Y:\",
    };

    private static IEnumerable<string> EnumerateTrackedTextFiles(string root)
    {
        var excluded = new[]
        {
            $"{Path.DirectorySeparatorChar}.git{Path.DirectorySeparatorChar}",
            $"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}",
            $"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}",
            $"{Path.DirectorySeparatorChar}node_modules{Path.DirectorySeparatorChar}",
        };
        var binaryExtensions = new[] { ".png", ".jpg", ".zip", ".ico", ".dll", ".nupkg" };

        foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
        {
            if (excluded.Any(e => file.Contains(e)))
            {
                continue;
            }

            if (binaryExtensions.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase))
            {
                continue;
            }

            yield return file;
        }
    }

    [Fact]
    public void Repository_ContainsNoLocalPathsSecretsOrInstanceDetails()
    {
        var root = FindRepositoryRoot();
        var violations = new List<string>();

        foreach (var file in EnumerateTrackedTextFiles(root))
        {
            // The guard itself names the forbidden patterns and is the single allowed location.
            // The CI hygiene-scan workflow steps name the same patterns as scan input;
            // they are the scanning mechanism itself, not scanned content.
            if (file.EndsWith("RepositoryHygieneTests.cs", StringComparison.Ordinal)
                || file.Replace('\\', '/').EndsWith(".github/workflows/pr-ci.yml", StringComparison.Ordinal)
                || file.Replace('\\', '/').EndsWith(".github/workflows/staging-ci.yml", StringComparison.Ordinal))
            {
                continue;
            }

            string content;
            try
            {
                content = File.ReadAllText(file);
            }
            catch (IOException)
            {
                continue;
            }

            foreach (var pattern in ForbiddenContentPatterns)
            {
                if (content.Contains(pattern, StringComparison.OrdinalIgnoreCase))
                {
                    violations.Add($"{Path.GetRelativePath(root, file)}: contains '{pattern}'");
                }
            }
        }

        Assert.True(violations.Count == 0,
            "Public-repository hygiene violation: " + string.Join("; ", violations));
    }
}
