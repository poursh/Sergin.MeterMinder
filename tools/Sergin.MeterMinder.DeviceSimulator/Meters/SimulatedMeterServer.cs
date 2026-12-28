using System.Text;
using Gurux.DLMS;
using Gurux.DLMS.Enums;
using Gurux.DLMS.Objects;
using Gurux.DLMS.Objects.Enums;
using Gurux.DLMS.Secure;

namespace Sergin.MeterMinder.DeviceSimulator.Meters;

/// <summary>
/// One FID2 meter's DLMS server: the first-version object model (spec, "The simulator"), a management association
/// (client SAP 1, HLS-GMAC, ciphered) and a public association (client SAP 16, no security, two objects only).
/// A gateway (<see cref="MeterType.Gateway"/>) has no active energy, so no load profile, and no disconnect control.
/// In its second mode, a Goldcard DCU or a meter behind one, the management association takes a password (LLS) instead, nothing
/// is ciphered, and there is no public association.
/// Not thread-safe: its meter drives it from one loop.
/// </summary>
internal sealed class SimulatedMeterServer : GXDLMSSecureServer
{
    public const int ManagementClient = 1;
    public const int PublicClient = 16;
    public const string DefaultFirmwareVersion = "1.0.0";
    private const int PreEstablishedClient = 102;
    private const int ManagementLogicalDevice = 1;
    private const short MinDeviation = -720;
    private const short MaxDeviation = 840;

    // The selectors an attribute lists, as Gurux takes them: bit n is selector n. Its own default for a buffer sets bits 0 and 1.
    private const byte ByRangeAccess = 1 << 1;
    private const byte ByEntryAccess = 1 << ByEntrySelector;
    private const int ByEntrySelector = 2;
    private const int ByRangeSelector = 1;

    // A demanding meter's zone, UTC+03:30 in minutes (Blue Book sign). It goes by this whatever deviation it is sent.
    private const short DemandingDeviation = -210;
    private const string CurrentAssociation = "0.0.40.0.0.255";

    // FID2 §2.2.3: at least 1024 bytes on the IP port.
    private const ushort MaxPduSize = 1024;

    // FID2 Table 4: the services a meter offers. Each association negotiates against this.
    private const Conformance Services =
        Conformance.GeneralProtection | Conformance.GeneralBlockTransfer | Conformance.BlockTransferWithGetOrRead |
        Conformance.BlockTransferWithSetOrWrite | Conformance.BlockTransferWithAction | Conformance.MultipleReferences |
        Conformance.DataNotification | Conformance.Get | Conformance.Set | Conformance.SelectiveAccess | Conformance.Action;

    private readonly MeterState state;
    private readonly TimeProvider time;
    private readonly BlockTransferGuard blocks;

    private readonly bool demanding;

    // Set in the password mode only.
    private readonly byte[]? password;
    private readonly GXDLMSAssociationLogicalName management;
    private readonly GXDLMSAssociationLogicalName publicAssociation;
    private readonly GXDLMSClock clock = new("0.0.1.0.0.255");
    private readonly GXDLMSProfileGeneric loadProfile;
    private readonly GXDLMSDisconnectControl disconnectControl = new("0.0.96.3.10.255");
    private readonly GXDLMSRegister activeEnergyImport = new("1.0.1.8.0.255");
    private readonly GXDLMSRegister activeEnergyExport = new("1.0.2.8.0.255");
    private readonly GXDLMSData receiveFrameCounter = new("0.0.43.1.0.255");
    private readonly GXDLMSPushSetup connectivityPush = new("0.0.25.9.0.255");
    private readonly GXDLMSPushSetup installationPush = new("0.7.25.9.0.255");

    /// <param name="objectListDiffers">Lists <c>0.0.96.1.4.255</c> in version 1 and leaves out <c>0.0.96.1.5.255</c>, so the object list differs from every other meter's by one object and one version.</param>
    /// <param name="demanding">
    /// Uses the freedom the standards give a meter: its buffers take by-range access only (IDIS makes no other mandatory), its load
    /// profile leaves out what follows from the row before, and a remote reconnect only arms it (control mode 1).
    /// </param>
    /// <param name="firmwareVersion">The text the meter answers for its active firmware identifier (class 1, <c>1-0:0.2.0.255</c>); null leaves the object out, so the meter refuses a Get of it.</param>
    public SimulatedMeterServer(
        MeterIdentity identity, MeterState state, MeterSecurity security, TimeProvider time, string? firmwareVersion = DefaultFirmwareVersion, bool objectListDiffers = false,
        bool demanding = false)
        : this(
            new GivenNames(identity.LogicalDeviceName, identity.SerialNumber, identity.UtilityDeviceId), identity.Type == MeterType.Gateway,
            state, new Ciphers(identity.SystemTitle, security), password: null, time, firmwareVersion, objectListDiffers, demanding)
    {
    }

