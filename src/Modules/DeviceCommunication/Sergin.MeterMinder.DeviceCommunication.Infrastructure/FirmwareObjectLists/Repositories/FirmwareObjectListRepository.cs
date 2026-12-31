using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;
using Sergin.MeterMinder.DeviceCommunication.Domain.FirmwareObjectLists;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data;
using Sergin.SharedKernel.Infrastructure.Data.EFCore.Repositories;

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.FirmwareObjectLists.Repositories;

internal class FirmwareObjectListRepository(IDeviceCommunicationDbContext dbContext)
    : EfRepository<FirmwareObjectList, FirmwareVersionReference>(dbContext), IFirmwareObjectListRepository;
