using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

[assembly: ComVisible(false)]

// The composition root registers the internal services its handlers share (DeviceProfileReassessor).
[assembly: InternalsVisibleTo("Sergin.MeterMinder.DeviceCommunication")]
[assembly: InternalsVisibleTo("Sergin.MeterMinder.IntegrationTests.All")]
