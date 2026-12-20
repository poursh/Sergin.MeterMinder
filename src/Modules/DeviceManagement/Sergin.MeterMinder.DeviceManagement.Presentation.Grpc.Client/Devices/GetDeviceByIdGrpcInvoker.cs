using System.Globalization;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Commands.GetOne;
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

    // The three expected-firmware fields are optional on the wire: absent means the device expects none.
    private static DeviceQueryResponse ToResponse(DeviceData data)
    {
        Guid? firmwareId = data.HasExpectedFirmwareId ? Guid.Parse(data.ExpectedFirmwareId) : null;
        string? firmwareVersion = data.HasExpectedFirmwareVersion ? data.ExpectedFirmwareVersion : null;
        DateOnly? releaseDate = data.HasExpectedFirmwareReleaseDate
            ? DateOnly.ParseExact(data.ExpectedFirmwareReleaseDate, "O", CultureInfo.InvariantCulture)
            : null;

        return new DeviceQueryResponse(
            Guid.Parse(data.Id),
            data.DeviceId,
            Guid.Parse(data.DeviceModelId),
            data.DeviceModelName,
            Guid.Parse(data.ManufacturerId),
            data.ManufacturerName,
            firmwareId,
            firmwareVersion,
            releaseDate);
    }
}
