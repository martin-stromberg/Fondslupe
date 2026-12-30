using System.Net;
using System.Text;
using Fondslupe.Web.Security;

namespace Fondslupe.Tests.Security;

public sealed class ClientSecurityStoreTests : TempDirectoryTest
{
    [Fact]
    public void TokenGeneration_UsesOpaqueHighEntropyTokens_AndStoresOnlySha256HashShape()
    {
        var tokens = Enumerable.Range(0, 100).Select(_ => ClientTokenService.GenerateToken()).ToArray();

        Assert.Equal(tokens.Length, tokens.Distinct(StringComparer.Ordinal).Count());
        Assert.All(tokens, token =>
        {
            Assert.StartsWith("flup_", token);
            Assert.Equal(48, token.Length);
            Assert.Equal(64, ClientTokenService.HashToken(token).Length);
        });
        Assert.True(ClientTokenService.FixedTimeEqualsHex(ClientTokenService.HashToken(tokens[0]), ClientTokenService.HashToken(tokens[0]).ToUpperInvariant()));
        Assert.False(ClientTokenService.FixedTimeEqualsHex(ClientTokenService.HashToken(tokens[0]), ClientTokenService.HashToken(tokens[1])));
    }

    [Fact]
    public void CreateClient_PersistsHashOnly_AndAuditNeverContainsPlaintextToken()
    {
        var store = CreateStore(TempRoot, out var database);
        var provisioned = store.CreateClient("agent", [ClientScopes.UpdateControl]);

        var databaseBytes = File.ReadAllBytes(database.GetDatabasePath());
        Assert.Equal(-1, IndexOf(databaseBytes, Encoding.UTF8.GetBytes(provisioned.Token)));
        Assert.DoesNotContain(provisioned.Token, string.Join('|', store.GetAuditEvents().SelectMany(FlattenAudit)));
        Assert.DoesNotContain(provisioned.Token, System.Text.Json.JsonSerializer.Serialize(store.ListClients()));
        Assert.Equal(ClientTokenService.HashToken(provisioned.Token), ReadSingleTokenHash(database.GetDatabasePath()));
    }

    [Fact]
    public void Authenticate_AllowsExactScope_AndUpdatesLastUsedAtomicallyWithAudit()
    {
        var store = CreateStore(TempRoot, out _);
        var provisioned = store.CreateClient("agent", [ClientScopes.UpdateControl]);

        var decision = Authenticate(store, provisioned.Token);

        Assert.True(decision.Allowed);
        Assert.Equal(provisioned.Client.Id, decision.ClientId);
        var reloaded = store.GetClient("agent");
        Assert.NotNull(reloaded!.LastUsedAtUtc);
        var audit = store.GetAuditEvents().First();
        Assert.Equal("http", audit.Surface);
        Assert.Equal("/api/update/status", audit.Endpoint);
        Assert.Equal("allowed", audit.Outcome);
        Assert.Equal(ClientScopes.UpdateControl, audit.RequiredScope);
    }

    [Fact]
    public void Authenticate_RejectsMissingMalformedWrongAndWrongScope_WithDistinctAuditSemantics()
    {
        var store = CreateStore(TempRoot, out _);
        var provisioned = store.CreateClient("agent", [ClientScopes.Admin]);

        Assert.Equal("CLIENT_TOKEN_MISSING", store.Authenticate(null, IPAddress.Loopback, "http", "/api/update/status", ClientScopes.UpdateControl).ErrorCode);
        Assert.Equal("CLIENT_TOKEN_MALFORMED", store.Authenticate("Bearer", IPAddress.Loopback, "http", "/api/update/status", ClientScopes.UpdateControl).ErrorCode);
        Assert.Equal("CLIENT_TOKEN_INVALID", Authenticate(store, ClientTokenService.GenerateToken()).ErrorCode);
        var wrongScope = Authenticate(store, provisioned.Token);
        Assert.Equal("CLIENT_SCOPE_FORBIDDEN", wrongScope.ErrorCode);
        Assert.Equal(403, wrongScope.HttpStatusCode);

        var audits = store.GetAuditEvents();
        Assert.Equal(4, audits.Count(e => e.Endpoint == "/api/update/status"));
        Assert.All(audits.Where(e => e.Endpoint == "/api/update/status"), e => Assert.Equal("denied", e.Outcome));
    }

