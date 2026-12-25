using System.Globalization;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Commands.GetOne;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers.DeviceModels;
using Sergin.MeterMinder.DeviceManagement.Presentation.Grpc.Contracts;
using Sergin.SharedKernel.Presentation.Grpc.Dispatching;
using Sergin.SharedKernel.Presentation.Grpc.Errors;

namespace Sergin.MeterMinder.DeviceManagement.Presentation.Grpc.Client.Devices;

/// <remarks>
/// Public, not internal: same reasoning as <see cref="DeviceGrpcService"/> — no production composition
/// root registers this yet, and its one current cross-assembly call site is DeviceGrpcRoundTripTests'
/// own DI container in the outer test project.
/// </remarks>
public sealed class GetDeviceByIdGrpcInvoker(DeviceService.DeviceServiceClient client)
    : IRemoteInvoker<GetDeviceByIdQueryCommand, DeviceQueryResponse>
{
    public async Task<ErrorOr<DeviceQueryResponse>> InvokeAsync(
        GetDeviceByIdQueryCommand request, CancellationToken cancellationToken)
    {
        GetDeviceByIdReply reply = await client.GetDeviceByIdAsync(
            new GetDeviceByIdRequest { Id = request.Id.Value.ToString() },
            cancellationToken: cancellationToken);

        return reply.ResultCase == GetDeviceByIdReply.ResultOneofCase.Error
            ? reply.Error.ToErrorOr<DeviceQueryResponse>()
            : ToResponse(reply.Success);
    }

    // The expected and reported firmware fields are optional on the wire: absent means none (the state then reads NotReported).
    private static DeviceQueryResponse ToResponse(DeviceData data)
    {
        Guid? firmwareId = data.HasExpectedFirmwareId ? Guid.Parse(data.ExpectedFirmwareId) : null;
        string? firmwareVersion = data.HasExpectedFirmwareVersion ? data.ExpectedFirmwareVersion : null;
        DateOnly? releaseDate = data.HasExpectedFirmwareReleaseDate
            ? DateOnly.ParseExact(data.ExpectedFirmwareReleaseDate, "O", CultureInfo.InvariantCulture)
            : null;
        string? reported = data.HasReportedFirmware ? data.ReportedFirmware : null;
        DateTime? reportedAt = data.HasReportedFirmwareAtUtc
            ? DateTime.Parse(data.ReportedFirmwareAtUtc, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind)
            : null;
        FirmwareState state = data.HasFirmwareState ? Enum.Parse<FirmwareState>(data.FirmwareState) : FirmwareState.NotReported;

        DeviceKind kind = data.HasKind ? Enum.Parse<DeviceKind>(data.Kind) : DeviceKind.Meter;
        Guid? gatewayId = data.HasGatewayId ? Guid.Parse(data.GatewayId) : null;
        string? gatewayDeviceId = data.HasGatewayDeviceId ? data.GatewayDeviceId : null;

        return new DeviceQueryResponse(
            Guid.Parse(data.Id),
            data.DeviceId,
            Guid.Parse(data.DeviceModelId),
            data.DeviceModelName,
            Guid.Parse(data.ManufacturerId),
            data.ManufacturerName,
            firmwareId,
            firmwareVersion,
            releaseDate,
            reported,
            reportedAt,
            state,
            kind,
            gatewayId,
            gatewayDeviceId);
    }
}
