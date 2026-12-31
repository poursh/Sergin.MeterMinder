namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data.CosemObjects;

/// <summary>
/// A row of <c>dc.cosem_object</c>: one object a meter listed in its association's <c>object_list</c>. Persistence only, so EF owns
/// the table and the model snapshot stays in step; nothing in the domain writes it. The Connector's queue writes the rows with
/// raw SQL when an <c>object_list</c> Get succeeds. The access lists are jsonb text, <c>[{"index":1,"mode":1}]</c>.
/// </summary>
internal sealed class CosemObjectRecord
{
    public Guid DeviceProfileId { get; set; }

    public int ClassId { get; set; }

    public short Version { get; set; }

    public string Obis { get; set; } = string.Empty;

    public string AttributeAccess { get; set; } = "[]";

    public string MethodAccess { get; set; } = "[]";

    public DateTime ReadAtUtc { get; set; }
}
