using Sergin.SharedKernel.Application.Validations;

namespace Sergin.MeterMinder.DeviceCommunication.Application.ConnectionProfiles.Commands.GetList;

/// <summary>Refuses a sort or filter the connection profile list does not declare in <see cref="ConnectionProfileListFields"/>.</summary>
internal sealed class GetConnectionProfileListQueryCommandValidator()
    : ListQueryValidator<GetConnectionProfileListQueryCommand>(ConnectionProfileListFields.Set);
