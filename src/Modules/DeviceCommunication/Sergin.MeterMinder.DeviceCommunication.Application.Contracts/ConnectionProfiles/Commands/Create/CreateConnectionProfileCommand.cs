using Sergin.MeterMinder.DeviceCommunication.Domain.ConnectionProfiles;
using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Contracts.ConnectionProfiles.Commands.Create;

/// <param name="MaxParallelAssociations">A plain number, not the domain's value object, so that it can have a default: a caller that
/// names none gets 1, and the create form starts from it.</param>
/// <param name="ClockTimeZone">A time zone id, such as <c>Asia/Tehran</c>; blank for none.</param>
public sealed record CreateConnectionProfileCommand(
    ConnectionProfileName Name,
    ClientSap ClientSap,
    ClientSystemTitle ClientSystemTitle,
    SecurityPolicy SecurityPolicy,
    TimeoutSeconds ResponseTimeout,
    MaxPduSize MaxPduSize,
    bool IsDefault,
    int MaxParallelAssociations = 1,
    string? ClockTimeZone = null)
    : ICommand<CreateConnectionProfileCommandResponse>, ICreateCommand<ConnectionProfile, ConnectionProfileId>;
