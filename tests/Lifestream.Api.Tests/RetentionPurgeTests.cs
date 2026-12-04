using System.Globalization;
using Lifestream.Api.Infrastructure;
using Lifestream.Api.Tests.Support;
using Lifestream.Contracts;
using Lifestream.Contracts.Auth;
using Lifestream.Data;
using Lifestream.Domain;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Lifestream.Api.Tests;

public sealed class RetentionPurgeFixture : ApiFixture;

/// <summary>docs/data-retention.md: refresh tokens go 30 days after they expire, audit rows after 12 months, for every account.</summary>
public sealed class RetentionPurgeTests(RetentionPurgeFixture fx) : IClassFixture<RetentionPurgeFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Sql(DateTime utc) => "'" + utc.ToString("yyyy-MM-ddTHH:mm:ss.fff", CultureInfo.InvariantCulture) + "'";

    private async Task<string> AddTokenAsync(int staffId, DateTime expiresUtc)
    {
        var hash = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N");
        await fx.Db.ExecuteAsync(
            $"INSERT INTO RefreshToken (StaffId, FamilyId, TokenHash, CreatedAtUtc, ExpiresAtUtc) VALUES ({staffId}, NEWID(), '{hash}', {Sql(expiresUtc.AddDays(-7))}, {Sql(expiresUtc)})",
            Ct);
        return hash;
    }

    private async Task<int> AddAuditAsync(DateTime occurredUtc)
    {
        await fx.Db.ExecuteAsync($"INSERT INTO AuditLog (StaffId, Action, Entity, EntityId, OccurredAtUtc) VALUES (NULL, 'Update', 'RetentionTest', 1, {Sql(occurredUtc)})", Ct);
        return await fx.Db.ScalarAsync<int>("SELECT MAX(Id) FROM AuditLog WHERE Entity = 'RetentionTest'", Ct);
    }

    private Task<int> TokenCountAsync(string hash) => fx.Db.ScalarAsync<int>($"SELECT COUNT(*) FROM RefreshToken WHERE TokenHash = '{hash}'", Ct);

    private Task<int> AuditCountAsync(int id) => fx.Db.ScalarAsync<int>($"SELECT COUNT(*) FROM AuditLog WHERE Id = {id}", Ct);

    [Fact]
    public async Task Purge_DeletesOnlyTokensExpiredOver30Days_AndAuditOverAYear_AtMostHourly()
    {
        var staff = await fx.AddStaffAsync(Role.Staff);
        var now = fx.Clock.GetUtcNow().UtcDateTime;
        var longExpired = await AddTokenAsync(staff.Id, now - RetentionPurge.RefreshTokenGrace - TimeSpan.FromDays(1));
        var recentlyExpired = await AddTokenAsync(staff.Id, now - RetentionPurge.RefreshTokenGrace + TimeSpan.FromDays(1));
        var valid = await AddTokenAsync(staff.Id, now.AddDays(5));
        var oldAudit = await AddAuditAsync(now - RetentionPurge.AuditLogKept - TimeSpan.FromDays(1));
        var keptAudit = await AddAuditAsync(now - RetentionPurge.AuditLogKept + TimeSpan.FromDays(1));

        using var cache = new MemoryCache(new MemoryCacheOptions());
        await using var scope = fx.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LifestreamDbContext>();
        var purge = new RetentionPurge(db, fx.Clock, cache, NullLogger<RetentionPurge>.Instance);
        await purge.RunIfDueAsync(Ct);

        Assert.Equal(0, await TokenCountAsync(longExpired));
        Assert.Equal(1, await TokenCountAsync(recentlyExpired));
        Assert.Equal(1, await TokenCountAsync(valid));
        Assert.Equal(0, await AuditCountAsync(oldAudit));
        Assert.Equal(1, await AuditCountAsync(keptAudit));

        // Within the hour nothing runs again; after it, the next call does.
        var lateArrival = await AddTokenAsync(staff.Id, now - RetentionPurge.RefreshTokenGrace - TimeSpan.FromDays(2));
        await purge.RunIfDueAsync(Ct);
        Assert.Equal(1, await TokenCountAsync(lateArrival));
        fx.Clock.Advance(RetentionPurge.Every + TimeSpan.FromMinutes(1));
        await purge.RunIfDueAsync(Ct);
        Assert.Equal(0, await TokenCountAsync(lateArrival));
    }

    [Fact]
    public async Task ASignIn_RunsThePurge()
    {
        var staff = await fx.AddStaffAsync(Role.Staff);
        fx.Clock.Advance(RetentionPurge.Every + TimeSpan.FromMinutes(1)); // past any purge an earlier test of this class ran
        var now = fx.Clock.GetUtcNow().UtcDateTime;
        var longExpired = await AddTokenAsync(staff.Id, now - RetentionPurge.RefreshTokenGrace - TimeSpan.FromDays(1));

        using var client = fx.NewClient();
        using var response = await client.PostApi(ApiRoutes.AuthLogin, new LoginRequest(staff.Username, ApiFixture.Password));
        response.EnsureSuccessStatusCode();

        Assert.Equal(0, await TokenCountAsync(longExpired));
    }
}
