namespace Sergin.MeterMinder.DeviceCommunication.Application.Contracts.ConnectionProfiles.Commands.GetOne;

public sealed record ConnectionProfileQueryResponse(
    Guid Id,
    string Name,
    int ClientSap,
    string ClientSystemTitle,
    int SecurityPolicy,
    int ResponseTimeout,
    int MaxPduSize,
    bool IsDefault,
    int MaxParallelAssociations,
    string? ClockTimeZone = null);
