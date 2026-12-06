using Sergin.MeterMinder.Connector.Application.ConnectionSettingsAggregate.Commands.GetAudit;
using Sergin.MeterMinder.Connector.Application.ConnectionSettingsAggregate.Commands.GetList;
using Sergin.MeterMinder.Connector.Application.ConnectionSettingsAggregate.Commands.GetOne;

namespace Sergin.MeterMinder.Connector.Application.ConnectionSettingsAggregate;

public interface IConnectionSettingsAllQueryRepository :
    IGetConnectionSettingsListQueryRepository,
    IGetConnectionSettingsQueryRepository,
    IGetConnectionSettingsAuditQueryRepository;
