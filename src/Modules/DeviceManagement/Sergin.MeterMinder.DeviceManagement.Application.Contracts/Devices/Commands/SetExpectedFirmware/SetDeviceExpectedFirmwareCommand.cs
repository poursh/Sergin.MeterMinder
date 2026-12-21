using Sergin.MeterMinder.DeviceManagement.Domain.Devices;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers.DeviceModels;
using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Commands.SetExpectedFirmware;

/// <summary>Sets the firmware version a device is expected to run; a <see langword="null"/> version clears it.</summary>
/// <remarks>A transition with its version <c>NotShown</c>: hidden in the generated views, since picking a model's firmware needs a picker the device pages do not have yet.</remarks>
public sealed record SetDeviceExpectedFirmwareCommand(DeviceIntenralId Id, FirmwareVersionId? FirmwareVersionId)
    : ICommand<SetDeviceExpectedFirmwareCommandResponse>, ITransitionCommand<Device, DeviceIntenralId>;
