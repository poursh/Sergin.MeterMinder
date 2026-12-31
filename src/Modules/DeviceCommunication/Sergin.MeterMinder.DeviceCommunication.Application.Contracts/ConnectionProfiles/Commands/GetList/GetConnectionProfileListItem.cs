namespace Sergin.MeterMinder.DeviceCommunication.Application.Contracts.ConnectionProfiles.Commands.GetList;

public sealed record GetConnectionProfileListItem(
    Guid Id, string Name, int ClientSap, string ClientSystemTitle, int SecurityPolicy, bool IsDefault);