    /// <summary>A Goldcard DCU or a meter behind one: signs in by password, unciphered. Its number is its name and its serial number.</summary>
    /// <param name="firmwareVersion">As for a FID2 meter, but a DCU answers it for <c>0-0:96.1.9.255</c>.</param>
    public SimulatedMeterServer(string number, bool isGateway, MeterState state, string password, TimeProvider time, string? firmwareVersion = DefaultFirmwareVersion)
        : this(
            new GivenNames(number, number, number), isGateway, state, ciphers: null, Encoding.ASCII.GetBytes(password), time, firmwareVersion, objectListDiffers: false, demanding: false)
    {
    }

    private SimulatedMeterServer(
        GivenNames names, bool isGateway, MeterState state, Ciphers? ciphers, byte[]? password, TimeProvider time, string? firmwareVersion, bool objectListDiffers, bool demanding)
        : base(true, InterfaceType.WRAPPER)
    {
        this.state = state;
        this.time = time;
        this.password = password;
        this.demanding = demanding;
        blocks = new BlockTransferGuard(ciphers?.Keys);

        if (ciphers is not null)
        {
            Ciphering.SystemTitle = ciphers.SystemTitle;
            Ciphering.BlockCipherKey = ciphers.Keys.EncryptionKey;
            Ciphering.AuthenticationKey = ciphers.Keys.AuthenticationKey;
            Ciphering.Security = Security.AuthenticationEncryption;
            Kek = ciphers.Keys.MasterKey;
        }

        PushClientAddress = PreEstablishedClient;
        Conformance = Services;
        MaxReceivePDUSize = MaxPduSize;

        var logicalDeviceName = new GXDLMSData("0.0.42.0.0.255") { Value = Encoding.ASCII.GetBytes(names.LogicalDeviceName) };
        var ipv4 = new GXDLMSIp4Setup("0.0.25.1.0.255");
        GXDLMSSecuritySetup? securitySetup = ciphers is null ? null : new("0.0.43.0.0.255")
        {
            SecurityPolicy = SecurityPolicy.AuthenticatedRequest | SecurityPolicy.EncryptedRequest | SecurityPolicy.AuthenticatedResponse | SecurityPolicy.EncryptedResponse,
            SecuritySuite = SecuritySuite.Suite0,
            ServerSystemTitle = ciphers.SystemTitle,
            Guek = ciphers.Keys.EncryptionKey,
            Gbek = ciphers.Keys.EncryptionKey,
            Gak = ciphers.Keys.AuthenticationKey,
        };

        // Gurux's Scaler is the multiplier: 1 is a scaler of 0 on the wire, 0.1 is -1.
        activeEnergyImport.Scaler = 1;
        activeEnergyImport.Unit = Unit.ActiveEnergy;
        activeEnergyExport.Scaler = 1;
        activeEnergyExport.Unit = Unit.ActiveEnergy;
        activeEnergyExport.Value = 0U;
        var activePower = new GXDLMSRegister("1.0.1.7.0.255") { Scaler = 1, Unit = Unit.ActivePower, Value = (uint)Math.Round(state.LoadWatts) };
        var voltage = new GXDLMSRegister("1.0.32.7.0.255") { Scaler = 0.1, Unit = Unit.Voltage, Value = (ushort)2300 };
        var eventCode = new GXDLMSData("0.0.96.11.0.255") { Value = (ushort)0 };
        loadProfile = BuildLoadProfile();
        GXDLMSProfileGeneric eventLog = BuildEventLog(eventCode);
        foreach (GXDLMSProfileGeneric profile in new[] { loadProfile, eventLog })
        {
            profile.SetAccessSelector(2, demanding ? ByRangeAccess : (byte)(ByRangeAccess | ByEntryAccess));
        }

        disconnectControl.ControlMode = demanding ? ControlMode.Mode1 : ControlMode.Mode2;
        receiveFrameCounter.Value = state.ReceivedInvocationCounter;

        installationPush.PushObjectList.Add(new(logicalDeviceName, new GXDLMSCaptureObject(2, 0)));
        connectivityPush.PushObjectList.Add(new(logicalDeviceName, new GXDLMSCaptureObject(2, 0)));
        connectivityPush.PushObjectList.Add(new(ipv4, new GXDLMSCaptureObject(3, 0)));

        management = new GXDLMSAssociationLogicalName(CurrentAssociation)
        {
            ClientSAP = ManagementClient,
            ServerSAP = ManagementLogicalDevice,
        };
        if (securitySetup is not null)
        {
            management.SecuritySetupReference = securitySetup.LogicalName;
        }

        management.AuthenticationMechanismName.MechanismId = securitySetup is null ? Authentication.Low : Authentication.HighGMAC;
        management.XDLMSContextInfo.Conformance = Services;
        management.XDLMSContextInfo.MaxReceivePduSize = MaxPduSize;
        management.XDLMSContextInfo.MaxSendPduSize = MaxPduSize;
        management.ApplicationContextName.ContextId = securitySetup is null ? ApplicationContextName.LogicalName : ApplicationContextName.LogicalNameWithCiphering;

        // Its own logical name only so Items can hold both; a client always addresses the association it is in
        // as 0.0.40.0.0.255, which FindObject maps to whichever association the request came on.
        publicAssociation = new GXDLMSAssociationLogicalName("0.0.40.0.16.255")
        {
            ClientSAP = PublicClient,
            ServerSAP = ManagementLogicalDevice,
        };
        publicAssociation.AuthenticationMechanismName.MechanismId = Authentication.None;
        publicAssociation.XDLMSContextInfo.Conformance = Conformance.Get | Conformance.BlockTransferWithGetOrRead;
        publicAssociation.XDLMSContextInfo.MaxReceivePduSize = MaxPduSize;
        publicAssociation.XDLMSContextInfo.MaxSendPduSize = MaxPduSize;

        List<GXDLMSObject> everything =
        [
            new GXDLMSSapAssignment("0.0.41.0.0.255") { SapAssignmentList = { new(ManagementLogicalDevice, names.LogicalDeviceName) } },
            .. securitySetup is null ? (GXDLMSObject[])[] : [securitySetup, receiveFrameCounter],
            logicalDeviceName,
            new GXDLMSData("0.0.96.1.0.255") { Value = Encoding.ASCII.GetBytes(names.SerialNumber) },
            new GXDLMSData("0.0.96.1.1.255") { Value = Array.Empty<byte>() },
            new GXDLMSData("0.0.96.1.2.255") { Value = Array.Empty<byte>() },
            new GXDLMSData("0.0.96.1.3.255") { Value = Array.Empty<byte>() },
            new GXDLMSData("0.0.96.1.4.255") { Value = Array.Empty<byte>(), Version = objectListDiffers ? 1 : 0 },
            .. objectListDiffers ? (GXDLMSObject[])[] : [new GXDLMSData("0.0.96.1.5.255") { Value = Array.Empty<byte>() }],
            new GXDLMSData("1.0.0.0.0.255") { Value = Encoding.ASCII.GetBytes(names.UtilityDeviceId) },
            new GXDLMSData("1.0.0.8.0.255") { Value = (ushort)900 },
            new GXDLMSData("1.0.0.8.4.255") { Value = (ushort)900 },
            clock,
            .. isGateway ? (GXDLMSObject[])[] : [disconnectControl, activeEnergyImport, activeEnergyExport],
            activePower,
            voltage,
            eventCode,
            .. isGateway ? (GXDLMSObject[])[] : [loadProfile],
            eventLog,
            new GXDLMSTcpUdpSetup("0.0.25.0.0.255"),
            ipv4,
            .. securitySetup is null ? (GXDLMSObject[])[] : [connectivityPush, installationPush],
        ];

        // The active firmware identifier, an octet string like the serial (FID2 has no object for it; the user chose this code). A Goldcard DCU has its own code.
        if (firmwareVersion is not null)
        {
            string code = isGateway && securitySetup is null ? "0.0.96.1.9.255" : "1.0.0.2.0.255";
            everything.Add(new GXDLMSData(code) { Value = Encoding.ASCII.GetBytes(firmwareVersion) });
        }

        Items.Add(management);
        if (securitySetup is not null)
        {
            Items.Add(publicAssociation);
        }

        Items.AddRange(everything);
        management.ObjectList.AddRange(everything);
        management.ObjectList.Add(management);
        publicAssociation.ObjectList.AddRange([logicalDeviceName, receiveFrameCounter, publicAssociation]);

        Initialize();
    }

