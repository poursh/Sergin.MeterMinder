using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.GetFirmwareOptions;
using Sergin.SharedKernel.Application.Commands.Queries;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Commands.GetFirmwareOptions;

internal sealed class GetFirmwareVersionOptionsQueryCommandHandler(IGetFirmwareVersionOptionsQueryRepository repository)
    : IQueryHandler<GetFirmwareVersionOptionsQueryCommand, IReadOnlyList<FirmwareVersionOption>>
{
    public async Task<ErrorOr<IReadOnlyList<FirmwareVersionOption>>> Handle(
        GetFirmwareVersionOptionsQueryCommand request, CancellationToken cancellationToken)
    {
        IReadOnlyList<FirmwareVersionOption> options = await repository.GetFirmwareVersionOptionsAsync(cancellationToken);

        return options.ToList();
    }
}
