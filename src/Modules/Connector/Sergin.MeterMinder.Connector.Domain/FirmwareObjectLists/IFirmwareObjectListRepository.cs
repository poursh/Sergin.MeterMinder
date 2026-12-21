using Sergin.MeterMinder.Connector.Domain.Devices;
using Sergin.SharedKernel.Domain.Repositories;

namespace Sergin.MeterMinder.Connector.Domain.FirmwareObjectLists;

/// <summary>The stored lists by firmware version, one whose firmware copy is removed included.</summary>
public interface IFirmwareObjectListRepository : IRepository<FirmwareObjectList, FirmwareVersionReference>;
