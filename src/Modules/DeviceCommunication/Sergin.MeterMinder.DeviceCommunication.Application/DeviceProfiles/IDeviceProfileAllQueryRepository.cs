using Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Commands.GetAudit;
using Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Commands.GetFirmwareOptions;
using Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Commands.GetGatewayAddresses;
using Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Commands.GetList;
using Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Commands.GetOne;
using Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Commands.GetPresence;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles;

public interface IDeviceProfileAllQueryRepository :
    IGetDeviceProfileListQueryRepository,
    IGetFirmwareVersionOptionsQueryRepository,
    IGetDeviceProfileQueryRepository,
    IGetDevicePresenceQueryRepository,
    IGetGatewayAddressesQueryRepository,
    IGetDeviceProfileAuditQueryRepository;
