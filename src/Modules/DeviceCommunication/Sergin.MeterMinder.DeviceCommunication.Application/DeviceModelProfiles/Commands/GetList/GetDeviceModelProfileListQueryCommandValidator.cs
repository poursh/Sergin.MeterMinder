using Sergin.SharedKernel.Application.Validations;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceModelProfiles.Commands.GetList;

/// <summary>Refuses a sort or filter the device model profile list does not declare in <see cref="DeviceModelProfileListFields"/>.</summary>
internal sealed class GetDeviceModelProfileListQueryCommandValidator()
    : ListQueryValidator<GetDeviceModelProfileListQueryCommand>(DeviceModelProfileListFields.Set);
