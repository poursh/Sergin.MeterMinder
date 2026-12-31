using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards;
using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles;

/// <summary>
/// Names the unnamed profiles of a batch whose model's standard derives the system title, from the device id text in
/// the copy of DeviceManagement's names, as a device opened on such a model is named: only when the standard reads a name
/// from the text and no live profile (nor another of the batch) holds it. A set name is never rewritten. The names taken
/// are asked for once per batch. Raises nothing, so it may run inside a save; the caller judges the batch next.
/// </summary>
internal sealed class DeviceProfileNameFiller(IDeviceProfileRepository profiles, IDeviceRepository copy, DeviceStandardRegistry standards)
{
    /// <param name="listed">Device id texts known besides the copy (Sync's listing, for a row the run has not saved yet).</param>
    public async Task FillAsync(
        IReadOnlyCollection<DeviceProfileToJudge> batch,
        IReadOnlyDictionary<DeviceReference, string>? listed,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(batch);

        List<(DeviceProfile Profile, IDeviceStandard Standard)> unnamed =
        [
            .. batch
                .Where(item => item.Profile.LogicalDeviceName is null)
                .Select(item => (item.Profile, Standard: standards.GetOrGeneric(item.Model?.Standard)))
                .Where(entry => entry.Standard.DerivesSystemTitle),
        ];

        if (unnamed.Count == 0)
        {
            return;
        }

        IReadOnlyDictionary<DeviceReference, Device> copied =
            await copy.GetDevicesAsync([.. unnamed.Select(entry => entry.Profile.DeviceId)], cancellationToken);

        List<(DeviceProfile Profile, LogicalDeviceName Name)> candidates = [];

        foreach ((DeviceProfile profile, IDeviceStandard standard) in unnamed)
        {
            string? text = copied.TryGetValue(profile.DeviceId, out Device? device)
                ? device.DeviceIdText
                : listed?.GetValueOrDefault(profile.DeviceId);

            if (text is not null && standard.NameFromDeviceId(text) is { } name)
            {
                candidates.Add((profile, name));
            }
        }

        if (candidates.Count == 0)
        {
            return;
        }

        IReadOnlySet<LogicalDeviceName> taken = await profiles.NamesTakenAsync([.. candidates.Select(c => c.Name).Distinct()], cancellationToken);
        HashSet<LogicalDeviceName> given = [];

        foreach ((DeviceProfile profile, LogicalDeviceName name) in candidates)
        {
            if (!taken.Contains(name) && given.Add(name))
            {
                profile.PrefillName(name);
            }
        }
    }
}
