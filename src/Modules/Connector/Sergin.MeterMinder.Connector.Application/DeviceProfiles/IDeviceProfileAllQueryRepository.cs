using Sergin.MeterMinder.Connector.Application.DeviceProfiles.Commands.GetAudit;
using Sergin.MeterMinder.Connector.Application.DeviceProfiles.Commands.GetFirmwareOptions;
using Sergin.MeterMinder.Connector.Application.DeviceProfiles.Commands.GetGatewayAddresses;
using Sergin.MeterMinder.Connector.Application.DeviceProfiles.Commands.GetList;
using Sergin.MeterMinder.Connector.Application.DeviceProfiles.Commands.GetOne;

namespace Sergin.MeterMinder.Connector.Application.DeviceProfiles;

public interface IDeviceProfileAllQueryRepository :
    IGetDeviceProfileListQueryRepository,
    IGetFirmwareVersionOptionsQueryRepository,
    IGetDeviceProfileQueryRepository,
    IGetGatewayAddressesQueryRepository,
    IGetDeviceProfileAuditQueryRepository;
