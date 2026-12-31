namespace Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem.Discovery;

/// <summary>Where the Association LN object_list is: the attribute a Discover reads.</summary>
public static class AssociationObjectList
{
    /// <summary>The Association LN interface class.</summary>
    public const ushort ClassId = 15;

    /// <summary>The association's own logical name.</summary>
    public const string Obis = "0-0:40.0.0.255";

    /// <summary>The <c>object_list</c> attribute.</summary>
    public const byte Index = 2;
}
