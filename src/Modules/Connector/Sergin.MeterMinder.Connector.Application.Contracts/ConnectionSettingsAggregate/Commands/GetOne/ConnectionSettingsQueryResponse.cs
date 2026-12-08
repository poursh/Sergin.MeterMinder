namespace Sergin.MeterMinder.Connector.Application.Contracts.ConnectionSettingsAggregate.Commands.GetOne;

/// <param name="DeviceModelIds">The DeviceManagement device models this record is the default for.</param>
public sealed record ConnectionSettingsQueryResponse(
    Guid Id,
    string Name,
    int ClientSap,
    string ClientSystemTitle,
    int SecurityPolicy,
    int ResponseTimeout,
    int MaxPduSize,
    bool IsDefault,
    IReadOnlyCollection<Guid> DeviceModelIds);
