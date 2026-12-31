using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem;

namespace Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards;

/// <summary>The device standards this process loaded, by code. Generic is always one of them.</summary>
public sealed class DeviceStandardRegistry
{
    private const ushort AssociationClassId = 15;

    private readonly Dictionary<DeviceStandardCode, IDeviceStandard> byCode = [];

    /// <param name="standards">The standards besides Generic, which is added when absent.</param>
    /// <exception cref="InvalidOperationException">Two standards have the same code.</exception>
    public DeviceStandardRegistry(IEnumerable<IDeviceStandard> standards)
    {
        ArgumentNullException.ThrowIfNull(standards);

        foreach (IDeviceStandard standard in standards.Where(item => item is not GenericStandard).Prepend(Generic))
        {
            if (!byCode.TryAdd(standard.Code, standard))
            {
                throw new InvalidOperationException(
                    $"The device standard code '{standard.Code}' is used by both {byCode[standard.Code].GetType().FullName} and {standard.GetType().FullName}.");
            }
        }

        All = [Generic, .. byCode.Values.Where(item => item != Generic).OrderBy(item => item.Code.Value, StringComparer.Ordinal)];
    }

    /// <summary>The standard of a device whose model chose none.</summary>
    public static IDeviceStandard Generic { get; } = new GenericStandard();

    /// <summary>Generic, then the others by code.</summary>
    public IReadOnlyList<IDeviceStandard> All { get; }

    /// <summary>The standards declared in <paramref name="assemblies"/>.</summary>
    /// <exception cref="InvalidOperationException">A standard cannot be created, or two have the same code.</exception>
    public static DeviceStandardRegistry FromAssemblies(IEnumerable<Assembly> assemblies)
    {
        ArgumentNullException.ThrowIfNull(assemblies);

        return FromTypes(assemblies.Distinct().SelectMany(assembly => assembly.GetTypes()));
    }

    /// <summary>The standards among <paramref name="types"/>: every concrete <see cref="IDeviceStandard"/> class.</summary>
    /// <exception cref="InvalidOperationException">A standard cannot be created, or two have the same code.</exception>
    public static DeviceStandardRegistry FromTypes(IEnumerable<Type> types)
    {
        ArgumentNullException.ThrowIfNull(types);

        return new DeviceStandardRegistry(
            types.Where(type => type is { IsClass: true, IsAbstract: false } && type.IsAssignableTo(typeof(IDeviceStandard))).Select(Create));
    }

    /// <exception cref="InvalidOperationException">No loaded standard has the code.</exception>
    public IDeviceStandard Get(DeviceStandardCode code)
        => TryGet(code, out IDeviceStandard? standard) ? standard : throw new InvalidOperationException($"Unknown device standard code '{code}'.");

    /// <summary>The standard with that code; Generic when there is no code, never when the code is unknown.</summary>
    /// <exception cref="InvalidOperationException">No loaded standard has the code.</exception>
    public IDeviceStandard GetOrGeneric(DeviceStandardCode? code) => code is null ? Generic : Get(code);

    public bool TryGet(DeviceStandardCode code, [NotNullWhen(true)] out IDeviceStandard? standard) => byCode.TryGetValue(code, out standard);

    /// <summary>
    /// The requests the standard offers for a device of <paramref name="kind"/>. A gateway measures and switches nothing: of a
    /// meter's catalog it has the clock only. A catalog written for gateways is offered whole.
    /// </summary>
    public CosemCatalog CatalogOf(DeviceStandardCode code, DeviceKind kind)
        => TakesClockOnly(code, kind)
            ? new CosemCatalog(Get(code).Catalog.Entries.Where(entry => entry.ClassId == ClockCosem.ClassId))
            : Get(code).Catalog;

    /// <summary>The objects the standard lists for a device of <paramref name="kind"/>: for a gateway its association and its clock, unless the list is written for gateways.</summary>
    public CosemObjectList ObjectsOf(DeviceStandardCode code, DeviceKind kind)
        => TakesClockOnly(code, kind)
            ? new CosemObjectList(Get(code).Objects.Objects.Where(item => item.ClassId is ClockCosem.ClassId or AssociationClassId))
            : Get(code).Objects;

    /// <summary>The codes of the standards that sign in with <paramref name="signIn"/>, for SQL that reads a stored standard.</summary>
    public IReadOnlyList<string> CodesSigningInWith(DeviceSignIn signIn)
        => [.. All.Where(standard => standard.SignIn == signIn).Select(standard => standard.Code.Value)];

    private bool TakesClockOnly(DeviceStandardCode code, DeviceKind kind) => kind == DeviceKind.Gateway && !Get(code).ForGatewaysOnly;

    private static IDeviceStandard Create(Type type)
    {
        try
        {
            return (IDeviceStandard)Activator.CreateInstance(type)!;
        }
        catch (Exception ex) when (ex is MissingMethodException or TargetInvocationException)
        {
            throw new InvalidOperationException(
                $"The device standard {type.FullName} cannot be created: {(ex.InnerException ?? ex).Message}", ex);
        }
    }
}
