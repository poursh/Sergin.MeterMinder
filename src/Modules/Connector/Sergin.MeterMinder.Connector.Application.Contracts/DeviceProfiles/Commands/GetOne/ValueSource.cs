namespace Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.GetOne;

/// <summary>
/// Where a device profile's value comes from, for its detail page to show (never for readiness, which is computed in C#):
/// its own, its model profile's, the connection profile marked default (<see cref="Default"/> applies to the connection
/// profile only), or nowhere.
/// </summary>
public enum ValueSource
{
    Own,
    FromModel,
    Default,
    NotSet,
}
