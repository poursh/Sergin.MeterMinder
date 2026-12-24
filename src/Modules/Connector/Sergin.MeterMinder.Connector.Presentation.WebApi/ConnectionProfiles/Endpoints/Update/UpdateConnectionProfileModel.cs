namespace Sergin.MeterMinder.Connector.Presentation.WebApi.ConnectionProfiles.Endpoints.Update;

public record UpdateConnectionProfileModel(
    string Name, ushort ClientSap, string ClientSystemTitle, byte SecurityPolicy, int ResponseTimeout, ushort MaxPduSize, bool IsDefault,
    int MaxParallelAssociations = 1);
