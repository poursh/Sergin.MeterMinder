using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

[assembly: ComVisible(false)]

[assembly: InternalsVisibleTo("Sergin.MeterMinder.DeviceCommunication")]

// A migration's backfill, run on rows a test wrote.
[assembly: InternalsVisibleTo("Sergin.MeterMinder.IntegrationTests.All")]
[assembly: InternalsVisibleTo("Sergin.MeterMinder.DeviceCommunication.IntegrationTests")]
