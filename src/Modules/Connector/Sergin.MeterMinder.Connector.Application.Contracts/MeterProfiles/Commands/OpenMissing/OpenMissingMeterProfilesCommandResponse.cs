namespace Sergin.MeterMinder.Connector.Application.Contracts.MeterProfiles.Commands.OpenMissing;

/// <param name="Opened">How many profiles this run opened.</param>
public sealed record OpenMissingMeterProfilesCommandResponse(int Opened);
