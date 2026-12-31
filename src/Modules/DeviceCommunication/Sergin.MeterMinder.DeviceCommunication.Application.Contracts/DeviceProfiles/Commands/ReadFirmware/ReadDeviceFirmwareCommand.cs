using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.ReadFirmware;

/// <summary>
/// Read now: reads the firmware identifier from a connected meter, through the COSEM request path (the Get of its standard's
/// <c>FirmwareObis</c>, class 1, attribute 2), and records the answer on the device profile like the listener does on every
/// connection. The read time always moves; <c>dc.device.firmware-reported.v1</c> is published only when the text is new or
/// changed. A meter that is not connected fails the run with <c>Cosem.NotConnected</c>. A task on one device profile, at most
/// one unfinished per profile. Requires <c>permission.dc.devices.cosem-read</c> (the right that sends a Get to a meter), and the
/// device in the caller's reach in DeviceManagement.
/// </summary>
public sealed record ReadDeviceFirmwareCommand(DeviceProfileId Id) : ITaskCommand<DeviceProfile, DeviceProfileId>;
