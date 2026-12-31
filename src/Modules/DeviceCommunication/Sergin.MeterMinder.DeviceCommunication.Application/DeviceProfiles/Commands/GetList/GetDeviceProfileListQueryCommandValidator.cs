using Sergin.SharedKernel.Application.Validations;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Commands.GetList;

/// <summary>Refuses a sort or filter the device profile list does not declare in <see cref="DeviceProfileListFields"/>.</summary>
internal sealed class GetDeviceProfileListQueryCommandValidator()
    : ListQueryValidator<GetDeviceProfileListQueryCommand>(DeviceProfileListFields.Set);
