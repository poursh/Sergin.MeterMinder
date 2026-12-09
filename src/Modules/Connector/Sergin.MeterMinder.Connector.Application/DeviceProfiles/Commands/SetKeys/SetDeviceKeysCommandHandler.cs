using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.Connector.Application.DeviceProfiles.Commands.SetKeys;

// The validator has checked every key given; a blank one keeps the stored key. The keys go to the aggregate as DeviceKeys,
// which the EF converter protects on write: nothing here logs or returns them.
internal sealed class SetDeviceKeysCommandHandler(
    IConnectorUnitOfWork unitOfWork,
    IDeviceProfileRepository repository) : ICommandHandler<SetDeviceKeysCommand, SetDeviceKeysCommandResponse>
{
    public async Task<ErrorOr<SetDeviceKeysCommandResponse>> Handle(SetDeviceKeysCommand request, CancellationToken cancellationToken)
    {
        DeviceProfile? profile = await repository.GetAsync(request.Id, cancellationToken);

        if (profile is null)
        {
            return Error.NotFound();
        }

        profile.SetKeys(KeyOf(request.EncryptionKeyHex), KeyOf(request.AuthenticationKeyHex), KeyOf(request.MasterKeyHex));

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return new SetDeviceKeysCommandResponse(profile.Id.Value);
    }

    private static DeviceKey? KeyOf(string? hex) => string.IsNullOrWhiteSpace(hex) ? null : new DeviceKey(Convert.FromHexString(hex.Trim()));
}
