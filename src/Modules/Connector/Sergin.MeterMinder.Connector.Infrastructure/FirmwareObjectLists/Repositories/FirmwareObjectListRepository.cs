using Sergin.MeterMinder.Connector.Domain.Devices;
using Sergin.MeterMinder.Connector.Domain.FirmwareObjectLists;
using Sergin.MeterMinder.Connector.Infrastructure.Data;
using Sergin.SharedKernel.Infrastructure.Data.EFCore.Repositories;

namespace Sergin.MeterMinder.Connector.Infrastructure.FirmwareObjectLists.Repositories;

internal class FirmwareObjectListRepository(IConnectorDbContext dbContext)
    : EfRepository<FirmwareObjectList, FirmwareVersionReference>(dbContext), IFirmwareObjectListRepository;
