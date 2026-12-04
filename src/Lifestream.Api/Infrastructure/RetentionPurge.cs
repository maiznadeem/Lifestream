using System.Runtime.CompilerServices;
using Lifestream.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace Lifestream.Api.Infrastructure;

/// <summary>
/// Keeps the two tables that only ever grow inside the rule of docs/data-retention.md. The daily demo reset empties them for everyone
/// but the protected owner; this covers the owner, and every account when the demo is off.
/// <list type="bullet">
/// <item>Refresh tokens: deleted <see cref="RefreshTokenGrace"/> after they expire. An expired token is refused either way; the grace
/// keeps a used token on file for a while, so a stolen copy that comes back still ends its whole session.</item>
/// <item>Audit log: rows older than <see cref="AuditLogKept"/> are deleted.</item>
/// </list>
/// There is no timer (it would wake the paused database): a sign-in or a token refresh runs it, at most once per <see cref="Every"/> per
/// process, and at most <see cref="Batch"/> rows per table each time. A failure is logged and never fails the sign-in.
/// </summary>
public sealed partial class RetentionPurge(LifestreamDbContext db, TimeProvider time, IMemoryCache cache, ILogger<RetentionPurge> logger)
{
    public static readonly TimeSpan Every = TimeSpan.FromHours(1);
    public static readonly TimeSpan RefreshTokenGrace = TimeSpan.FromDays(30);
    public static readonly TimeSpan AuditLogKept = TimeSpan.FromDays(365);
    public const int Batch = 500;

    public async Task RunIfDueAsync(CancellationToken ct)
    {
        var now = time.GetUtcNow().UtcDateTime;

        // When this process last purged (kept in the process-wide cache object, as the demo denylist does); a restart purges on first use.
        var gate = cache.GetOrCreate("lifestream.retention-purge", _ => new StrongBox<long>())!;
        var last = Interlocked.Read(ref gate.Value);
        if (last != 0 && Math.Abs(now.Ticks - last) < Every.Ticks || Interlocked.CompareExchange(ref gate.Value, now.Ticks, last) != last)
        {
            return;
        }

        try
        {
            var tokenCutoff = now - RefreshTokenGrace;
            var tokens = await db.RefreshTokens.Where(t => t.ExpiresAtUtc < tokenCutoff).OrderBy(t => t.ExpiresAtUtc).Take(Batch).ExecuteDeleteAsync(ct);
            var auditCutoff = now - AuditLogKept;
            var audit = await db.AuditLogs.Where(a => a.OccurredAtUtc < auditCutoff).OrderBy(a => a.OccurredAtUtc).Take(Batch).ExecuteDeleteAsync(ct);
            if (tokens + audit > 0)
            {
                LogPurged(logger, tokens, audit);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogFailed(logger, exception.GetType().Name);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Retention purge deleted {Tokens} expired refresh tokens and {Audit} audit rows older than a year")]
    private static partial void LogPurged(ILogger logger, int tokens, int audit);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Retention purge failed: {ExceptionType}; the next sign-in after the interval tries again")]
    private static partial void LogFailed(ILogger logger, string exceptionType);
}
