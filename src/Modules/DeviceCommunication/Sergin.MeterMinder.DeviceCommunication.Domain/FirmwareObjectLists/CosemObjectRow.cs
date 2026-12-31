using Sergin.SharedKernel.Domain;

namespace Sergin.MeterMinder.DeviceCommunication.Domain.FirmwareObjectLists;

/// <summary>One row of an object list: the object (its class id and OBIS code) and the version of its class.</summary>
/// <param name="ClassId">The COSEM interface class id.</param>
/// <param name="Obis">The logical name, written <c>A-B:C.D.E.F</c>.</param>
/// <param name="Version">The interface class version.</param>
public readonly record struct CosemObjectRow(ushort ClassId, string Obis, byte Version) : IValueObject;
