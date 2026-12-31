using System.Collections.ObjectModel;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem;

namespace Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards;

/// <summary>
/// How one device standard names its meters and settles their system titles. Its texts for people are not here: the domain
/// cannot see <c>TextDefinition</c>, so <see cref="NameKey"/>, <see cref="DescriptionKey"/> and
/// <see cref="LogicalNameHintKey"/> say which texts they are.
/// </summary>
public interface IDeviceStandard
{
    DeviceStandardCode Code { get; }

    /// <summary>The key of the text that names the standard to a person.</summary>
    string NameKey { get; }

    /// <summary>The key of the text that says what choosing the standard means for a model's devices; null when it has none.</summary>
    string? DescriptionKey { get; }

    /// <summary>The key of the text that says what a logical device name looks like under the standard; null when it has none.</summary>
    string? LogicalNameHintKey { get; }

    /// <summary>The COSEM requests this standard offers; empty when it offers none.</summary>
    CosemCatalog Catalog { get; }

    /// <summary>The COSEM objects this standard lists; empty when it lists none.</summary>
    CosemObjectList Objects { get; }

    /// <summary>The keys of the texts that name interface classes the page has no name for, by class id; empty when it needs none.</summary>
    IReadOnlyDictionary<ushort, string> ClassNameKeys => ReadOnlyDictionary<ushort, string>.Empty;

    /// <summary>
    /// The OBIS code of the data object (class 1, attribute 2) holding the firmware the meter runs, as the Connector writes
    /// codes: <c>1-0:0.2.0.255</c>. Each standard names its own, so a later one can differ.
    /// </summary>
    string FirmwareObis { get; }

    /// <summary>What the Connector signs in to a device of this standard with.</summary>
    DeviceSignIn SignIn { get; }

    /// <summary>True when only a gateway model can follow the standard.</summary>
    bool ForGatewaysOnly { get; }

    /// <summary>True when the title follows from the name, so an entered one is ignored.</summary>
    bool DerivesSystemTitle { get; }

    /// <summary>The name as a value object, or a validation error on <c>LogicalDeviceName</c>.</summary>
    ErrorOr<LogicalDeviceName> ValidateName(string value);

    /// <summary>The title for <paramref name="name"/>: derived, or the <paramref name="entered"/> one (a validation error on <c>SystemTitle</c> when none).</summary>
    ErrorOr<SystemTitle> SystemTitleFor(LogicalDeviceName name, SystemTitle? entered);

    /// <summary>The name a device id text suggests, or null when the standard never prefills or the text is not a name of it.</summary>
    LogicalDeviceName? NameFromDeviceId(string deviceIdText);
}
