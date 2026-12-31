using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceStandards;
using Sergin.SharedKernel.Application.Localizations;

namespace Sergin.MeterMinder.DeviceCommunication.Integrations.Goldcard;

/// <summary>The texts of the Goldcard integration.</summary>
public static class GoldcardTexts
{
    public static readonly TextDefinition DcuName = DeviceStandardTexts.Category.Text("GoldcardDcu", "Goldcard DCU");

    public static readonly TextDefinition DcuDescription = DeviceStandardTexts.Category.Text(
        "GoldcardDcuDescription", "The DCU signs in with a password. It needs no keys and no system title.");

    public static readonly TextDefinition DcuLogicalNameHint = DeviceStandardTexts.Category.Text(
        "GoldcardDcuLogicalNameHint", "The DCU number: 1 to 16 printable ASCII characters.");

    internal static readonly TextCategory Cosem = DeviceStandardTexts.Category.Child("Goldcard");

    private static readonly TextCategory objects = Cosem.Child("Objects");

    private static readonly TextCategory commands = Cosem.Child("Commands");

    private static readonly TextCategory confirms = Cosem.Child("Confirms");

    private static readonly TextCategory methods = Cosem.Child("Methods");

    private static readonly TextCategory classes = Cosem.Child("Classes");

    public static readonly TextDefinition SerialNumber = objects.Text("SerialNumber", "DCU serial number");

    public static readonly TextDefinition FirmwareVersion = objects.Text("FirmwareVersion", "DCU firmware version");

    public static readonly TextDefinition BackupAddress = objects.Text("BackupAddress", "Backup HES address");

    public static readonly TextDefinition BackupPort = objects.Text("BackupPort", "Backup HES port");

    public static readonly TextDefinition HesAddress = objects.Text("HesAddress", "HES address");

    public static readonly TextDefinition HesPort = objects.Text("HesPort", "HES port");

    public static readonly TextDefinition Apn = objects.Text("Apn", "APN");

    public static readonly TextDefinition GprsUser = objects.Text("GprsUser", "GPRS user name");

    public static readonly TextDefinition GprsPassword = objects.Text("GprsPassword", "GPRS password");

    public static readonly TextDefinition Heartbeat = objects.Text("Heartbeat", "Heartbeat interval");

    public static readonly TextDefinition Commands = objects.Text("Commands", "DCU commands");

    public static readonly TextDefinition MeterList = objects.Text("MeterList", "Meter list");

    public static readonly TextDefinition Topology = objects.Text("Topology", "Network topology");

    public static readonly TextDefinition LoadProfile1 = objects.Text("LoadProfile1", "Load profile 1");

    public static readonly TextDefinition LoadProfile2 = objects.Text("LoadProfile2", "Load profile 2");

    public static readonly TextDefinition LoadProfile3 = objects.Text("LoadProfile3", "Load profile 3");

    public static readonly TextDefinition LoadProfile4 = objects.Text("LoadProfile4", "Load profile 4");

    public static readonly TextDefinition LoadProfile5 = objects.Text("LoadProfile5", "Load profile 5");

    public static readonly TextDefinition MonthlyBilling = objects.Text("MonthlyBilling", "Monthly billing");

    public static readonly TextDefinition StandardEvents = objects.Text("StandardEvents", "Standard events");

    public static readonly TextDefinition FraudEvents = objects.Text("FraudEvents", "Fraud events");

    public static readonly TextDefinition RelayEvents = objects.Text("RelayEvents", "Relay events");

    public static readonly TextDefinition GridEvents = objects.Text("GridEvents", "Grid events");

    public static readonly TextDefinition LogUpload = objects.Text("LogUpload", "Log upload");

    public static readonly TextDefinition ImageType = objects.Text("ImageType", "Image type");

    public static readonly TextDefinition ImageTransfer = objects.Text("ImageTransfer", "Image transfer");

    public static readonly TextDefinition ImageTargets = objects.Text("ImageTargets", "Image targets");

    public static readonly TextDefinition BackupAddressSet = commands.Text("BackupAddressSet", "Backup HES address — set");

    public static readonly TextDefinition BackupPortSet = commands.Text("BackupPortSet", "Backup HES port — set");

    public static readonly TextDefinition HesAddressSet = commands.Text("HesAddressSet", "HES address — set");

    public static readonly TextDefinition HesPortSet = commands.Text("HesPortSet", "HES port — set");

    public static readonly TextDefinition ApnSet = commands.Text("ApnSet", "APN — set");

    public static readonly TextDefinition GprsUserSet = commands.Text("GprsUserSet", "GPRS user name — set");

    public static readonly TextDefinition GprsPasswordSet = commands.Text("GprsPasswordSet", "GPRS password — set");

    public static readonly TextDefinition HeartbeatSet = commands.Text("HeartbeatSet", "Heartbeat interval — set");

    public static readonly TextDefinition Reboot = commands.Text("Reboot", "DCU — reboot");

    public static readonly TextDefinition MeterListSet = commands.Text("MeterListSet", "Meter list — set");

    public static readonly TextDefinition MeterDelete = commands.Text("MeterDelete", "Meters — delete from the DCU");

    public static readonly TextDefinition LogUrlSet = commands.Text("LogUrlSet", "Log upload address — set");

    public static readonly TextDefinition LogUploadRun = commands.Text("LogUpload", "Log — upload");

