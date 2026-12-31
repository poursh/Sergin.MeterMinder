using Sergin.SharedKernel.Application.Tasks.Queries;
using Sergin.SharedKernel.Domain.Tasks;

namespace Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.DeviceProfiles.Cosem;

/// <summary>
/// The page's run has one item, on the profile. While its request row is missing the card says "Queued"; once that item is
/// final (it can fail before it writes the row: another request in progress, the profile no longer Ready, DeviceManagement
/// not answering), "Queued" is over and the item's error is what the card shows.
/// </summary>
internal static class CosemRunItems
{
    /// <summary>The run's item once it is final; null while it is still to run, running or retrying.</summary>
    public static TaskRunItemListItem? Finished(IReadOnlyCollection<TaskRunItemListItem> items)
    {
        ArgumentNullException.ThrowIfNull(items);

        return items.FirstOrDefault(item => item.Status is TaskRunItemStatus.Succeeded or TaskRunItemStatus.Failed
            or TaskRunItemStatus.Cancelled or TaskRunItemStatus.Skipped);
    }
}
