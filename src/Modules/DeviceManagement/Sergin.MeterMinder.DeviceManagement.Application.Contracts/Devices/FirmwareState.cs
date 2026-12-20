namespace Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices;

/// <summary>
/// Where a device stands against the firmware versions of its model, decided in this order: nothing reported
/// (<see cref="NotReported"/>), the model has no live version (<see cref="NoVersionsDefined"/>, never a mismatch), the
/// expected version was reported (<see cref="Matches"/>), the reported text is no live version of the model
/// (<see cref="Unknown"/>), another live version than the expected one was reported (<see cref="Differs"/>), a live version
/// was reported and none is expected (<see cref="NotExpected"/>). A mismatch is <see cref="Differs"/> or <see cref="Unknown"/>.
/// The names are the SQL's own and travel as text; do not reorder or rename.
/// </summary>
public enum FirmwareState
{
    NotReported,
    NoVersionsDefined,
    Matches,
    Unknown,
    Differs,
    NotExpected,
}
