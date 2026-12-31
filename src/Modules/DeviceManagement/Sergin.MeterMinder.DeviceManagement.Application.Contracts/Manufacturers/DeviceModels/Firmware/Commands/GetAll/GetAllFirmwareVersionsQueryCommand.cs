using Sergin.SharedKernel.Application.Commands.Queries;

namespace Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Firmware.Commands.GetAll;

/// <summary>
/// Every live firmware version of every live device model, with the model's id: what another module copies the versions
/// from (Device Communication's sync). Untyped on purpose, like <c>GetAllDeviceModelsQueryCommand</c>: the generated manufacturer
/// views take exactly one list. The catalog belongs to no scope.
/// </summary>
public sealed record GetAllFirmwareVersionsQueryCommand : ListQuery<GetAllFirmwareVersionsListItem>
{
    public GetAllFirmwareVersionsQueryCommand(
        Paggination paggination,
        Term? term = default,
        Filtering? filtering = default,
        Sorting? sorting = default)
        : base(paggination, term, filtering, sorting)
    {
    }
}