    /// <summary>What the device calls itself.</summary>
    private sealed record GivenNames(string LogicalDeviceName, string SerialNumber, string UtilityDeviceId);

    /// <summary>What a device that ciphers needs.</summary>
    private sealed record Ciphers(byte[] SystemTitle, MeterSecurity Keys);

    /// <summary>
    /// One server per client SAP: FID2 meters hold parallel associations (§2.2.2), and a Gurux server holds one. The Public
    /// client's association stays open after a counter read, for example.
    /// </summary>
    public static Dictionary<int, SimulatedMeterServer> CreatePerClient(
        MeterIdentity identity, MeterState state, MeterSecurity security, TimeProvider time, string? firmwareVersion, bool objectListDiffers = false, bool demanding = false)
        => new()
        {
            [ManagementClient] = new SimulatedMeterServer(identity, state, security, time, firmwareVersion, objectListDiffers, demanding),
            [PublicClient] = new SimulatedMeterServer(identity, state, security, time, firmwareVersion, objectListDiffers, demanding),
        };

    // The time as the meter's buffers write it: a demanding meter's in its own zone, any other's in UTC.
    private DateTimeOffset OwnTime(DateTimeOffset instant) =>
        instant.ToOffset(demanding ? TimeSpan.FromMinutes(-DemandingDeviation) : TimeSpan.Zero);