    [Fact]
    public void ScopeMatrix_AdminAndOperationsScopesDoNotImplyUpdateControlOrEachOther()
    {
        var store = CreateStore(TempRoot, out _);
        var admin = store.CreateClient("admin-client", [ClientScopes.Admin]);
        var operationsRead = store.CreateClient("ops-read", [ClientScopes.OperationsRead]);

        Assert.Equal("CLIENT_SCOPE_FORBIDDEN", Authenticate(store, admin.Token).ErrorCode);
        Assert.Equal("CLIENT_SCOPE_FORBIDDEN", Authenticate(store, operationsRead.Token).ErrorCode);
        var readOnlyCannotControl = store.Authenticate(
            $"Bearer {operationsRead.Token}",
            IPAddress.Loopback,
            "http",
            "/api/operations/alerts/example/acknowledge",
            ClientScopes.OperationsControl);
        Assert.Equal("CLIENT_SCOPE_FORBIDDEN", readOnlyCannotControl.ErrorCode);
        Assert.False(ClientScopes.IsKnown("operations:write"));
        Assert.Contains(ClientScopes.OperationsRead, ClientScopes.All);
        Assert.Contains(ClientScopes.OperationsControl, ClientScopes.All);
    }

    [Fact]
    public void RotationRevokeAndDelete_AreEffectiveAtTheImmediatelyFollowingRequest()
    {
        var store = CreateStore(TempRoot, out _);
        var provisioned = store.CreateClient("agent", [ClientScopes.UpdateControl]);
        Assert.True(Authenticate(store, provisioned.Token).Allowed);

        var rotated = store.RotateClient("agent");
        Assert.Equal("CLIENT_TOKEN_INVALID", Authenticate(store, provisioned.Token).ErrorCode);
        Assert.True(Authenticate(store, rotated.Token).Allowed);

        store.RevokeClient("agent");
        Assert.Equal("CLIENT_REVOKED", Authenticate(store, rotated.Token).ErrorCode);

        store.DeleteClient("agent");
        Assert.Equal("CLIENT_DELETED", Authenticate(store, rotated.Token).ErrorCode);
        Assert.Single(store.ListClients());
        Assert.Equal("deleted", store.GetClient("agent")!.Status);
    }

    [Fact]
    public void IpRules_SupportExactAndCidrRules_AndChangesApplyWithoutRotation()
    {
        var store = CreateStore(TempRoot, out _);
        var provisioned = store.CreateClient("agent", [ClientScopes.UpdateControl], ["10.20.30.40", "2001:db8::/32"]);

        Assert.True(Authenticate(store, provisioned.Token, "10.20.30.40").Allowed);
        Assert.True(Authenticate(store, provisioned.Token, "2001:db8::1").Allowed);
        Assert.Equal("CLIENT_IP_FORBIDDEN", Authenticate(store, provisioned.Token, "10.20.30.41").ErrorCode);
        Assert.Equal("CLIENT_IP_FORBIDDEN", Authenticate(store, provisioned.Token, null).ErrorCode);

        var updated = store.SetIpRules("agent", ["192.0.2.0/24"], ["10.20.30.40"]);
        Assert.Contains("192.0.2.0/24", updated.IpRules);
        Assert.DoesNotContain("10.20.30.40", updated.IpRules);
        Assert.True(Authenticate(store, provisioned.Token, "192.0.2.44").Allowed);
        Assert.Equal("CLIENT_IP_FORBIDDEN", Authenticate(store, provisioned.Token, "10.20.30.40").ErrorCode);
    }

    [Fact]
    public async Task ManipulatedStoredHashAndRotationNearParallelRequests_NeverKeepOldTokenValidAfterCommit()
    {
        var store = CreateStore(TempRoot, out var database);
        var provisioned = store.CreateClient("agent", [ClientScopes.UpdateControl]);

        using (var connection = database.OpenConnection())
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "UPDATE clients SET token_hash = $hash WHERE id = $id";
            command.Parameters.AddWithValue("$hash", new string('0', 64));
            command.Parameters.AddWithValue("$id", provisioned.Client.Id);
            command.ExecuteNonQuery();
        }

