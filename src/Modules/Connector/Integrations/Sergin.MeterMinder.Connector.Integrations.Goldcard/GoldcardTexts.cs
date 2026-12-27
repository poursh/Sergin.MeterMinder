using Sergin.MeterMinder.Connector.Application.Configurations.DeviceStandards;
using Sergin.SharedKernel.Application.Localizations;

namespace Sergin.MeterMinder.Connector.Integrations.Goldcard;

/// <summary>The texts of the Goldcard integration.</summary>
public static class GoldcardTexts
{
    public static readonly TextDefinition DcuName = DeviceStandardTexts.Category.Text("GoldcardDcu", "Goldcard DCU");

    public static readonly TextDefinition DcuDescription = DeviceStandardTexts.Category.Text(
        "GoldcardDcuDescription", "The DCU signs in with a password. It needs no keys and no system title.");

    public static readonly TextDefinition DcuLogicalNameHint = DeviceStandardTexts.Category.Text(
        "GoldcardDcuLogicalNameHint", "The DCU number: 1 to 16 printable ASCII characters.");

    private static readonly TextCategory cosem = DeviceStandardTexts.Category.Child("Goldcard");

    private static readonly TextCategory objects = cosem.Child("Objects");

    private static readonly TextCategory commands = cosem.Child("Commands");

    private static readonly TextCategory confirms = cosem.Child("Confirms");

    private static readonly TextCategory methods = cosem.Child("Methods");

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

    public static readonly TextDefinition BackupAddressSet = commands.Text("BackupAddressSet", "Backup HES address — set");

    public static readonly TextDefinition BackupPortSet = commands.Text("BackupPortSet", "Backup HES port — set");

    public static readonly TextDefinition HesAddressSet = commands.Text("HesAddressSet", "HES address — set");

    public static readonly TextDefinition HesPortSet = commands.Text("HesPortSet", "HES port — set");

    public static readonly TextDefinition ApnSet = commands.Text("ApnSet", "APN — set");

    public static readonly TextDefinition GprsUserSet = commands.Text("GprsUserSet", "GPRS user name — set");

    public static readonly TextDefinition GprsPasswordSet = commands.Text("GprsPasswordSet", "GPRS password — set");

    public static readonly TextDefinition HeartbeatSet = commands.Text("HeartbeatSet", "Heartbeat interval — set");

    public static readonly TextDefinition Reboot = commands.Text("Reboot", "DCU — reboot");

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

    public static readonly TextDefinition RebootHelp = methods.Text("Reboot", "Restarts the DCU.");
}