    private DateTimeOffset Midnight(DateTimeOffset instant)
    {
        DateTimeOffset own = OwnTime(instant);

        return own - own.TimeOfDay;
    }

    // FID2 load profile: 15-minute intervals, one row per interval of the previous day by the meter's own clock.
    private GXDLMSProfileGeneric BuildLoadProfile()
    {
        var profile = new GXDLMSProfileGeneric("1.0.99.1.0.255")
        {
            CapturePeriod = 900,
            SortMethod = SortMethod.FiFo,
            SortObject = clock,

            // Room for two days, so a capture adds a row to the day already stored.
            ProfileEntries = 192,
        };
        profile.CaptureObjects.Add(new(clock, new GXDLMSCaptureObject(2, 0)));
        profile.CaptureObjects.Add(new(activeEnergyImport, new GXDLMSCaptureObject(2, 0)));
        profile.CaptureObjects.Add(new(activeEnergyExport, new GXDLMSCaptureObject(2, 0)));

        DateTimeOffset midnight = Midnight(state.ClockAt(time.GetUtcNow()));
        DateTimeOffset start = midnight.AddDays(-1);
        for (int i = 0; i < 96; i++)
        {
            DateTimeOffset at = start.AddMinutes(15 * i);
            double hours = (at - midnight).TotalHours;
            uint imported = (uint)Math.Max(0, Math.Floor(state.StartEnergyWh + state.LoadWatts * hours));
            profile.Buffer.Add([new GXDateTime(at), imported, 0U]);
        }

        profile.EntriesInUse = (uint)profile.Buffer.Count;
        return profile;
    }

    // FID2 standard event log: ten events over the last ten hours, each carrying an event code.
    private GXDLMSProfileGeneric BuildEventLog(GXDLMSData eventCode)
    {
        var profile = new GXDLMSProfileGeneric("0.0.99.98.0.255")
        {
            CapturePeriod = 0,
            SortMethod = SortMethod.FiFo,
            SortObject = clock,
            ProfileEntries = 10,
        };
        profile.CaptureObjects.Add(new(clock, new GXDLMSCaptureObject(2, 0)));
        profile.CaptureObjects.Add(new(eventCode, new GXDLMSCaptureObject(2, 0)));

        DateTimeOffset now = OwnTime(state.ClockAt(time.GetUtcNow()));
        for (int i = 0; i < 10; i++)
        {
            profile.Buffer.Add([new GXDateTime(now.AddHours(i - 10)), (ushort)(i + 1)]);
        }

        profile.EntriesInUse = (uint)profile.Buffer.Count;
        return profile;
    }

