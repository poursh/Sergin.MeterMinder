using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Sergin.SharedKernel.Infrastructure.Data.EFCore.Aggregates;

namespace Sergin.MeterMinder.Connector.Infrastructure;

/// <summary>
/// Whether a tracked soft-deletable entity is live. Local holds the Unchanged entity a saved <c>Remove</c> leaves behind
/// (<c>SoftDeleteInterceptor</c> turns the delete into an update that stamps <c>deleted_at_utc</c>), and a pending
/// <c>Remove</c> is still Deleted, so a lookup that answers from the tracked set or from a tracked query must ask this.
/// </summary>
internal static class LiveTracked
{
    internal static bool IsLive<TEntity>(DbSet<TEntity> set, TEntity entity)
        where TEntity : class
    {
        // The repositories see IDbContext (Set and Save only), so the entry is reached through the set's own context.
        EntityEntry<TEntity> entry = ((IInfrastructure<IServiceProvider>)set).GetService<ICurrentDbContext>().Context.Entry(entity);

        return entry.State != EntityState.Deleted
            && entry.Property<DateTime?>(SoftDeleteColumns.DeletedAtUtc).CurrentValue is null;
    }
}
