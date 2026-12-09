using Sergin.MeterMinder.Connector.Domain.ConnectionProfiles;
using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.Connector.Application.Contracts.ConnectionProfiles.Commands.Delete;

public sealed record DeleteConnectionProfileCommand(ConnectionProfileId Id)
    : ICommand<DeleteConnectionProfileCommandResponse>, IDeleteCommand<ConnectionProfile, ConnectionProfileId>, ISelectable;