    /// <summary>
    /// Handles one wrapper frame and returns the reply, or null when there is nothing to send: also for the next block asked
    /// for with another invoke id than the Get's.
    /// </summary>
    public byte[]? Handle(byte[] frame)
    {
        if (blocks.IsForeignNextBlock(frame))
        {
            return null;
        }

        bool ciphered = CipheredFrame.TryReadInvocationCounter(frame, out uint received);

        // A ciphered request must carry a counter above the last one accepted (FID2 §17.4.1); Gurux refuses it
        // otherwise. Gurux advances ExpectedInvocationCounter by one per message rather than to the request's
        // counter, so the meter tracks the received counter itself.
        ExpectedInvocationCounter = state.ReceivedInvocationCounter + 1UL;
        Ciphering.InvocationCounter = state.InvocationCounter;

        byte[]? reply = HandleRequest(frame);

        if (ciphered && received > state.ReceivedInvocationCounter)
        {
            state.ReceivedInvocationCounter = received;
        }

        // Gurux resets its counter to zero when an association is released; the meter's never goes down.
        state.InvocationCounter = Math.Max(state.InvocationCounter, Ciphering.InvocationCounter);
        return reply;
    }

    public byte[][] InstallationPushMessages() => Push(installationPush);

    public byte[][] ConnectivityPushMessages() => Push(connectivityPush);

    private byte[][] Push(GXDLMSPushSetup push)
    {
        Ciphering.InvocationCounter = state.InvocationCounter;
        Ciphering.Security = Security.AuthenticationEncryption;
        byte[][] messages = GeneratePushSetupMessages(DateTime.MinValue, push);
        state.InvocationCounter = Ciphering.InvocationCounter;

        return messages;
    }

    protected override bool IsTarget(int serverAddress, int clientAddress)
    {
        AssignedAssociation = clientAddress switch
        {
            ManagementClient => management,
            PublicClient when password is null => publicAssociation,
            _ => null,
        };

        return serverAddress == ManagementLogicalDevice && AssignedAssociation is not null;
    }

    protected override GXDLMSObject? FindObject(ObjectType objectType, int sn, string ln)
        => objectType == ObjectType.AssociationLogicalName && ln == CurrentAssociation
            ? AssignedAssociation as GXDLMSObject
            : null;

    protected override void PreRead(ValueEventArgs[] args)
    {
        DateTimeOffset now = time.GetUtcNow();

        foreach (ValueEventArgs e in args)
        {
            if (e.Target == disconnectControl && e.Index is 2 or 3)
            {
                e.Value = e.Index == 2 ? state.OutputState : state.ControlState;
                e.Handled = true;
                continue;
            }

            if (e.Target == clock && e.Index == 3)
            {
                e.Value = demanding ? DemandingDeviation : state.ClockTimeZoneMinutes;
                e.Handled = true;
                continue;
            }

            if (e.Index != 2)
            {
                continue;
            }

            if (demanding && e.Target is GXDLMSProfileGeneric profile)
            {
                ReadBuffer(profile, e);
            }
            else if (e.Target == clock)
            {
                e.Value = ClockValue(now);
                e.Handled = true;
            }
            else if (e.Target == activeEnergyImport)
            {
                e.Value = (uint)Math.Floor(state.EnergyWhAt(now));
                e.Handled = true;
            }
            else if (e.Target == receiveFrameCounter)
            {
                e.Value = state.ReceivedInvocationCounter;
                e.Handled = true;
            }
        }
    }

    // A demanding meter's buffer. Gurux selects the rows and encodes them; only the load profile, captured by time, is compressed.
    private void ReadBuffer(GXDLMSProfileGeneric profile, ValueEventArgs e)
    {
        if (e.Selector == ByEntrySelector)
        {
            e.Error = ErrorCode.AccessViolated;
            e.Handled = true;
        }
        else
        {
            TakeLimitsAsLocal(e);
        }

        if (!e.Handled && profile == loadProfile)
        {
            e.Value = CompressedRows.From((byte[])((IGXDLMSBase)profile).GetValue(Settings, e), profile.CapturePeriod);
            e.ByteArray = true;
            e.Handled = true;
        }
    }

    // A range's limits are its second and third parameters, each a date-time that ends in the deviation and the clock status.
    private static void TakeLimitsAsLocal(ValueEventArgs e)
    {
        if (e.Selector != ByRangeSelector)
        {
            return;
        }

        IEnumerable<object> parameters = e.Parameters as List<object> ?? (IEnumerable<object>?)(e.Parameters as object[]) ?? [];
        foreach (byte[] limit in parameters.Skip(1).Take(2).OfType<byte[]>())
        {
            limit[^3] = unchecked((byte)(DemandingDeviation >> 8));
            limit[^2] = unchecked((byte)DemandingDeviation);
        }
    }

