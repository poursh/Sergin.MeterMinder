using Dapper;
using ErrorOr;
using Microsoft.Extensions.DependencyInjection;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Events;
using Sergin.MeterMinder.DeviceManagement.Domain.Devices;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers.DeviceModels;
using Sergin.MeterMinder.IntegrationTests.All.Concurrency;
using Sergin.SharedKernel.Application.Concurrency;
using Sergin.SharedKernel.Application.Events.Integration;
using Sergin.SharedKernel.Infrastracture.Data;
using Sergin.SharedKernel.Infrastructure.Events.Integration;
using Sergin.SharedKernel.IntegrationTests;
using Sergin.SharedKernel.Presentation.Blazor.Dispatching;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceManagement;

/// <summary>
/// DeviceManagement keeps the firmware a meter reported in dm.device_firmware_report, outside the Device aggregate, from the
/// Connector's cn.device.firmware-reported.v1: the newest read wins, a redelivery changes nothing, an unknown device is
/// ignored, and a report never bumps the device's row version. Envelopes by hand, so the order is the test's.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class DeviceFirmwareReportTests(SerginWebApiFactory<Program> factory)
{
    private static readonly DateTime t0 = new(2026, 12, 20, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task Report_is_stored()
    {
        Guid device = await CreateDeviceAsync();

        await DeliverAsync(Reported(device, "1.2.3", t0));

        ReportRow row = Assert.Single(await ReadAsync(device));
        Assert.Equal("1.2.3", row.Firmware);
        Assert.Equal(t0, DateTime.SpecifyKind(row.Read_At_Utc, DateTimeKind.Utc));
    }

    [Fact]
    public async Task Newer_report_replaces_older()
    {
        Guid device = await CreateDeviceAsync();
        await DeliverAsync(Reported(device, "1.0", t0));

        await DeliverAsync(Reported(device, "2.0", t0.AddMinutes(1)));

        Assert.Equal("2.0", Assert.Single(await ReadAsync(device)).Firmware);
    }

    [Fact]
    public async Task Older_report_does_not_overwrite_newer()
    {
        Guid device = await CreateDeviceAsync();
        await DeliverAsync(Reported(device, "2.0", t0.AddMinutes(1)));

        await DeliverAsync(Reported(device, "1.0", t0));

        ReportRow row = Assert.Single(await ReadAsync(device));
        Assert.Equal("2.0", row.Firmware);
        Assert.Equal(t0.AddMinutes(1), DateTime.SpecifyKind(row.Read_At_Utc, DateTimeKind.Utc));
    }

    [Fact]
    public async Task Redelivery_changes_nothing()
    {
        Guid device = await CreateDeviceAsync();
        IntegrationEventEnvelope first = Envelope(Reported(device, "1.0", t0));
        InProcessIntegrationEventDispatcher transport = factory.Services.GetRequiredService<InProcessIntegrationEventDispatcher>();

        await transport.DispatchAsync(first, CancellationToken.None);
        await transport.DispatchAsync(first, CancellationToken.None);

        Assert.Equal("1.0", Assert.Single(await ReadAsync(device)).Firmware);
    }

    [Fact]
    public async Task Report_for_unknown_device_is_ignored()
    {
        var unknown = Guid.CreateVersion7();

        await DeliverAsync(Reported(unknown, "1.0", t0));

        Assert.Empty(await ReadAsync(unknown));
    }

    [Fact]
    public async Task Report_does_not_bump_device_version()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        Guid device = await CreateDeviceAsync(dispatcher);
        ErrorOr<Versioned<DeviceQueryResponse>> loaded =
            await dispatcher.SendVersionedAsync(new GetDeviceByIdQueryCommand(new DeviceIntenralId(device)));
        Assert.False(loaded.IsError);

        await DeliverAsync(Reported(device, "1.0", t0));

        // A bumped row version would answer 412 to an operator's save made with the version read before the report.
        ErrorOr<Versioned<DeviceQueryResponse>> after =
            await dispatcher.SendVersionedAsync(new GetDeviceByIdQueryCommand(new DeviceIntenralId(device)));
        Assert.False(after.IsError);
        Assert.Equal(loaded.Value.Version, after.Value.Version);

        ErrorOr<Versioned<UpdateDeviceCommandResponse>> saved = await dispatcher.SendVersionedAsync(
            new UpdateDeviceCommand(new DeviceIntenralId(device), new DeviceId($"renamed-{Guid.CreateVersion7()}"), new DeviceModelInternalId(loaded.Value.Value.DeviceModelId)),
            loaded.Value.Version);
        Assert.False(saved.IsError, saved.IsError ? saved.FirstError.Description : string.Empty);
    }

    private static DeviceFirmwareReportedIntegrationEvent Reported(Guid device, string firmware, DateTime readAt)
        => new(Guid.CreateVersion7(), readAt, device, firmware, readAt);

    private async Task DeliverAsync(DeviceFirmwareReportedIntegrationEvent integrationEvent)
    {
        InProcessIntegrationEventDispatcher transport = factory.Services.GetRequiredService<InProcessIntegrationEventDispatcher>();
        await transport.DispatchAsync(Envelope(integrationEvent), CancellationToken.None);
    }

    private IntegrationEventEnvelope Envelope(DeviceFirmwareReportedIntegrationEvent integrationEvent)
    {
        IIntegrationEventSerializer serializer = factory.Services.GetRequiredService<IIntegrationEventSerializer>();
        return new(
            Guid.CreateVersion7(), "cn.device.firmware-reported.v1", serializer.Serialize(integrationEvent),
            integrationEvent.OccurredOnUtc, $"test-{Guid.CreateVersion7()}", null);
    }

    private async Task<IReadOnlyList<ReportRow>> ReadAsync(Guid device)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        using System.Data.Common.DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();

        return [.. await connection.QueryAsync<ReportRow>(
            "SELECT firmware AS Firmware, read_at_utc AS Read_At_Utc FROM dm.device_firmware_report WHERE device_id = @device",
            new { device })];
    }

    private async Task<Guid> CreateDeviceAsync()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        return await CreateDeviceAsync(scope.ServiceProvider.GetRequiredService<ISerginDispatcher>());
    }

    private static async Task<Guid> CreateDeviceAsync(ISerginDispatcher dispatcher)
    {
        ErrorOr<CreateManufacturerCommandResponse> manufacturer = await dispatcher.SendAsync(
            new CreateManufacturerCommand(new ManufacturerName($"manufacturer-{Guid.CreateVersion7()}"), Address: null));
        Assert.False(manufacturer.IsError, manufacturer.IsError ? manufacturer.FirstError.Description : string.Empty);
        var manufacturerId = new ManufacturerId(manufacturer.Value.Id);

        ErrorOr<AddDeviceModelCommandResponse> model = await dispatcher.SendAtManufacturerVersionAsync(
            manufacturerId.Value, new AddDeviceModelCommand(manufacturerId, new DeviceModelName($"model-{Guid.CreateVersion7()}")));
        Assert.False(model.IsError, model.IsError ? model.FirstError.Description : string.Empty);

        ErrorOr<CreateDeviceCommandResponse> device = await dispatcher.SendAsync(
            new CreateDeviceCommand(new DeviceId($"device-{Guid.CreateVersion7()}"), new DeviceModelInternalId(model.Value.Id)));
        Assert.False(device.IsError, device.IsError ? device.FirstError.Description : string.Empty);

        return device.Value.Id;
    }

    private sealed record ReportRow(string Firmware, DateTime Read_At_Utc);
}
