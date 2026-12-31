namespace Sergin.MeterMinder.DeviceCommunication.Presentation.WebApi.DeviceProfiles.Endpoints.Update;

/// <summary>A name or title left out or blank keeps the stored one; a connection profile left out inherits the model's.</summary>
public record UpdateDeviceProfileModel(string? LogicalDeviceName, string? SystemTitleHex, Guid? ConnectionProfileId);
