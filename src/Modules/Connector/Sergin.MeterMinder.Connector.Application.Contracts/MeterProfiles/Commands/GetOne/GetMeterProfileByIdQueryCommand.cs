using Sergin.MeterMinder.Connector.Domain.MeterProfiles;
using Sergin.SharedKernel.Application.Commands.Queries;

namespace Sergin.MeterMinder.Connector.Application.Contracts.MeterProfiles.Commands.GetOne;

public sealed record GetMeterProfileByIdQueryCommand(MeterProfileId Id)
    : IQuery<MeterProfileQueryResponse>, IGetOneQuery<MeterProfile, MeterProfileId>;
