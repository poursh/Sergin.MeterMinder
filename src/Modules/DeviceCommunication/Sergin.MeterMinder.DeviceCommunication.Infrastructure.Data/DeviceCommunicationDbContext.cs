using Sergin.SharedKernel.Application.Concurrency;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Sergin.MeterMinder.DeviceCommunication.Application;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations;
using Sergin.MeterMinder.DeviceCommunication.Domain.CosemRequests;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data.DeviceModelProfiles;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data.DeviceProfiles;
using Sergin.SharedKernel.Application.Aggregates;
using Sergin.SharedKernel.Application.Tasks;
using Sergin.SharedKernel.Domain.Tasks;
using Sergin.SharedKernel.Infrastructure.Data.EFCore;
using Sergin.SharedKernel.Infrastructure.Data.EFCore.Outbox;
using Sergin.SharedKernel.Infrastructure.Data.EFCore.Tasks;

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data;

public interface IDeviceCommunicationDbContext : IDbContext;

/// <summary>
/// The Device Communication module's context, schema <c>dc</c>. Opts into the outbox (<see cref="IOutboxDbContext"/>): the Connector
/// consumes DeviceManagement's device events and publishes meter readings, both through its own inbox and outbox tables.
/// It also holds the host's Data Protection key ring (<see cref="IDataProtectionKeyContext"/>, <c>dc.data_protection_keys</c>),
/// which <see cref="DeviceKeyProtector"/> protects the device keys with. It opts into tasks (<see cref="ITasksDbContext"/>)
/// for Sync from Device Management: the four task tables live in <c>dc</c>, added by the <c>AddTasks</c> migration, and the
/// aggregate features include SharedKernel's task configurations, as an opting-in context must.
/// </summary>
internal sealed class DeviceCommunicationDbContext(DbContextOptions<DeviceCommunicationDbContext> options, DeviceKeyProtector keyProtector)
    : SerginDbContext(options), IDeviceCommunicationDbContext, IDeviceCommunicationUnitOfWork, IOutboxDbContext, IDataProtectionKeyContext, ITasksDbContext
{
    public const string Schema = "dc";

    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    public DbSet<InboxMessage> InboxMessages => Set<InboxMessage>();

    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    public DbSet<TaskSchedule> TaskSchedules => Set<TaskSchedule>();

    public DbSet<TaskRun> TaskRuns => Set<TaskRun>();

    public DbSet<TaskRunItem> TaskRunItems => Set<TaskRunItem>();

    public DbSet<CosemRequest> CosemRequests => Set<CosemRequest>();

    /// <summary>The model's key converter holds it, so it is part of the model's cache key (<see cref="DeviceCommunicationModelCacheKeyFactory"/>).</summary>
    internal DeviceKeyProtector KeyProtector => keyProtector;

    // By equality, not prefix: pk_device is a prefix of pk_device_model and pk_device_profile.
    private static readonly HashSet<string> copyPrimaryKeys = new(StringComparer.Ordinal) { "pk_device", "pk_device_model", "pk_firmware_version", "pk_manufacturer" };

    public async Task<bool> TrySaveSyncAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (ConcurrencyConflictException)
        {
            // A copied row changed or went (its source time is the concurrency token) since the caller loaded it; SerginDbContext
            // rewraps EF's DbUpdateConcurrencyException as this.
            ChangeTracker.Clear();
            return false;
        }
        catch (UniqueKeyConflictException exception) when (
            exception.ConstraintName is { } constraint
            && (constraint.StartsWith(DeviceProfileEntityTypeConfiguration.IndexPrefix, StringComparison.Ordinal)
                || constraint.StartsWith(DeviceModelProfileEntityTypeConfiguration.IndexPrefix, StringComparison.Ordinal)
                || copyPrimaryKeys.Contains(constraint)))
        {
            ChangeTracker.Clear();
            return false;
        }
    }

    protected override AggregateFeatureRegistry AggregateFeatures =>
        AggregateFeatureRegistry
            .FromAssemblies([DeviceCommunicationApplicationConfigurationsAssemblyReference.Assembly])
            .Including(TaskConfigurationTypes.AggregateConfigurations);

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        ArgumentNullException.ThrowIfNull(optionsBuilder);

        optionsBuilder.ReplaceService<IModelCacheKeyFactory, DeviceCommunicationModelCacheKeyFactory>();

        base.OnConfiguring(optionsBuilder);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);

        modelBuilder.ApplyConfigurationsFromAssembly(GetType().Assembly);
        modelBuilder.ApplyConfiguration(new DeviceProfileEntityTypeConfiguration(keyProtector));
        modelBuilder.ApplyConfiguration(new DeviceModelProfileEntityTypeConfiguration(keyProtector));
        modelBuilder.ApplyOutbox();
        modelBuilder.ApplyTasks();

        modelBuilder.Entity<DataProtectionKey>().ToTable("data_protection_keys");

        base.OnModelCreating(modelBuilder);
    }
}
