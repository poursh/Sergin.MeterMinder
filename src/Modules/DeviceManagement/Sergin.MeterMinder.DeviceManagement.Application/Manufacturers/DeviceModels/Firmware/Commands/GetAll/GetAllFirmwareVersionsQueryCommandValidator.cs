using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Firmware.Commands.GetAll;
using Sergin.SharedKernel.Application.Validations;

namespace Sergin.MeterMinder.DeviceManagement.Application.Manufacturers.DeviceModels.Firmware.Commands.GetAll;

/// <summary>Refuses a sort or filter the list does not declare in <see cref="AllFirmwareVersionListFields"/>.</summary>
internal sealed class GetAllFirmwareVersionsQueryCommandValidator() : ListQueryValidator<GetAllFirmwareVersionsQueryCommand>(AllFirmwareVersionListFields.Set);