    public static readonly TextDefinition ImageTypeSet = commands.Text("ImageTypeSet", "Image type — set");

    public static readonly TextDefinition ImageStart = commands.Text("ImageStart", "Image transfer — start");

    public static readonly TextDefinition ImageVerify = commands.Text("ImageVerify", "Image — verify");

    public static readonly TextDefinition ImageActivate = commands.Text("ImageActivate", "Image — activate");

    public static readonly TextDefinition ImageTypesSet = commands.Text("ImageTypesSet", "Image types to upgrade — set");

    public static readonly TextDefinition ImageMetersSet = commands.Text("ImageMetersSet", "Meters to upgrade — set");

    public static readonly TextDefinition BackupAddressConfirm = confirms.Text(
        "BackupAddressSet", "Change the backup HES address? With a wrong address the DCU cannot reach the HES when the main one fails.");

    public static readonly TextDefinition BackupPortConfirm = confirms.Text(
        "BackupPortSet", "Change the backup HES port? With a wrong port the DCU cannot reach the HES when the main one fails.");

    public static readonly TextDefinition HesAddressConfirm = confirms.Text(
        "HesAddressSet", "Change the HES address? The DCU then connects to the new address and may not come back here. The answer can get lost: check the DCU afterwards.");

    public static readonly TextDefinition HesPortConfirm = confirms.Text(
        "HesPortSet", "Change the HES port? The DCU then connects to the new port and may not come back here. The answer can get lost: check the DCU afterwards.");

    public static readonly TextDefinition ApnConfirm = confirms.Text(
        "ApnSet", "Change the APN? With a wrong APN the DCU loses its mobile connection, and someone must visit it.");

    public static readonly TextDefinition GprsUserConfirm = confirms.Text(
        "GprsUserSet", "Change the GPRS user name? With a wrong name the DCU loses its mobile connection, and someone must visit it.");

    public static readonly TextDefinition GprsPasswordConfirm = confirms.Text(
        "GprsPasswordSet", "Change the GPRS password? With a wrong password the DCU loses its mobile connection, and someone must visit it.");

    public static readonly TextDefinition HeartbeatConfirm = confirms.Text(
        "HeartbeatSet", "Change the heartbeat interval? The vendor gives no unit: read the value in use first.");

    public static readonly TextDefinition RebootConfirm = confirms.Text(
        "Reboot", "Reboot the DCU? The connection ends, and its meters are out of reach until it is back. The answer can get lost: check the DCU afterwards.");

    public static readonly TextDefinition MeterListConfirm = confirms.Text(
        "MeterListSet", "Write the meter list? It may replace the DCU's present list: the vendor does not say. Enter every meter the DCU must keep, each with its password or keys: a read does not show them.");

    public static readonly TextDefinition MeterDeleteConfirm = confirms.Text(
        "MeterDelete", "Delete these meters from the DCU? It stops reading them, and they are out of reach until they are written to its meter list again.");

    public static readonly TextDefinition LogUrlConfirm = confirms.Text("LogUrlSet", "Change the address the DCU uploads its logs to?");

    public static readonly TextDefinition LogUploadConfirm = confirms.Text(
        "LogUpload", "Upload the log? The DCU sends it to the upload address. This system does not receive it.");

    public static readonly TextDefinition ImageTypeConfirm = confirms.Text("ImageTypeSet", "Change the image type? It says what the next firmware file is for.");

    public static readonly TextDefinition ImageStartConfirm = confirms.Text(
        "ImageStart", "Start an image transfer? The DCU then waits for the firmware file, which cannot be sent from here.");

    public static readonly TextDefinition ImageVerifyConfirm = confirms.Text("ImageVerify", "Verify the firmware the DCU received?");

    public static readonly TextDefinition ImageActivateConfirm = confirms.Text(
        "ImageActivate", "Activate the firmware the DCU received? It can restart, and wrong firmware can put it out of use. The answer can get lost: check the DCU afterwards.");

    public static readonly TextDefinition ImageTypesConfirm = confirms.Text(
        "ImageTypesSet", "Change the list of image types? The vendor does not document its form, so the DCU may refuse it.");

    public static readonly TextDefinition ImageMetersConfirm = confirms.Text(
        "ImageMetersSet", "Change the list of meters to upgrade? The vendor does not document its form, so the DCU may refuse it.");

    public static readonly TextDefinition MeterDeleteHelp = methods.Text("MeterDelete", "Deletes the given meters from the DCU's list.");

    public static readonly TextDefinition LogUploadHelp = methods.Text("LogUpload", "Sends one log file, or all of them, to the upload address.");

    public static readonly TextDefinition ImageStartHelp = methods.Text("ImageStart", "Starts the transfer of a firmware file.");

    public static readonly TextDefinition ImageBlockHelp = methods.Text("ImageBlock", "Takes one block of the file. Sending a firmware file is not available here.");

    public static readonly TextDefinition ImageVerifyHelp = methods.Text("ImageVerify", "Checks the firmware the DCU received.");

    public static readonly TextDefinition ImageActivateHelp = methods.Text("ImageActivate", "Puts the received firmware to use.");

    public static readonly TextDefinition ImageTransferClass = classes.Text("ImageTransfer", "Image transfer");

    public static readonly TextDefinition LogUploadClass = classes.Text("LogUpload", "Log upload");

    public static readonly TextDefinition RebootHelp = methods.Text("Reboot", "Restarts the DCU.");
}
