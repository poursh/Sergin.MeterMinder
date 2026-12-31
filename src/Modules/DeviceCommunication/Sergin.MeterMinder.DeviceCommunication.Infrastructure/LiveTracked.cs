using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Sergin.SharedKernel.Infrastructure.Data.EFCore.Aggregates;

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure;

/// <summary>
/// Whether a tracked soft-deletable entity is live. Local holds the Unchanged entity a saved <c>Remove</c> leaves behind
/// (<c>SoftDeleteInterceptor</c> turns the delete into an update that stamps <c>deleted_at_utc</c>), and a pending
/// <c>Remove</c> is still Deleted, so a lookup that answers from the tracked set or from a tracked query must ask this.
/// </summary>
internal static class LiveTracked
{
    internal static bool IsLive<TEntity>(DbSet<TEntity> set, TEntity entity)
        where TEntity : class
        => IsLive(ContextOf(set).Entry(entity));

    internal static bool IsLive<TEntity>(EntityEntry<TEntity> entry)
        where TEntity : class
    {
        ArgumentNullException.ThrowIfNull(entry);

        return entry.State != EntityState.Deleted
            && entry.Property<DateTime?>(SoftDeleteColumns.DeletedAtUtc).CurrentValue is null;
    }

    /// <summary>Every tracked entry of the type, a pending <c>Remove</c> (Deleted, which <c>Local</c> leaves out) included.</summary>
    internal static IEnumerable<EntityEntry<TEntity>> Entries<TEntity>(DbSet<TEntity> set)
        where TEntity : class
        => ContextOf(set).ChangeTracker.Entries<TEntity>();

    internal static EntityEntry<TEntity> EntryOf<TEntity>(DbSet<TEntity> set, TEntity entity)
        where TEntity : class
        => ContextOf(set).Entry(entity);

    // The repositories see IDbContext (Set and Save only), so the context is reached through the set's own.
    private static DbContext ContextOf<TEntity>(DbSet<TEntity> set)
        where TEntity : class
        => ((IInfrastructure<IServiceProvider>)set).GetService<ICurrentDbContext>().Context;
}