    protected override AccessMode GetAttributeAccess(ValueEventArgs arg)
    {
        if (!IsVisible(arg))
        {
            return AccessMode.NoAccess;
        }

        return IsWritable(arg) ? AccessMode.ReadWrite : AccessMode.Read;
    }

    protected override AccessMode3 GetAttributeAccess3(ValueEventArgs arg)
    {
        if (!IsVisible(arg))
        {
            return AccessMode3.NoAccess;
        }

        return IsWritable(arg) ? AccessMode3.Read | AccessMode3.Write : AccessMode3.Read;
    }

    protected override MethodAccessMode GetMethodAccess(ValueEventArgs arg)
        => IsCallable(arg) ? MethodAccessMode.Access : MethodAccessMode.NoAccess;

    protected override MethodAccessMode3 GetMethodAccess3(ValueEventArgs arg)
        => IsCallable(arg) ? MethodAccessMode3.Access : MethodAccessMode3.NoAccess;

    private bool IsClockTime(ValueEventArgs arg) => arg.Target == clock && arg.Index == 2 && AssignedAssociation == management;

    private bool IsClockTimeZone(ValueEventArgs arg) => !demanding && arg.Target == clock && arg.Index == 3 && AssignedAssociation == management;

    // The clock's time and time zone are the attributes the management association may write.
    private bool IsWritable(ValueEventArgs arg) => IsClockTime(arg) || IsClockTimeZone(arg);

    // The management association's own methods, the disconnect control's remote_disconnect and remote_reconnect, and the load
    // profile's capture.
    private bool IsCallable(ValueEventArgs arg)
        => arg.Target is GXDLMSAssociationLogicalName
            || arg.Target == disconnectControl && arg.Index is 1 or 2 && AssignedAssociation == management
            || arg.Target == loadProfile && arg.Index == 2 && AssignedAssociation == management;

    private bool IsVisible(ValueEventArgs arg)
        => AssignedAssociation is GXDLMSAssociationLogicalName association && association.ObjectList.Contains(arg.Target);

    protected override SourceDiagnostic ValidateAuthentication(Authentication authentication, byte[] password)
    {
        bool accepted = this.password is null
            ? authentication is Authentication.None or Authentication.HighGMAC
            : authentication == Authentication.Low && this.password.AsSpan().SequenceEqual(password);

        return accepted ? SourceDiagnostic.None : SourceDiagnostic.AuthenticationFailure;
    }

    protected override void PreWrite(ValueEventArgs[] args)
    {
        foreach (ValueEventArgs e in args)
        {
            if (IsClockTime(e) && TryReadClock(e.Value, out DateTimeOffset utc, out short? deviation))
            {
                if (demanding)
                {
                    // Whatever deviation came with it, the date and time are the meter's own.
                    utc = utc.AddMinutes(DemandingDeviation - (deviation ?? 0));
                    deviation = DemandingDeviation;
                }

                state.ClockOffset = utc - time.GetUtcNow();
                state.ClockDeviationMinutes = deviation;
                e.Handled = true;
            }
            else if (IsClockTimeZone(e) && e.Value is short zone && zone is >= MinDeviation and <= MaxDeviation)
            {
                state.ClockTimeZoneMinutes = zone;
                e.Handled = true;
            }
            else
            {
                e.Error = ErrorCode.ReadWriteDenied;
            }
        }
    }

    protected override void PreAction(ValueEventArgs[] args)
    {
        foreach (ValueEventArgs e in args)
        {
            if (e.Target == loadProfile && e.Index == 2 && AssignedAssociation == management)
            {
                Capture();
                e.Handled = true;
                continue;
            }

            if (e.Target != disconnectControl)
            {
                continue;
            }

            if (e.Index is not (1 or 2) || AssignedAssociation != management)
            {
                e.Error = ErrorCode.ReadWriteDenied;
                continue;
            }

            Switch(connect: e.Index == 2);
            e.Handled = true;
        }
    }

    // In control mode 1 a remote reconnect only makes a disconnected meter ready: a person at the meter would have to push its button.
    private void Switch(bool connect)
    {
        if (connect && demanding && !state.OutputState)
        {
            state.ControlState = 2;
            return;
        }

        state.OutputState = connect;
        state.ControlState = connect ? (byte)1 : (byte)0;
    }

