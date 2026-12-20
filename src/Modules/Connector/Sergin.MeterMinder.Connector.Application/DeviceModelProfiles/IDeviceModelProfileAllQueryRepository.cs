using Sergin.MeterMinder.Connector.Application.DeviceModelProfiles.Commands.GetAudit;
using Sergin.MeterMinder.Connector.Application.DeviceModelProfiles.Commands.GetByModel;
using Sergin.MeterMinder.Connector.Application.DeviceModelProfiles.Commands.GetList;
using Sergin.MeterMinder.Connector.Application.DeviceModelProfiles.Commands.GetOne;

namespace Sergin.MeterMinder.Connector.Application.DeviceModelProfiles;

public interface IDeviceModelProfileAllQueryRepository :
    IGetDeviceModelProfileListQueryRepository,
    IGetDeviceModelProfileQueryRepository,
    IGetDeviceModelProfileByModelQueryRepository,
    IGetDeviceModelProfileAuditQueryRepository;
