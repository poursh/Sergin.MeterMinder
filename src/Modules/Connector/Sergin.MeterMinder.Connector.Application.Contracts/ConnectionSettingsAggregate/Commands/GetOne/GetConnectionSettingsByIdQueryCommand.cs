using Sergin.MeterMinder.Connector.Domain.ConnectionSettingsAggregate;
using Sergin.SharedKernel.Application.Commands.Queries;

namespace Sergin.MeterMinder.Connector.Application.Contracts.ConnectionSettingsAggregate.Commands.GetOne;

public sealed record GetConnectionSettingsByIdQueryCommand(ConnectionSettingsId Id)
    : IQuery<ConnectionSettingsQueryResponse>, IGetOneQuery<ConnectionSettings, ConnectionSettingsId>;
