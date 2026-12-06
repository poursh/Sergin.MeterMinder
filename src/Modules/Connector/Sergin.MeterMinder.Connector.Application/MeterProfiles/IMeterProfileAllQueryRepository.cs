using Sergin.MeterMinder.Connector.Application.MeterProfiles.Commands.GetAudit;
using Sergin.MeterMinder.Connector.Application.MeterProfiles.Commands.GetList;
using Sergin.MeterMinder.Connector.Application.MeterProfiles.Commands.GetOne;

namespace Sergin.MeterMinder.Connector.Application.MeterProfiles;

public interface IMeterProfileAllQueryRepository :
    IGetMeterProfileListQueryRepository,
    IGetMeterProfileQueryRepository,
    IGetMeterProfileAuditQueryRepository;
