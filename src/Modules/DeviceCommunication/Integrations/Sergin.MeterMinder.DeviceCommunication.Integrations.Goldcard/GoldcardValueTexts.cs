using Sergin.SharedKernel.Application.Localizations;

namespace Sergin.MeterMinder.DeviceCommunication.Integrations.Goldcard;

/// <summary>The names of the parts of a Goldcard value, and of its numbers.</summary>
public static class GoldcardValueTexts
{
    private static readonly TextCategory fields = GoldcardTexts.Cosem.Child("Fields");

    private static readonly TextCategory choices = GoldcardTexts.Cosem.Child("Choices");

    public static readonly TextDefinition MeterNumber = fields.Text("MeterNumber", "Meter number");

    public static readonly TextDefinition TaskGroup = fields.Text("TaskGroup", "Task group");

    public static readonly TextDefinition CommunicationType = fields.Text("CommunicationType", "Communication type");

    public static readonly TextDefinition SignIn = fields.Text("SignIn", "Sign-in");

    public static readonly TextDefinition Secret = fields.Text("Secret", "Password or keys");

    public static readonly TextDefinition EncryptionKey = fields.Text("EncryptionKey", "Encryption key (EK)");

    public static readonly TextDefinition BroadcastKey = fields.Text("BroadcastKey", "Broadcast key (GK)");

    public static readonly TextDefinition AuthenticationKey = fields.Text("AuthenticationKey", "Authentication key (AK)");

    public static readonly TextDefinition MasterKey = fields.Text("MasterKey", "Master key (MK)");

    public static readonly TextDefinition Node = fields.Text("Node", "Node");

    public static readonly TextDefinition ShortAddress = fields.Text("ShortAddress", "Short address");

    public static readonly TextDefinition Parent = fields.Text("Parent", "Parent node");

    public static readonly TextDefinition Signal = fields.Text("Signal", "Signal");

    public static readonly TextDefinition NodeStatus = fields.Text("NodeStatus", "Status");

    public static readonly TextDefinition Longitude = fields.Text("Longitude", "Longitude");

    public static readonly TextDefinition Latitude = fields.Text("Latitude", "Latitude");

    public static readonly TextDefinition Phase = fields.Text("Phase", "Phase");

    public static readonly TextDefinition RecordNumber = fields.Text("RecordNumber", "Record number");

    public static readonly TextDefinition EventTime = fields.Text("EventTime", "Event time");

    public static readonly TextDefinition EventCode = fields.Text("EventCode", "Event code");

    public static readonly TextDefinition Values = fields.Text("Values", "Values");

    public static readonly TextDefinition ImageKind = fields.Text("ImageKind", "For");

    public static readonly TextDefinition ImageId = fields.Text("ImageId", "Upgrade number");

    public static readonly TextDefinition Md5 = fields.Text("Md5", "MD5 of the file");

    public static readonly TextDefinition ImageVersion = fields.Text("ImageVersion", "Firmware version");

    public static readonly TextDefinition ImageSize = fields.Text("ImageSize", "File size in bytes");

    public static readonly TextDefinition Plc = choices.Text("Plc", "PLC");

    public static readonly TextDefinition Rf = choices.Text("Rf", "RF");

    public static readonly TextDefinition Rs485 = choices.Text("Rs485", "RS485");

    public static readonly TextDefinition NoSignIn = choices.Text("NoSignIn", "None");

    public static readonly TextDefinition Lls = choices.Text("Lls", "Password (LLS)");

    public static readonly TextDefinition Hls = choices.Text("Hls", "Keys (HLS)");

    public static readonly TextDefinition Joined = choices.Text("Joined", "Joined");

    public static readonly TextDefinition Joining = choices.Text("Joining", "Joining");

    public static readonly TextDefinition PhaseUnknown = choices.Text("PhaseUnknown", "Unknown");

    public static readonly TextDefinition PhaseA = choices.Text("PhaseA", "Phase A");

    public static readonly TextDefinition PhaseB = choices.Text("PhaseB", "Phase B");

    public static readonly TextDefinition PhaseC = choices.Text("PhaseC", "Phase C");

    public static readonly TextDefinition ForMeter = choices.Text("ForMeter", "Meter");

    public static readonly TextDefinition ForDcu = choices.Text("ForDcu", "DCU");

    public static readonly TextDefinition ForMeterModem = choices.Text("ForMeterModem", "Meter modem");

    public static readonly TextDefinition ForDcuModem = choices.Text("ForDcuModem", "DCU modem");

    public static readonly TextDefinition ImageNotStarted = choices.Text("ImageNotStarted", "Not started");

    public static readonly TextDefinition ImageStarted = choices.Text("ImageStarted", "Started");

    public static readonly TextDefinition ImageVerifying = choices.Text("ImageVerifying", "Verifying");

    public static readonly TextDefinition ImageVerified = choices.Text("ImageVerified", "Verified");

    public static readonly TextDefinition ImageVerifyFailed = choices.Text("ImageVerifyFailed", "Verification failed");

    public static readonly TextDefinition ImageActivating = choices.Text("ImageActivating", "Activating");

    public static readonly TextDefinition ImageActivated = choices.Text("ImageActivated", "Activated");

    public static readonly TextDefinition ImageActivateFailed = choices.Text("ImageActivateFailed", "Activation failed");

    public static readonly TextDefinition LogFile1 = choices.Text("LogFile1", "Log file 1");

    public static readonly TextDefinition LogFile2 = choices.Text("LogFile2", "Log file 2");

    public static readonly TextDefinition LogFile3 = choices.Text("LogFile3", "Log file 3");

    public static readonly TextDefinition LogFile4 = choices.Text("LogFile4", "Log file 4");

    public static readonly TextDefinition LogFile5 = choices.Text("LogFile5", "Log file 5");

    public static readonly TextDefinition LogFile6 = choices.Text("LogFile6", "Log file 6");

    public static readonly TextDefinition LogFile7 = choices.Text("LogFile7", "Log file 7");

    public static readonly TextDefinition LogFile8 = choices.Text("LogFile8", "Log file 8");

    public static readonly TextDefinition LogFile9 = choices.Text("LogFile9", "Log file 9");

    public static readonly TextDefinition LogFile10 = choices.Text("LogFile10", "Log file 10");

    public static readonly TextDefinition LogFile11 = choices.Text("LogFile11", "Log file 11");

    public static readonly TextDefinition LogFile12 = choices.Text("LogFile12", "Log file 12");

    public static readonly TextDefinition LogFile13 = choices.Text("LogFile13", "Log file 13");

    public static readonly TextDefinition LogFile14 = choices.Text("LogFile14", "Log file 14");

    public static readonly TextDefinition LogFile15 = choices.Text("LogFile15", "Log file 15");

    public static readonly TextDefinition AllLogFiles = choices.Text("AllLogFiles", "All log files");
}
