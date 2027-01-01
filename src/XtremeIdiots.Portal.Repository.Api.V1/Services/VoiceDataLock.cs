using Microsoft.EntityFrameworkCore;
using XtremeIdiots.Portal.Repository.DataLib;

namespace XtremeIdiots.Portal.Repository.Api.V1.Services;

internal static class VoiceDataLock
{
    // Identity creation, snapshot replacement and erasure share a transaction-owned lock.
    public static async Task AcquireAsync(PortalDbContext context, CancellationToken cancellationToken)
    {
        if (!context.Database.IsSqlServer())
        {
            return;
        }

        var results = await context.Database.SqlQuery<int>(
            $"""
             DECLARE @result int;
             EXEC @result = sys.sp_getapplock
                 @Resource = 'voice-data',
                 @LockMode = 'Exclusive',
                 @LockOwner = 'Transaction',
                 @LockTimeout = 10000;
             SELECT @result AS [Value];
             """).ToListAsync(cancellationToken).ConfigureAwait(false);
        if (results.Single() < 0)
        {
            throw new InvalidOperationException("Could not acquire the voice data reconciliation lock.");
        }
    }
}
