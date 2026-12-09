using Sergin.SharedKernel.Application.Validations;

namespace Sergin.MeterMinder.DeviceManagement.Application.Manufacturers.DeviceModels.Commands.GetAll;

/// <summary>Refuses a sort or filter the list does not declare in <see cref="AllDeviceModelListFields"/>.</summary>
internal sealed class GetAllDeviceModelsQueryCommandValidator() : ListQueryValidator<GetAllDeviceModelsQueryCommand>(AllDeviceModelListFields.Set);
