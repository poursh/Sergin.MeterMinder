using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Commands.GetGatewayMeters;
using Sergin.SharedKernel.Application.Commands.Queries;
using Sergin.SharedKernel.Application.Securities.Authorization;
using Sergin.SharedKernel.Domain.Securities;

namespace Sergin.MeterMinder.DeviceManagement.Application.Devices.Commands.GetGatewayMeters;

// The scope names come from SharedKernel's directory, not from a join to the scope table, which another module owns.
internal sealed class GetGatewayMetersQueryCommandHandler(IGetGatewayMetersQueryRepository repository, IScopeDirectory scopes)
    : IQueryHandler<GetGatewayMetersQueryCommand, GatewayMetersResponse>
{
    private const string PathSeparator = " / ";

    public async Task<ErrorOr<GatewayMetersResponse>> Handle(GetGatewayMetersQueryCommand request, CancellationToken cancellationToken)
    {
        GatewayMeterRows? rows = await repository.GetGatewayMetersAsync(request.GatewayId, cancellationToken);

        if (rows is null)
        {
            return Error.NotFound();
        }

        Dictionary<Guid, ScopeOption> listed = rows.Meters.Count == 0
            ? []
            : (await scopes.GetReachableAsync(cancellationToken)).ToDictionary(scope => scope.Id);

        return new GatewayMetersResponse(
            [.. rows.Meters.Select(row => new GatewayMeterItem(row.Id, row.DeviceId, row.DeviceModelName, PathOf(row.ScopeId, listed), row.Version))],
            rows.InOtherScopes);
    }

    // The root is left out, since every path would start with it, unless the meter is in the root itself. A scope that is
    // not listed falls back to a short id, as the record info dialog does.
    private static string PathOf(Guid scopeId, Dictionary<Guid, ScopeOption> listed)
    {
        if (!listed.TryGetValue(scopeId, out ScopeOption? scope))
        {
            return scopeId.ToString("N")[..8];
        }

        Stack<string> names = new([scope.Name]);

        while (scope.ParentId is { } parentId && parentId != AuthorizationScope.RootId && listed.TryGetValue(parentId, out scope))
        {
            names.Push(scope.Name);
        }

        return string.Join(PathSeparator, names);
    }
}
