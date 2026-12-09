using Sergin.MeterMinder.Connector.Domain.ConnectionProfiles;
using Sergin.SharedKernel.Application.Commands.Queries;

namespace Sergin.MeterMinder.Connector.Application.Contracts.ConnectionProfiles.Commands.GetOne;

public sealed record GetConnectionProfileByIdQueryCommand(ConnectionProfileId Id)
    : IQuery<ConnectionProfileQueryResponse>, IGetOneQuery<ConnectionProfile, ConnectionProfileId>;
