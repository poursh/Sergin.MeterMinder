using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;
using Sergin.SharedKernel.Domain.Repositories;

namespace Sergin.MeterMinder.DeviceCommunication.Domain.FirmwareObjectLists;

/// <summary>The stored lists by firmware version, one whose firmware copy is removed included.</summary>
public interface IFirmwareObjectListRepository : IRepository<FirmwareObjectList, FirmwareVersionReference>;
