using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.DependencyInjection;
using Sergin.MeterMinder.Connector.Application;
using Sergin.MeterMinder.Connector.Domain.ConnectionProfiles;
using Sergin.MeterMinder.Connector.Domain.DeviceModelProfiles;
using Sergin.MeterMinder.Connector.Domain.DeviceProfiles;
using Sergin.MeterMinder.Connector.Infrastructure.Data;
using Sergin.SharedKernel.Infrastracture.Data;
using Sergin.SharedKernel.IntegrationTests;

namespace Sergin.MeterMinder.IntegrationTests.All.Connector;

/// <summary>
/// The device model profile's table, read off the design-time model (the runtime model drops check constraints and the
/// like), and what a stored standard code no standard knows does: it fails the load naming the code, and never becomes Generic.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class DeviceModelProfileSchemaTests(SerginWebApiFactory<Program> factory)
{
    [Fact]
    public void Model_MapsTableColumnsAndIndex()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        IModel model = Assert.IsAssignableFrom<DbContext>(scope.ServiceProvider.GetRequiredService<IConnectorDbContext>())
            .GetService<IDesignTimeModel>().Model;

        IEntityType profile = Assert.IsAssignableFrom<IEntityType>(model.FindEntityType(typeof(DeviceModelProfile)));
        Assert.Equal("cn", profile.GetSchema());
        Assert.Equal("device_model_profile", profile.GetTableName());

        var table = StoreObjectIdentifier.Table("device_model_profile", "cn");
        Assert.False(profile.FindProperty(nameof(DeviceModelProfile.DeviceModelId))!.IsNullable);
        Assert.False(profile.FindProperty(nameof(DeviceModelProfile.Standard))!.IsNullable);
        Assert.Equal("standard", profile.FindProperty(nameof(DeviceModelProfile.Standard))!.GetColumnName(table));
        Assert.True(profile.FindProperty(nameof(DeviceModelProfile.ConnectionProfileId))!.IsNullable);
        Assert.Equal("bytea", profile.FindProperty(nameof(DeviceModelProfile.EncryptionKey))!.GetColumnType());

        IIndex unique = Assert.Single(profile.GetIndexes(), index => index.GetDatabaseName() == "ix_device_model_profile_device_model_id");
        Assert.True(unique.IsUnique);
        Assert.Equal("deleted_at_utc IS NULL", unique.GetFilter());

        IForeignKey connectionProfile = Assert.Single(profile.GetForeignKeys());
        Assert.Equal(DeleteBehavior.Restrict, connectionProfile.DeleteBehavior);

        IEntityType device = Assert.IsAssignableFrom<IEntityType>(model.FindEntityType(typeof(DeviceProfile)));
        Assert.True(device.FindProperty(nameof(DeviceProfile.ConnectionProfileId))!.IsNullable);
        Assert.False(device.FindProperty(nameof(DeviceProfile.Status))!.IsNullable);
        Assert.True(device.FindProperty(nameof(DeviceProfile.PendingReason))!.IsNullable);
        Assert.True(device.FindProperty(nameof(DeviceProfile.DeviceModelId))!.IsNullable);
    }

    [Fact]
    public async Task StoredUnknownStandard_FailsLoadNamingIt()
    {
        var modelId = new DeviceModelReference(Guid.CreateVersion7());
        Guid id;
        using (IServiceScope scope = factory.Services.CreateScope())
        {
            var profile = DeviceModelProfile.Open(modelId);
            scope.ServiceProvider.GetRequiredService<IDeviceModelProfileRepository>().Insert(profile);
            await scope.ServiceProvider.GetRequiredService<IConnectorUnitOfWork>().SaveChangesAsync();
            id = profile.Id.Value;
        }

        await ExecuteAsync(id);

        using IServiceScope fresh = factory.Services.CreateScope();
        Exception failure = await Assert.ThrowsAnyAsync<Exception>(
            () => fresh.ServiceProvider.GetRequiredService<IDeviceModelProfileRepository>().GetByModelAsync(modelId));

        Assert.Contains("'foo'", MessagesOf(failure), StringComparison.Ordinal);
    }

    private static string MessagesOf(Exception exception)
    {
        var messages = new List<string>();
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            messages.Add(current.Message);
        }

        return string.Join(" | ", messages);
    }

    private async Task ExecuteAsync(Guid id)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();
        await using DbCommand command = connection.CreateCommand();
        command.CommandText = "UPDATE cn.device_model_profile SET standard = 'foo' WHERE id = @id;";
        DbParameter parameter = command.CreateParameter();
        parameter.ParameterName = "id";
        parameter.Value = id;
        command.Parameters.Add(parameter);
        await command.ExecuteNonQueryAsync();
    }
}
