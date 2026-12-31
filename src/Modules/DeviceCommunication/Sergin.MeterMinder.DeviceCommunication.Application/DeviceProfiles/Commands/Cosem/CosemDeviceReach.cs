using MediatR;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.Cosem;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Commands.GetOne;
using Sergin.MeterMinder.DeviceManagement.Domain.Devices;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Commands.Cosem;

/// <summary>
/// Whether a DeviceManagement device is in the caller's reach, asked of DM's GetOne query in process, which applies the
/// caller's scope and DM's read permission. Out of reach or forbidden reads as not found, as for any record the caller cannot
/// see; any other DM error is passed on. DM's GetOne publishes the DM device's version in the scope's concurrency context,
/// so a caller must not read that context afterwards.
/// </summary>
internal static class CosemDeviceReach
{
    public static async Task<ErrorOr<DeviceQueryResponse>> CheckAsync(ISender sender, Guid dmDeviceId, CancellationToken cancellationToken)
    {
        ErrorOr<DeviceQueryResponse> device =
            await sender.Send(new GetDeviceByIdQueryCommand(new DeviceIntenralId(dmDeviceId)), cancellationToken);

        if (device.IsError && device.FirstError.Type is ErrorType.NotFound or ErrorType.Forbidden)
        {
            return Error.NotFound();
        }

        return device;
    }

    /// <summary>
    /// The refusal a COSEM read gives, after reach, when the caller does not hold <c>cosem-read</c> on the current scope (the
    /// pipeline checks it on the unscoped profile, where a grant on any scope passes), or null when the caller holds it. It
    /// carries the code the COSEM writes return, so a read and a write refuse alike.
    /// </summary>
    public static async Task<Error?> CheckReadRightAsync(DeviceProfileScopeCheck scope, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(scope);

        return await scope.HoldsOnCurrentScopeAsync(DeviceProfilePermissions.CosemRead, cancellationToken)
            ? null
            : Error.Forbidden(CosemErrorCodes.NotPermittedOnScope, DeviceProfileTexts.NotPermittedOnScope.Detail.Default);
    }
}
