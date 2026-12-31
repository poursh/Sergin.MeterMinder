namespace Sergin.MeterMinder.DeviceCommunication.Presentation.WebApi.DeviceProfiles.Endpoints.SetGatewayAddress;

/// <summary>The meter's network id at its gateway, and its address there as 1 to 32 bytes of hex.</summary>
public record SetGatewayAddressModel(byte NetworkId, string PhysicalAddressHex);
