using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.Connector.Application.MeterProfiles.Commands.SetKeys;

// The validator has checked every key given; a blank one keeps the stored key. The keys go to the aggregate as MeterKeys,
// which the EF converter protects on write: nothing here logs or returns them.
internal sealed class SetMeterKeysCommandHandler(
    IConnectorUnitOfWork unitOfWork,
    IMeterProfileRepository repository) : ICommandHandler<SetMeterKeysCommand, SetMeterKeysCommandResponse>
{
    public async Task<ErrorOr<SetMeterKeysCommandResponse>> Handle(SetMeterKeysCommand request, CancellationToken cancellationToken)
    {
        MeterProfile? profile = await repository.GetAsync(request.Id, cancellationToken);

        if (profile is null)
        {
            return Error.NotFound();
        }

        profile.SetKeys(KeyOf(request.EncryptionKeyHex), KeyOf(request.AuthenticationKeyHex), KeyOf(request.MasterKeyHex));

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return new SetMeterKeysCommandResponse(profile.Id.Value);
    }

    private static MeterKey? KeyOf(string? hex) => string.IsNullOrWhiteSpace(hex) ? null : new MeterKey(Convert.FromHexString(hex.Trim()));
}
