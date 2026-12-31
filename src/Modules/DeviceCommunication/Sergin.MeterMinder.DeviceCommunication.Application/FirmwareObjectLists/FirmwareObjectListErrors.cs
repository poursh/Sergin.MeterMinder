using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.FirmwareObjectLists;
using Sergin.SharedKernel.Domain.Localizations;

namespace Sergin.MeterMinder.DeviceCommunication.Application.FirmwareObjectLists;

internal static class FirmwareObjectListErrors
{
    internal static Error ListExists() => Error.Conflict(
        "FirmwareObjectList.ListExists", FirmwareObjectListTexts.ListExists.Default, ErrorText.Of(FirmwareObjectListTexts.ListExists.Key.Value));

    internal static Error StandardListsNothing() => Error.Validation(
        "FirmwareObjectList.StandardListsNothing", FirmwareObjectListTexts.StandardListsNothing.Default, ErrorText.Of(FirmwareObjectListTexts.StandardListsNothing.Key.Value));

    internal static Error ObjectExists() => Error.Conflict(
        "FirmwareObjectList.ObjectExists", FirmwareObjectListTexts.ObjectExists.Default, ErrorText.Of(FirmwareObjectListTexts.ObjectExists.Key.Value));

    internal static Error ObjectNotInList() => Error.NotFound(
        "FirmwareObjectList.ObjectNotInList", FirmwareObjectListTexts.ObjectNotInList.Default, ErrorText.Of(FirmwareObjectListTexts.ObjectNotInList.Key.Value));
}
