using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

[assembly: ComVisible(false)]

[assembly: InternalsVisibleTo("Sergin.MeterMinder.Connector")]

// A migration's backfill, run on rows a test wrote.
[assembly: InternalsVisibleTo("Sergin.MeterMinder.IntegrationTests.All")]
[assembly: InternalsVisibleTo("Sergin.MeterMinder.Connector.IntegrationTests")]
