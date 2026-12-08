using System.Reflection;
using Sergin.Administration.Notifications.Domain.Notifications;
using Sergin.Administration.Settings.Domain.Languages;
using Sergin.Administration.UserAccess.Domain.Users;
using Sergin.MeterMinder.Connector.Domain.ConnectionSettingsAggregate;
using Sergin.MeterMinder.DeviceManagement.Domain.Devices;
using Sergin.SharedKernel.Domain;
using Sergin.SharedKernel.Domain.Users;

namespace Sergin.MeterMinder.IntegrationTests.All.Domain;

/// <summary>
/// Every record a Domain assembly declares is a value object and says so with <see cref="IValueObject"/>, and one
/// that wraps a single <c>Value</c> uses the generic form over that value's type. Domain events are records too and
/// are exempt; so is the short list below of records that are not domain data. No database.
/// </summary>
public sealed class ValueObjectGuardTests
{
    private static readonly Assembly[] DomainAssemblies =
    [
        typeof(UserId).Assembly,
        typeof(Device).Assembly,
        typeof(User).Assembly,
        typeof(Language).Assembly,
        typeof(Notification).Assembly,
        typeof(ConnectionSettings).Assembly,
    ];

    // Records in a Domain assembly that are not value objects, each with the reason.
    private static readonly HashSet<Type> Exempt =
    [
        typeof(SerginStringKeyRules), // the rules a key type adds, not domain data
    ];

    [Fact]
    public void EveryDomainRecord_IsAValueObject()
    {
        IReadOnlyCollection<string> missing =
        [
            .. DomainRecords()
                .Where(type => !typeof(IValueObject).IsAssignableFrom(type))
                .Select(type => type.FullName!)
                .Order(StringComparer.Ordinal),
        ];

        Assert.True(missing.Count == 0, $"Records not marked IValueObject: {string.Join(", ", missing)}");
    }

    [Fact]
    public void ASingleValueRecord_ImplementsTheGenericFormOverItsValueType()
    {
        IReadOnlyCollection<string> wrong =
        [
            .. DomainRecords()
                .Select(type => (Type: type, ValueType: SingleValueType(type)))
                .Where(x => x.ValueType is not null
                    && !typeof(IValueObject<>).MakeGenericType(x.ValueType).IsAssignableFrom(x.Type))
                .Select(x => $"{x.Type.FullName} should implement IValueObject<{x.ValueType!.Name}>")
                .Order(StringComparer.Ordinal),
        ];

        Assert.True(wrong.Count == 0, string.Join(Environment.NewLine, wrong));
    }

    [Fact]
    public void TheGuard_FindsTheKnownRecords()
    {
        IReadOnlyCollection<Type> records = [.. DomainRecords()];

        Assert.Contains(typeof(UserId), records);
        Assert.Contains(typeof(DeviceId), records);
        Assert.Contains(typeof(RowVersion), records);
        Assert.DoesNotContain(typeof(SerginStringKeyRules), records);
    }

    private static IEnumerable<Type> DomainRecords() =>
        DomainAssemblies
            .SelectMany(assembly => assembly.GetTypes())
            .Where(IsRecord)
            .Where(type => !typeof(IDomainEvent).IsAssignableFrom(type))
            .Where(type => !Exempt.Contains(type));

    // The compiler gives every record class a <Clone>$ method; nothing else declares one.
    private static bool IsRecord(Type type) =>
        type.IsClass
        && type.GetMethod("<Clone>$", BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly) is not null;

    // A record wraps a single value when one of its constructors takes exactly one parameter named Value.
    private static Type? SingleValueType(Type type) =>
        type.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            .Select(constructor => constructor.GetParameters())
            .Where(parameters => parameters.Length == 1
                && string.Equals(parameters[0].Name, "value", StringComparison.OrdinalIgnoreCase))
            .Select(parameters => parameters[0].ParameterType)
            .FirstOrDefault();
}
