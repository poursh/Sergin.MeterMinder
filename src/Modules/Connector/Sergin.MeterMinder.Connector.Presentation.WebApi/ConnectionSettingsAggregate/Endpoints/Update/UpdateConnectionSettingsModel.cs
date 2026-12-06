namespace Sergin.MeterMinder.Connector.Presentation.WebApi.ConnectionSettingsAggregate.Endpoints.Update;

public record UpdateConnectionSettingsModel(
    string Name, ushort ClientSap, string ClientSystemTitle, byte SecurityPolicy, int ResponseTimeout, ushort MaxPduSize, bool IsDefault);
