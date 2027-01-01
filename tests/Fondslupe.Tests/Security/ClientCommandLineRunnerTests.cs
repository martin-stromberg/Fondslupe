using System.Text.Json;
using Fondslupe.Web.Security;

namespace Fondslupe.Tests.Security;

public sealed class ClientCommandLineRunnerTests : TempDirectoryTest
{
    [Fact]
    public async Task CreateListSetScopesRevokeRotateAndDelete_UseLocalDatabaseWithoutNetworkSurface()
    {
        var dataDirectory = Path.Combine(TempRoot, "data");
        var create = await Run(dataDirectory, "clients", "create", "--name", "agent", "--scopes", "update:control");
        Assert.Equal(0, create.ExitCode);
        using var createJson = JsonDocument.Parse(create.Stdout);
        var token = createJson.RootElement.GetProperty("token").GetString()!;
        Assert.StartsWith("flup_", token);
        Assert.Equal("one-time-only", createJson.RootElement.GetProperty("tokenDisplay").GetString());

        var list = await Run(dataDirectory, "clients", "list");
        Assert.Equal(0, list.ExitCode);
        Assert.Contains("agent", list.Stdout);
        Assert.DoesNotContain(token, list.Stdout);
        Assert.DoesNotContain("tokenHash", list.Stdout, StringComparison.OrdinalIgnoreCase);

        var setScopes = await Run(dataDirectory, "clients", "set-scopes", "--name", "agent", "--add", "operations:read", "--remove", "update:control");
        Assert.Equal(0, setScopes.ExitCode);
        using var scopedJson = JsonDocument.Parse(setScopes.Stdout);
        var scopes = scopedJson.RootElement.GetProperty("scopes").EnumerateArray().Select(e => e.GetString()!).ToArray();
        Assert.Equal(["operations:read"], scopes);
        Assert.DoesNotContain(token, setScopes.Stdout);

        var revoke = await Run(dataDirectory, "clients", "revoke", "--name", "agent");
        Assert.Equal(0, revoke.ExitCode);
        Assert.Contains("revoked", revoke.Stdout);

        var rotate = await Run(dataDirectory, "clients", "rotate", "--name", "agent");
        Assert.Equal(0, rotate.ExitCode);
        using var rotateJson = JsonDocument.Parse(rotate.Stdout);
        var rotatedToken = rotateJson.RootElement.GetProperty("token").GetString()!;
        Assert.NotEqual(token, rotatedToken);

        var delete = await Run(dataDirectory, "clients", "delete", "--name", "agent");
        Assert.Equal(0, delete.ExitCode);
        Assert.Contains("deleted", delete.Stdout);

        var finalList = await Run(dataDirectory, "clients", "list");
        Assert.DoesNotContain(token, finalList.Stdout);
        Assert.DoesNotContain(rotatedToken, finalList.Stdout);
    }

    [Fact]
    public async Task SetIpRules_ChangesRestrictionsWithoutPrintingOrRotatingToken()
    {
        var dataDirectory = Path.Combine(TempRoot, "data");
        var create = await Run(dataDirectory, "clients", "create", "--name", "agent", "--scopes", "update:control", "--ip-rule", "10.0.0.0/8");
        var token = JsonDocument.Parse(create.Stdout).RootElement.GetProperty("token").GetString()!;

        var change = await Run(dataDirectory, "clients", "set-ip-rules", "--name", "agent", "--add", "192.0.2.0/24", "--remove", "10.0.0.0/8");

        Assert.Equal(0, change.ExitCode);
        Assert.Contains("192.0.2.0/24", change.Stdout);
        Assert.DoesNotContain(token, change.Stdout);
    }

    [Fact]
    public async Task InvalidCommandsAndUnknownScopes_ReturnOperatorErrorWithoutTokenOutput()
    {
        var dataDirectory = Path.Combine(TempRoot, "data");

        var invalidScope = await Run(dataDirectory, "clients", "create", "--name", "agent", "--scopes", "superuser");
        Assert.Equal(2, invalidScope.ExitCode);
        Assert.Contains("Unknown client scope", invalidScope.Stderr);

        var missingValue = await Run(dataDirectory, "clients", "list", "--data-directory");
        Assert.Equal(2, missingValue.ExitCode);
        Assert.Contains("Missing value for option --data-directory", missingValue.Stderr);

        var wrongOptionDataDirectory = Path.Combine(TempRoot, "wrong-option-data");
        var wrongOption = await Run(wrongOptionDataDirectory, "clients", "create", "--name", "agent", "--add", "update:control");
        Assert.Equal(2, wrongOption.ExitCode);
        Assert.Contains("not valid for clients create", wrongOption.Stderr);
        Assert.False(Directory.Exists(wrongOptionDataDirectory));

        var usageOut = new StringWriter();
        var usageErr = new StringWriter();
        var usageExit = await ClientCommandLineRunner.RunAsync(["clients"], usageOut, usageErr, contentRoot: Directory.GetCurrentDirectory());
        Assert.Equal(2, usageExit);
        Assert.Contains("Usage:", usageErr.ToString());

        var untouchedDataDirectory = Path.Combine(TempRoot, "must-not-be-created");
        var malformedOut = new StringWriter();
        var malformedErr = new StringWriter();
        var malformedExit = await ClientCommandLineRunner.RunAsync(
            ["clients", "bogus", "--data-directory", untouchedDataDirectory],
            malformedOut,
            malformedErr,
            contentRoot: Directory.GetCurrentDirectory());
        Assert.Equal(2, malformedExit);
        Assert.Contains("Usage:", malformedErr.ToString());
        Assert.False(Directory.Exists(untouchedDataDirectory));
    }

    [Fact]
    public async Task ProvisionedTokenAppearsExactlyOnceAcrossOneTimeCliOutput_AndNeverInPersistentAudit()
    {
        var dataDirectory = Path.Combine(TempRoot, "data");
        var create = await Run(dataDirectory, "clients", "create", "--name", "agent", "--scopes", "update:control");
        var token = JsonDocument.Parse(create.Stdout).RootElement.GetProperty("token").GetString()!;

        Assert.Equal(1, CountOccurrences(create.Stdout, token));

        var database = TestDatabase.CreateInitializer(dataDirectory);
        var store = new ClientSecurityStore(database);
        var auditText = string.Join('|', store.GetAuditEvents().Select(e => $"{e.Surface}|{e.Endpoint}|{e.ClientName}|{e.Outcome}|{e.Reason}|{e.RemoteIp}"));
        Assert.Contains("clients.create", auditText);
        Assert.DoesNotContain(token, auditText);
    }

    private static async Task<CliResult> Run(string dataDirectory, params string[] args)
    {
        var stdout = new StringWriter();
        var stderr = new StringWriter();
        var fullArgs = args.Concat(["--data-directory", dataDirectory]).ToArray();
        var exitCode = await ClientCommandLineRunner.RunAsync(fullArgs, stdout, stderr, contentRoot: Directory.GetCurrentDirectory());
        return new CliResult(exitCode, stdout.ToString(), stderr.ToString());
    }

    private static int CountOccurrences(string text, string value)
    {
        var count = 0;
        var index = 0;
        while ((index = text.IndexOf(value, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += value.Length;
        }

        return count;
    }

    private sealed record CliResult(int ExitCode, string Stdout, string Stderr);
}