        Assert.Equal("CLIENT_TOKEN_INVALID", Authenticate(store, provisioned.Token).ErrorCode);

        using (var connection = database.OpenConnection())
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "UPDATE clients SET token_hash = $hash WHERE id = $id";
            command.Parameters.AddWithValue("$hash", ClientTokenService.HashToken(provisioned.Token));
            command.Parameters.AddWithValue("$id", provisioned.Client.Id);
            command.ExecuteNonQuery();
        }

        var parallelUse = Enumerable.Range(0, 16)
            .Select(_ => Task.Run(() => Authenticate(store, provisioned.Token)))
            .ToArray();
        var rotated = store.RotateClient("agent");
        await Task.WhenAll(parallelUse);

        Assert.Equal("CLIENT_TOKEN_INVALID", Authenticate(store, provisioned.Token).ErrorCode);
        Assert.True(Authenticate(store, rotated.Token).Allowed);
    }

    [Fact]
    public void SetScopes_AddsAndRemovesOnlyNamedScopesWithoutRotation()
    {
        var store = CreateStore(TempRoot, out _);
        var provisioned = store.CreateClient("agent", [ClientScopes.Admin]);
        var hashBefore = ReadSingleTokenHash(TestDatabase.CreateInitializer(TempRoot).GetDatabasePath());

        var updated = store.SetScopes("agent", [ClientScopes.UpdateControl, ClientScopes.OperationsRead], [ClientScopes.Admin]);

        Assert.Equal([ClientScopes.OperationsRead, ClientScopes.UpdateControl], updated.Scopes);
        Assert.True(Authenticate(store, provisioned.Token).Allowed);
        Assert.Equal(hashBefore, ReadSingleTokenHash(TestDatabase.CreateInitializer(TempRoot).GetDatabasePath()));
    }

    [Fact]
    public void Provisioning_RejectsUnknownScopesInvalidIpRulesAndDuplicateNamesWithoutPartialWrites()
    {
        var store = CreateStore(TempRoot, out _);
        var provisioned = store.CreateClient("agent", [ClientScopes.UpdateControl]);

        Assert.Throws<InvalidOperationException>(() => store.CreateClient($"copy-{provisioned.Token}-suffix", [ClientScopes.UpdateControl]));
        Assert.Throws<InvalidOperationException>(() => store.CreateClient("other", ["update:control,analysis:read"]));
        Assert.Throws<InvalidOperationException>(() => store.CreateClient("other", [ClientScopes.UpdateControl], ["not-an-ip"]));
        Assert.Throws<InvalidOperationException>(() => store.CreateClient("AGENT", [ClientScopes.UpdateControl]));
        Assert.Single(store.ListClients());
    }

    private static ClientSecurityStore CreateStore(string directory, out Fondslupe.Web.Infrastructure.DatabaseInitializer database)
    {
        database = TestDatabase.CreateInitializer(directory);
        database.Initialize();
        return new ClientSecurityStore(database);
    }

    private static ClientAccessDecision Authenticate(ClientSecurityStore store, string token, string? remoteIp = "127.0.0.1")
    {
        return store.Authenticate(
            $"Bearer {token}",
            remoteIp is null ? null : IPAddress.Parse(remoteIp),
            "http",
            "/api/update/status",
            ClientScopes.UpdateControl);
    }

    private static int IndexOf(byte[] haystack, byte[] needle)
    {
        for (var index = 0; index <= haystack.Length - needle.Length; index++)
        {
            if (haystack.AsSpan(index, needle.Length).SequenceEqual(needle))
            {
                return index;
            }
        }

        return -1;
    }

    private static IEnumerable<string?> FlattenAudit(ClientAuditEvent audit)
    {
        yield return audit.Surface;
        yield return audit.Endpoint;
        yield return audit.ClientName;
        yield return audit.RequiredScope;
        yield return audit.Outcome;
        yield return audit.Reason;
        yield return audit.RemoteIp;
    }

    private static string ReadSingleTokenHash(string databasePath)
    {
        using var connection = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={databasePath};Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT token_hash FROM clients LIMIT 1";
        return (string)command.ExecuteScalar()!;
    }
}
