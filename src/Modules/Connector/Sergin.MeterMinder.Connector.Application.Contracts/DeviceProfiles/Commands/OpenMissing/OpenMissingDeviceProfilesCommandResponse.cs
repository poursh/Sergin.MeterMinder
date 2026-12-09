namespace Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.OpenMissing;

/// <param name="Opened">How many profiles this run opened.</param>
public sealed record OpenMissingDeviceProfilesCommandResponse(int Opened);
