using Sergin.MeterMinder.Connector.Domain.ConnectionProfiles;
using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.Connector.Application.Contracts.ConnectionProfiles.Commands.Update;

public sealed record UpdateConnectionProfileCommand(
    ConnectionProfileId Id,
    ConnectionProfileName Name,
    ClientSap ClientSap,
    ClientSystemTitle ClientSystemTitle,
    SecurityPolicy SecurityPolicy,
    TimeoutSeconds ResponseTimeout,
    MaxPduSize MaxPduSize,
    bool IsDefault)
    : ICommand<UpdateConnectionProfileCommandResponse>, IUpdateCommand<ConnectionProfile, ConnectionProfileId>;
