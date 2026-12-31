using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.FirmwareObjectLists.Commands.GetHeader;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.FirmwareObjectLists.Commands.GetOne;
using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;
using Sergin.SharedKernel.Application.Aggregates;
using Sergin.SharedKernel.Application.Concurrency;

namespace Sergin.MeterMinder.DeviceCommunication.Application.FirmwareObjectLists;

/// <summary>
/// The reads of the firmware object lists. A list whose firmware copy is missing or removed counts as absent in all of them: the
/// list itself stays stored, hidden.
/// </summary>
public interface IFirmwareObjectListQueryRepository
{
    /// <summary>A version's list with its objects sorted by class id, then OBIS code, and the list's row version; null when absent.</summary>
    Task<Versioned<FirmwareObjectListResponse>?> GetAsync(FirmwareVersionReference id, CancellationToken cancellationToken = default);

    Task<AuditInfo?> GetAuditAsync(FirmwareVersionReference id, CancellationToken cancellationToken = default);

    /// <summary>The live version's header with its device counts; null for a missing or removed copy.</summary>
    Task<FirmwareObjectListHeader?> GetHeaderAsync(Guid firmwareVersionId, CancellationToken cancellationToken = default);
}
