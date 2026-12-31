using Sergin.MeterMinder.DeviceCommunication.Application.ConnectionProfiles.Commands.GetAudit;
using Sergin.MeterMinder.DeviceCommunication.Application.ConnectionProfiles.Commands.GetList;
using Sergin.MeterMinder.DeviceCommunication.Application.ConnectionProfiles.Commands.GetOne;

namespace Sergin.MeterMinder.DeviceCommunication.Application.ConnectionProfiles;

public interface IConnectionProfileAllQueryRepository :
    IGetConnectionProfileListQueryRepository,
    IGetConnectionProfileQueryRepository,
    IGetConnectionProfileAuditQueryRepository;
