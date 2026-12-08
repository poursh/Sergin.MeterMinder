using Sergin.SharedKernel.Application.Validations;

namespace Sergin.MeterMinder.Connector.Application.ConnectionSettingsAggregate.Commands.GetList;

/// <summary>Refuses a sort or filter the connection settings list does not declare in <see cref="ConnectionSettingsListFields"/>.</summary>
internal sealed class GetConnectionSettingsListQueryCommandValidator()
    : ListQueryValidator<GetConnectionSettingsListQueryCommand>(ConnectionSettingsListFields.Set);
