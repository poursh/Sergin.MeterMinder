using Sergin.MeterMinder.DeviceCommunication.Application.DeviceModelProfiles.Commands.GetAudit;
using Sergin.MeterMinder.DeviceCommunication.Application.DeviceModelProfiles.Commands.GetByModel;
using Sergin.MeterMinder.DeviceCommunication.Application.DeviceModelProfiles.Commands.GetList;
using Sergin.MeterMinder.DeviceCommunication.Application.DeviceModelProfiles.Commands.GetOne;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceModelProfiles;

public interface IDeviceModelProfileAllQueryRepository :
    IGetDeviceModelProfileListQueryRepository,
    IGetDeviceModelProfileQueryRepository,
    IGetDeviceModelProfileByModelQueryRepository,
    IGetDeviceModelProfileAuditQueryRepository;
