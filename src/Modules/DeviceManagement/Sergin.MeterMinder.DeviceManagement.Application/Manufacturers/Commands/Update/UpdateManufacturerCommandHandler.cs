using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers;
using Sergin.SharedKernel.Application.Commands;
using Sergin.SharedKernel.Application.Times;

namespace Sergin.MeterMinder.DeviceManagement.Application.Manufacturers.Commands.Update;

internal sealed class UpdateManufacturerCommandHandler(
    IDeviceManagementUnitOfWork unitOfWork,
    IManufacturerRepository repository,
    IDateTimeProvider clock) : ICommandHandler<UpdateManufacturerCommand, UpdateManufacturerCommandResponse>
{
    public async Task<ErrorOr<UpdateManufacturerCommandResponse>> Handle(
        UpdateManufacturerCommand request, CancellationToken cancellationToken)
    {
        Manufacturer? manufacturer = await repository.GetAsync(request.Id, cancellationToken);

        if (manufacturer is null)
        {
            return Error.NotFound();
        }

        manufacturer.Update(request.Name, request.Address, clock.UtcNow);

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return new UpdateManufacturerCommandResponse(manufacturer.Id.Value);
    }
}
