namespace Sergin.MeterMinder.Connector.Application.Contracts.ConnectionSettingsAggregate.Commands.GetList;

public sealed record GetConnectionSettingsListItem(
    Guid Id, string Name, int ClientSap, string ClientSystemTitle, int SecurityPolicy, bool IsDefault);
