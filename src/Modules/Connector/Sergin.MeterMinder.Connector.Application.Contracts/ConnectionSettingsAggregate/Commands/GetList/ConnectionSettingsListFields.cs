using Sergin.SharedKernel.Application.Commands.Queries;

namespace Sergin.MeterMinder.Connector.Application.Contracts.ConnectionSettingsAggregate.Commands.GetList;

/// <summary>What the connection settings list may be sorted by; it has no filters, and its search reads the name and the client system title.</summary>
public static class ConnectionSettingsListFields
{
    public const string Name = "name";

    public static ListFieldSet Set { get; } = ListFieldSet.Create(ListField.SortOnly(Name));
}
