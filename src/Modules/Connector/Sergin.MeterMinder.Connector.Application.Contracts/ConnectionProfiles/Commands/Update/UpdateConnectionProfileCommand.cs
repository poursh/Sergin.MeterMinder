using Sergin.MeterMinder.Connector.Domain.ConnectionProfiles;
using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.Connector.Application.Contracts.ConnectionProfiles.Commands.Update;

/// <param name="MaxParallelAssociations">A plain number, not the domain's value object, so that it can have a default: a caller that
/// names none gets 1, and the create form starts from it.</param>
public sealed record UpdateConnectionProfileCommand(
    ConnectionProfileId Id,
    ConnectionProfileName Name,
    ClientSap ClientSap,
    ClientSystemTitle ClientSystemTitle,
    SecurityPolicy SecurityPolicy,
    TimeoutSeconds ResponseTimeout,
    MaxPduSize MaxPduSize,
    bool IsDefault,
    int MaxParallelAssociations = 1)
    : ICommand<UpdateConnectionProfileCommandResponse>, IUpdateCommand<ConnectionProfile, ConnectionProfileId>;
