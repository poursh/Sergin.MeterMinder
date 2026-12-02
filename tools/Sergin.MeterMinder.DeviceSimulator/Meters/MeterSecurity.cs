namespace Sergin.MeterMinder.DeviceSimulator.Meters;

/// <summary>The global keys a meter uses (FID2 §17.6). Always supplied from configuration, never from code.</summary>
public sealed record MeterSecurity(byte[] AuthenticationKey, byte[] EncryptionKey, byte[] MasterKey);
