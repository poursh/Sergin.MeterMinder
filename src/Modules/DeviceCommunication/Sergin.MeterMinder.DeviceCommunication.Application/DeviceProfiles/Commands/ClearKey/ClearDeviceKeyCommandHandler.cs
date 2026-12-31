using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Commands.ClearKey;

// The model profile decides whether the key the meter falls back to differs from the one it held, which forgets its push counter.
internal sealed class ClearDeviceKeyCommandHandler(
    IDeviceCommunicationUnitOfWork unitOfWork,
    IDeviceProfileRepository repository,
    IDeviceModelProfileRepository modelProfiles) : ICommandHandler<ClearDeviceKeyCommand, ClearDeviceKeyCommandResponse>
{
    public async Task<ErrorOr<ClearDeviceKeyCommandResponse>> Handle(ClearDeviceKeyCommand request, CancellationToken cancellationToken)
    {
        DeviceProfile? profile = await repository.GetAsync(request.Id, cancellationToken);

        if (profile is null)
        {
            return Error.NotFound();
        }

        DeviceModelProfile? model = profile.DeviceModelId is { } modelId ? await modelProfiles.GetByModelAsync(modelId, cancellationToken) : null;

        profile.ClearKey(request.Key, model);

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return new ClearDeviceKeyCommandResponse(profile.Id.Value);
    }
}
