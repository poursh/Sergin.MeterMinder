namespace Sergin.MeterMinder.DeviceCommunication.Presentation.WebApi.ConnectionProfiles.Endpoints.Update;

/// <param name="MaxParallelAssociations">Left out, the stored limit stays.</param>
/// <param name="ClockTimeZone">Left out, the profile has no time zone from now on.</param>
public record UpdateConnectionProfileModel(
    string Name, ushort ClientSap, string ClientSystemTitle, byte SecurityPolicy, int ResponseTimeout, ushort MaxPduSize, bool IsDefault,
    int? MaxParallelAssociations = null, string? ClockTimeZone = null);
