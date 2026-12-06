using Microsoft.EntityFrameworkCore;
using Sergin.MeterMinder.Connector.Application;
using Sergin.MeterMinder.Connector.Application.Configurations;
using Sergin.SharedKernel.Application.Aggregates;
using Sergin.SharedKernel.Infrastructure.Data.EFCore;
using Sergin.SharedKernel.Infrastructure.Data.EFCore.Outbox;

namespace Sergin.MeterMinder.Connector.Infrastructure.Data;

public interface IConnectorDbContext : IDbContext;

/// <summary>
/// The Connector module's context, schema <c>cn</c>. Opts into the outbox (<see cref="IOutboxDbContext"/>): the Connector
/// consumes DeviceManagement's device events and publishes meter readings, both through its own inbox and outbox tables.
/// </summary>
internal sealed class ConnectorDbContext(DbContextOptions<ConnectorDbContext> options)
    : SerginDbContext(options), IConnectorDbContext, IConnectorUnitOfWork, IOutboxDbContext
{
    public const string Schema = "cn";

    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    public DbSet<InboxMessage> InboxMessages => Set<InboxMessage>();

    protected override AggregateFeatureRegistry AggregateFeatures =>
        AggregateFeatureRegistry.FromAssemblies([ConnectorApplicationConfigurationsAssemblyReference.Assembly]);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);

        modelBuilder.ApplyConfigurationsFromAssembly(GetType().Assembly);
        modelBuilder.ApplyOutbox();

        base.OnModelCreating(modelBuilder);
    }
}
