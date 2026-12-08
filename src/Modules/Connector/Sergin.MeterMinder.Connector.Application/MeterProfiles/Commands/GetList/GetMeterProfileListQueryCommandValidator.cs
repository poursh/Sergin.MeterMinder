using Sergin.SharedKernel.Application.Validations;

namespace Sergin.MeterMinder.Connector.Application.MeterProfiles.Commands.GetList;

/// <summary>Refuses a sort or filter the meter profile list does not declare in <see cref="MeterProfileListFields"/>.</summary>
internal sealed class GetMeterProfileListQueryCommandValidator()
    : ListQueryValidator<GetMeterProfileListQueryCommand>(MeterProfileListFields.Set);
