using Sergin.MeterMinder.DeviceCommunication.Domain.ConnectionProfiles;
using Sergin.SharedKernel.Application.Commands.Queries;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Contracts.ConnectionProfiles.Commands.GetOne;

public sealed record GetConnectionProfileByIdQueryCommand(ConnectionProfileId Id)
    : IQuery<ConnectionProfileQueryResponse>, IGetOneQuery<ConnectionProfile, ConnectionProfileId>;
