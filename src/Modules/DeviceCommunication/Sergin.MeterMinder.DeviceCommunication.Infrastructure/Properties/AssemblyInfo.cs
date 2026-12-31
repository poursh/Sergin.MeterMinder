using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

[assembly: ComVisible(false)]

[assembly: InternalsVisibleTo("Sergin.MeterMinder.DeviceCommunication")]

// The listener's parts, driven on loopback with an in-memory directory, and the EF directory against Postgres.
[assembly: InternalsVisibleTo("Sergin.MeterMinder.DeviceCommunication.IntegrationTests")]
[assembly: InternalsVisibleTo("Sergin.MeterMinder.IntegrationTests.All")]
