using Sergin.MeterMinder.DeviceCommunication.Domain.ConnectionProfiles;
using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Contracts.ConnectionProfiles.Commands.Update;

/// <param name="MaxParallelAssociations">Null keeps the stored limit, so a caller that does not know the field never changes it.</param>
/// <param name="ClockTimeZone">A time zone id, such as <c>Asia/Tehran</c>. Null or blank clears it: the form sends an emptied box as null.</param>
public sealed record UpdateConnectionProfileCommand(
    ConnectionProfileId Id,
    ConnectionProfileName Name,
    ClientSap ClientSap,
    ClientSystemTitle ClientSystemTitle,
    SecurityPolicy SecurityPolicy,
    TimeoutSeconds ResponseTimeout,
    MaxPduSize MaxPduSize,
    bool IsDefault,
    int? MaxParallelAssociations = null,
    string? ClockTimeZone = null)
    : ICommand<UpdateConnectionProfileCommandResponse>, IUpdateCommand<ConnectionProfile, ConnectionProfileId>;
