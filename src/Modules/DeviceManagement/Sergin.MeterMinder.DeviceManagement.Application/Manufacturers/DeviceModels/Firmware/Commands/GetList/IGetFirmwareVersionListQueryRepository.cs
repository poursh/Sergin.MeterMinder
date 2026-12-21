using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Firmware.Commands.GetList;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers.DeviceModels;

namespace Sergin.MeterMinder.DeviceManagement.Application.Manufacturers.DeviceModels.Firmware.Commands.GetList;

public interface IGetFirmwareVersionListQueryRepository
{
    Task<IReadOnlyList<FirmwareVersionListItem>> GetListAsync(
        ManufacturerId manufacturerId, DeviceModelInternalId deviceModelId, CancellationToken cancellationToken = default);
}
