using Sergin.MeterMinder.Connector.Application.Contracts.DeviceModelProfiles.Commands.GetOne;

namespace Sergin.MeterMinder.Connector.Application.Contracts.DeviceModelProfiles.Commands.GetByModel;

/// <summary>A model profile as the model's page shows it, with how many devices inherit from it.</summary>
/// <param name="Profile">The model profile.</param>
/// <param name="InheritingDeviceCount">The live device profiles on the model that lack an own key of a kind the model has a default key for.</param>
public sealed record DeviceModelConnectionResponse(DeviceModelProfileQueryResponse Profile, int InheritingDeviceCount);
