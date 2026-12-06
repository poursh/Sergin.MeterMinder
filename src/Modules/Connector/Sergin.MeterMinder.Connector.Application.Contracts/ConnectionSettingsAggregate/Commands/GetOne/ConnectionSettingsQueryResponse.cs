namespace Sergin.MeterMinder.Connector.Application.Contracts.ConnectionSettingsAggregate.Commands.GetOne;

public sealed record ConnectionSettingsQueryResponse(
    Guid Id,
    string Name,
    int ClientSap,
    string ClientSystemTitle,
    int SecurityPolicy,
    int ResponseTimeout,
    int MaxPduSize,
    bool IsDefault);
