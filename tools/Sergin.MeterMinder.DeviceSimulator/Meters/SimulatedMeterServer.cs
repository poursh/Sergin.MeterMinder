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
/// Not thread-safe: its meter drives it from one loop.
/// </summary>
internal sealed class SimulatedMeterServer : GXDLMSSecureServer
{
    public const int ManagementClient = 1;
    public const int PublicClient = 16;
    private const int PreEstablishedClient = 102;
    private const int ManagementLogicalDevice = 1;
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
    private readonly GXDLMSAssociationLogicalName management;
    private readonly GXDLMSAssociationLogicalName publicAssociation;
    private readonly GXDLMSClock clock = new("0.0.1.0.0.255");
    private readonly GXDLMSRegister activeEnergyImport = new("1.0.1.8.0.255");
    private readonly GXDLMSData receiveFrameCounter = new("0.0.43.1.0.255");
    private readonly GXDLMSPushSetup connectivityPush = new("0.0.25.9.0.255");
    private readonly GXDLMSPushSetup installationPush = new("0.7.25.9.0.255");

    public SimulatedMeterServer(MeterIdentity identity, MeterState state, MeterSecurity security, TimeProvider time)
        : base(true, InterfaceType.WRAPPER)
    {
        this.state = state;
        this.time = time;

        Ciphering.SystemTitle = identity.SystemTitle;
        Ciphering.BlockCipherKey = security.EncryptionKey;
        Ciphering.AuthenticationKey = security.AuthenticationKey;
        Ciphering.Security = Security.AuthenticationEncryption;
        Kek = security.MasterKey;
        PushClientAddress = PreEstablishedClient;
        Conformance = Services;
        MaxReceivePDUSize = MaxPduSize;

        var logicalDeviceName = new GXDLMSData("0.0.42.0.0.255") { Value = Encoding.ASCII.GetBytes(identity.LogicalDeviceName) };
        var ipv4 = new GXDLMSIp4Setup("0.0.25.1.0.255");
        var securitySetup = new GXDLMSSecuritySetup("0.0.43.0.0.255")
        {
            SecurityPolicy = SecurityPolicy.AuthenticatedRequest | SecurityPolicy.EncryptedRequest | SecurityPolicy.AuthenticatedResponse | SecurityPolicy.EncryptedResponse,
            SecuritySuite = SecuritySuite.Suite0,
            ServerSystemTitle = identity.SystemTitle,
            Guek = security.EncryptionKey,
            Gbek = security.EncryptionKey,
            Gak = security.AuthenticationKey,
        };

        activeEnergyImport.Scaler = 1;
        activeEnergyImport.Unit = Unit.ActiveEnergy;
        receiveFrameCounter.Value = state.ReceivedInvocationCounter;

        installationPush.PushObjectList.Add(new(logicalDeviceName, new GXDLMSCaptureObject(2, 0)));
        connectivityPush.PushObjectList.Add(new(logicalDeviceName, new GXDLMSCaptureObject(2, 0)));
        connectivityPush.PushObjectList.Add(new(ipv4, new GXDLMSCaptureObject(3, 0)));

        management = new GXDLMSAssociationLogicalName(CurrentAssociation)
        {
            ClientSAP = ManagementClient,
            ServerSAP = ManagementLogicalDevice,
            SecuritySetupReference = securitySetup.LogicalName,
        };
        management.AuthenticationMechanismName.MechanismId = Authentication.HighGMAC;
        management.XDLMSContextInfo.Conformance = Services;
        management.XDLMSContextInfo.MaxReceivePduSize = MaxPduSize;
        management.XDLMSContextInfo.MaxSendPduSize = MaxPduSize;
        management.ApplicationContextName.ContextId = ApplicationContextName.LogicalNameWithCiphering;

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

        GXDLMSObject[] everything =
        [
            new GXDLMSSapAssignment("0.0.41.0.0.255") { SapAssignmentList = { new(ManagementLogicalDevice, identity.LogicalDeviceName) } },
            securitySetup,
            receiveFrameCounter,
            logicalDeviceName,
            new GXDLMSData("0.0.96.1.0.255") { Value = Encoding.ASCII.GetBytes(identity.SerialNumber) },
            new GXDLMSData("0.0.96.1.1.255") { Value = Array.Empty<byte>() },
            new GXDLMSData("0.0.96.1.2.255") { Value = Array.Empty<byte>() },
            new GXDLMSData("0.0.96.1.3.255") { Value = Array.Empty<byte>() },
            new GXDLMSData("0.0.96.1.4.255") { Value = Array.Empty<byte>() },
            new GXDLMSData("0.0.96.1.5.255") { Value = Array.Empty<byte>() },
            new GXDLMSData("1.0.0.0.0.255") { Value = Encoding.ASCII.GetBytes(identity.UtilityDeviceId) },
            clock,
            activeEnergyImport,
            new GXDLMSTcpUdpSetup("0.0.25.0.0.255"),
            ipv4,
            connectivityPush,
            installationPush,
        ];

        Items.Add(management);
        Items.Add(publicAssociation);
        Items.AddRange(everything);
        management.ObjectList.AddRange(everything);
        management.ObjectList.Add(management);
        publicAssociation.ObjectList.AddRange([logicalDeviceName, receiveFrameCounter, publicAssociation]);

        Initialize();
    }

    /// <summary>Handles one wrapper frame and returns the reply, or null when there is nothing to send.</summary>
    public byte[]? Handle(byte[] frame)
    {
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
            PublicClient => publicAssociation,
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
            if (e.Index != 2)
            {
                continue;
            }

            if (e.Target == clock)
            {
                e.Value = new GXDateTime(new DateTimeOffset(state.ClockAt(now).UtcDateTime, TimeSpan.Zero));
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

    protected override AccessMode GetAttributeAccess(ValueEventArgs arg)
        => IsVisible(arg) ? AccessMode.Read : AccessMode.NoAccess;

    protected override AccessMode3 GetAttributeAccess3(ValueEventArgs arg)
        => IsVisible(arg) ? AccessMode3.Read : AccessMode3.NoAccess;

    protected override MethodAccessMode GetMethodAccess(ValueEventArgs arg)
        => arg.Target is GXDLMSAssociationLogicalName ? MethodAccessMode.Access : MethodAccessMode.NoAccess;

    protected override MethodAccessMode3 GetMethodAccess3(ValueEventArgs arg)
        => arg.Target is GXDLMSAssociationLogicalName ? MethodAccessMode3.Access : MethodAccessMode3.NoAccess;

    private bool IsVisible(ValueEventArgs arg)
        => AssignedAssociation is GXDLMSAssociationLogicalName association && association.ObjectList.Contains(arg.Target);

    protected override SourceDiagnostic ValidateAuthentication(Authentication authentication, byte[] password)
    {
        return authentication is Authentication.None or Authentication.HighGMAC
            ? SourceDiagnostic.None
            : SourceDiagnostic.AuthenticationFailure;
    }

    protected override void PreWrite(ValueEventArgs[] args)
    {
        foreach (ValueEventArgs e in args)
        {
            e.Error = ErrorCode.ReadWriteDenied;
        }
    }

    protected override void Connected(GXDLMSConnectionEventArgs connectionInfo) { }

    protected override void InvalidConnection(GXDLMSConnectionEventArgs connectionInfo) { }

    protected override void Disconnected(GXDLMSConnectionEventArgs connectionInfo) { }

    protected override void PreAction(ValueEventArgs[] args) { }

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
