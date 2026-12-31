namespace Sergin.MeterMinder.DeviceCommunication.Presentation.WebApi.ConnectionProfiles.Endpoints.Create;

public record NewConnectionProfileModel(
    string Name, ushort ClientSap, string ClientSystemTitle, byte SecurityPolicy, int ResponseTimeout, ushort MaxPduSize, bool IsDefault,
    int MaxParallelAssociations = 1, string? ClockTimeZone = null);
