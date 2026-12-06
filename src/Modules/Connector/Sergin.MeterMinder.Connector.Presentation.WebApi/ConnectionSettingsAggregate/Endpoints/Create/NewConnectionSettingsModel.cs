namespace Sergin.MeterMinder.Connector.Presentation.WebApi.ConnectionSettingsAggregate.Endpoints.Create;

public record NewConnectionSettingsModel(
    string Name, ushort ClientSap, string ClientSystemTitle, byte SecurityPolicy, int ResponseTimeout, ushort MaxPduSize, bool IsDefault);
