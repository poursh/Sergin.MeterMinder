using Microsoft.Extensions.Options;
using Sergin.MeterMinder.DeviceCommunication.Application.CosemRequests;
using Sergin.MeterMinder.DeviceCommunication.Domain.ConnectionProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Commands.Cosem;

/// <summary>The <see cref="CosemLimits"/> of one profile's requests, from <see cref="CosemOptions"/> and its connection profile.</summary>
internal sealed class CosemLimitsReader(
    IDeviceProfileRepository profiles,
    IDeviceModelProfileRepository modelProfiles,
    IDeviceRepository copy,
    IConnectionProfileRepository connectionProfiles,
    IOptions<CosemOptions> options)
{
    public async Task<CosemLimits> ReadAsync(DeviceProfileId id, CancellationToken cancellationToken)
    {
        CosemOptions settings = options.Value;

        return new CosemLimits(
            TimeSpan.FromSeconds(settings.UnclaimedSeconds),
            await ResponseTimeoutAsync(id, cancellationToken) + TimeSpan.FromSeconds(settings.ClaimedGraceSeconds));
    }

    /// <summary>The response timeout of the profile's connection profile: its own, else its expected firmware's, else its model's, else the default; zero when none is found.</summary>
    private async Task<TimeSpan> ResponseTimeoutAsync(DeviceProfileId id, CancellationToken cancellationToken)
    {
        DeviceProfile? profile = await profiles.GetAsync(id, cancellationToken);
        DeviceModelProfile? model = profile?.DeviceModelId is { } modelId
            ? await modelProfiles.GetByModelAsync(modelId, cancellationToken)
            : null;

        FirmwareVersion? expectedFirmware = profile?.ExpectedFirmwareId is { } expectedId
            ? await copy.GetFirmwareAsync(expectedId, cancellationToken)
            : null;

        ConnectionProfile? settings = profile?.EffectiveConnectionProfileId(model, expectedFirmware) is { } settingsId
            ? await connectionProfiles.GetAsync(settingsId, cancellationToken)
            : await connectionProfiles.GetDefaultAsync(cancellationToken);

        return settings is null ? TimeSpan.Zero : TimeSpan.FromSeconds(settings.ResponseTimeout.Value);
    }
}
