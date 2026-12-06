using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.Connector.Application.MeterProfiles.Commands.Update;

internal sealed class UpdateMeterProfileCommandHandler(
    IConnectorUnitOfWork unitOfWork,
    IMeterProfileRepository repository) : ICommandHandler<UpdateMeterProfileCommand, UpdateMeterProfileCommandResponse>
{
    public async Task<ErrorOr<UpdateMeterProfileCommandResponse>> Handle(UpdateMeterProfileCommand request, CancellationToken cancellationToken)
    {
        MeterProfile? profile = await repository.GetAsync(request.Id, cancellationToken);

        if (profile is null)
        {
            return Error.NotFound();
        }

        if (request.LogicalDeviceName is { } name && name != profile.LogicalDeviceName)
        {
            profile.Rename(name);
        }

        profile.UseSettings(request.ConnectionSettingsId);

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return new UpdateMeterProfileCommandResponse(profile.Id.Value);
    }
}