    // The load profile's capture method: one row now, the way the interval rows are built, dropping the oldest when it is full.
    private void Capture()
    {
        DateTimeOffset now = time.GetUtcNow();
        uint imported = (uint)Math.Max(0, Math.Floor(state.EnergyWhAt(now)));
        loadProfile.Buffer.Add([new GXDateTime(OwnTime(state.ClockAt(now))), imported, 0U]);
        while (loadProfile.Buffer.Count > loadProfile.ProfileEntries)
        {
            loadProfile.Buffer.RemoveAt(0);
        }

        loadProfile.EntriesInUse = (uint)loadProfile.Buffer.Count;
    }

    /// <summary>The clock as the meter reports it: its own UTC time shown in the zone of the last deviation set.</summary>
    private GXDateTime ClockValue(DateTimeOffset now)
    {
        DateTime utc = state.ClockAt(now).UtcDateTime;
        short? deviation = demanding ? DemandingDeviation : state.ClockDeviationMinutes;
        DateTime local = utc.AddMinutes(-(deviation ?? 0));
        byte[] bytes = new byte[12];
        bytes[0] = (byte)(local.Year >> 8);
        bytes[1] = (byte)local.Year;
        bytes[2] = (byte)local.Month;
        bytes[3] = (byte)local.Day;
        bytes[4] = local.DayOfWeek == DayOfWeek.Sunday ? (byte)7 : (byte)local.DayOfWeek;
        bytes[5] = (byte)local.Hour;
        bytes[6] = (byte)local.Minute;
        bytes[7] = (byte)local.Second;
        bytes[8] = 0;
        short wire = deviation ?? short.MinValue;
        bytes[9] = (byte)(wire >> 8);
        bytes[10] = (byte)wire;
        bytes[11] = 0;

        return (GXDateTime)GXDLMSClient.ChangeType(bytes, DataType.DateTime);
    }

    private static bool TryReadClock(object? value, out DateTimeOffset utc, out short? deviation)
    {
        utc = default;
        deviation = null;
        if (value is GXDateTime written)
        {
            double minutes = -written.Value.Offset.TotalMinutes;
            if (minutes is < MinDeviation or > MaxDeviation)
            {
                return false;
            }

            utc = written.Value.ToUniversalTime();
            deviation = (short)minutes;
            return true;
        }

        if (value is not byte[] { Length: 12 } bytes)
        {
            return false;
        }

        int year = (bytes[0] << 8) | bytes[1];
        bool valid = year is >= 1 and <= 9999 && bytes[2] is >= 1 and <= 12
            && bytes[3] >= 1 && bytes[3] <= DateTime.DaysInMonth(year, bytes[2])
            && bytes[5] <= 23 && bytes[6] <= 59 && bytes[7] <= 59;
        short wire = (short)((bytes[9] << 8) | bytes[10]);
        if (!valid || wire != short.MinValue && wire is < MinDeviation or > MaxDeviation)
        {
            return false;
        }

        deviation = wire == short.MinValue ? null : wire;
        var local = new DateTime(year, bytes[2], bytes[3], bytes[5], bytes[6], bytes[7], DateTimeKind.Utc);
        try
        {
            utc = new DateTimeOffset(local.AddMinutes(deviation ?? 0), TimeSpan.Zero);
        }
        catch (ArgumentOutOfRangeException)
        {
            // The deviation pushes the UTC time past year 1 or 9999.
            return false;
        }

        return true;
    }

    protected override void Connected(GXDLMSConnectionEventArgs connectionInfo) { }

    protected override void InvalidConnection(GXDLMSConnectionEventArgs connectionInfo) { }

    protected override void Disconnected(GXDLMSConnectionEventArgs connectionInfo) { }

    protected override void PostRead(ValueEventArgs[] args) { }

    protected override void PostWrite(ValueEventArgs[] args) { }

    protected override void PostAction(ValueEventArgs[] args) { }

    protected override void Execute(List<KeyValuePair<GXDLMSObject, int>> actions) { }

#pragma warning disable S1133 // Gurux declares these abstract and obsolete; an override has to exist
    [Obsolete("Gurux keeps it abstract; PreRead replaces it.")]
    public override void PreGet(ValueEventArgs[] args) { }

    [Obsolete("Gurux keeps it abstract; PostRead replaces it.")]
    public override void PostGet(ValueEventArgs[] args) { }
#pragma warning restore S1133
}
