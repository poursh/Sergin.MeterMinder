using Sergin.MeterMinder.Connector.Domain.DeviceStandards;

namespace Sergin.MeterMinder.Connector.Presentation.WebApi.DeviceModelProfiles.Endpoints.Update;

/// <summary>A connection profile left out means the model's devices take the default record.</summary>
public record UpdateDeviceModelProfileModel(DeviceStandardCode Standard, Guid? ConnectionProfileId);
