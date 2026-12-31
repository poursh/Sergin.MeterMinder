using Sergin.SharedKernel.Application.Commands.Queries;

namespace Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Commands.GetAll;

/// <summary>
/// Every live device model, across manufacturers, with its manufacturer's name: what another module copies the catalog
/// from (Device Communication's sync). Untyped on purpose: the generated manufacturer views take exactly one
/// <c>IListOf&lt;Manufacturer&gt;</c>, the manufacturer list. The catalog belongs to no scope.
/// </summary>
public sealed record GetAllDeviceModelsQueryCommand : ListQuery<GetAllDeviceModelsListItem>
{
    public GetAllDeviceModelsQueryCommand(
        Paggination paggination,
        Term? term = default,
        Filtering? filtering = default,
        Sorting? sorting = default)
        : base(paggination, term, filtering, sorting)
    {
    }
}
