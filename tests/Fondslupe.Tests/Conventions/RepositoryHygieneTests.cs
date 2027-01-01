using System.Diagnostics;

namespace Fondslupe.Tests.Conventions;

/// <summary>
/// Guards the public-repository hygiene: no committed source/config file may contain
/// machine-local paths, infrastructure hostnames or secret-looking material (AC 1.6).
/// Abstract references like documentation examples with placeholders are allowed.
/// The scan covers the committed state plus untracked-but-committable files (git ls-files
/// --cached --others --exclude-standard): ignored local build artifacts (for example coverage
/// output under TestResults/) are not commit content and must not fail the guard — while every
/// tracked or committable file keeps being scanned strictly.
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

    /// <summary>
    /// Enumerates the git-tracked files plus untracked-but-committable files of the working
    /// tree (everything git would accept into a commit). Ignored artifacts — the coverage
    /// output under TestResults/ being the relevant case — are never part of that set.
    /// Falls back to a strict full file-system enumeration only when git metadata or the git
    /// executable is missing (for example a plain source archive); the fallback errs strict.
    /// </summary>
    private static IEnumerable<string> EnumerateTrackedTextFiles(string root)
    {
        var tracked = TryEnumerateGitTrackedFiles(root);
        var files = tracked ?? EnumerateAllFilesStrict(root);
        var binaryExtensions = new[] { ".png", ".jpg", ".zip", ".ico", ".dll", ".nupkg" };
        foreach (var file in files)
        {
            if (binaryExtensions.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase))
            {
                continue;
            }

            yield return file;
        }
    }

    private static string[]? TryEnumerateGitTrackedFiles(string root)
    {
        if (!Directory.Exists(Path.Combine(root, ".git")) && !File.Exists(Path.Combine(root, ".git")))
        {
            // A plain source archive without git metadata has no committed state to scan.
            return null;
        }

        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = "git",
                Arguments = "ls-files -z --cached --others --exclude-standard",
                WorkingDirectory = root,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            using var process = Process.Start(startInfo);
            if (process is null)
            {
                return null;
            }

            var output = process.StandardOutput.ReadToEnd();
            process.WaitForExit(milliseconds: 30000);
            if (process.ExitCode != 0)
            {
                return null;
            }

            return output
                .Split('\0', StringSplitOptions.RemoveEmptyEntries)
                .Select(relative => Path.GetFullPath(Path.Combine(root, relative)))
                .Where(File.Exists)
                .ToArray();
        }
        catch (Exception)
        {
            // git executable missing or unusable: the strict fallback below applies.
            return null;
        }
    }

    private static IEnumerable<string> EnumerateAllFilesStrict(string root)
    {
        var excluded = new[]
        {
            $"{Path.DirectorySeparatorChar}.git{Path.DirectorySeparatorChar}",
            $"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}",
            $"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}",
            $"{Path.DirectorySeparatorChar}node_modules{Path.DirectorySeparatorChar}",
        };

        foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
        {
            if (excluded.Any(e => file.Contains(e)))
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

    [Fact]
    public void TrackedFileEnumeration_CoversCommittedStateAndSkipsIgnoredArtifacts()
    {
        // Non-vacuous regression proof of the enumeration logic itself: this very test file is
        // committed and must be enumerated, while ignored local coverage artifacts (the cause
        // of the repeated-coverage-run failure) must never enter the scan set even when present.
        var root = FindRepositoryRoot();
        var files = EnumerateTrackedTextFiles(root).ToArray();

        Assert.True(files.Length > 100, $"The committed-state scan must cover the real repository, found only {files.Length} files.");
        Assert.Contains(files, file => file.EndsWith("RepositoryHygieneTests.cs", StringComparison.Ordinal));
        Assert.DoesNotContain(files, file => file.Contains($"{Path.DirectorySeparatorChar}TestResults{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
            || file.Contains("/TestResults/", StringComparison.Ordinal));
    }
}
