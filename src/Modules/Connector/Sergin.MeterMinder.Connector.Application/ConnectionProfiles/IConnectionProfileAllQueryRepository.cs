using Sergin.MeterMinder.Connector.Application.ConnectionProfiles.Commands.GetAudit;
using Sergin.MeterMinder.Connector.Application.ConnectionProfiles.Commands.GetList;
using Sergin.MeterMinder.Connector.Application.ConnectionProfiles.Commands.GetOne;

namespace Sergin.MeterMinder.Connector.Application.ConnectionProfiles;

public interface IConnectionProfileAllQueryRepository :
    IGetConnectionProfileListQueryRepository,
    IGetConnectionProfileQueryRepository,
    IGetConnectionProfileAuditQueryRepository;
