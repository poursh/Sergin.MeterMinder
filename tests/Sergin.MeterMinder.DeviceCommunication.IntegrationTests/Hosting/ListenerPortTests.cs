using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.CosemRequests;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.Dlms;
using Sergin.MeterMinder.DeviceCommunication.Integrations.Goldcard;
using Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Support;
using Sergin.MeterMinder.Hosts.DeviceCommunication.Connector;

namespace Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Hosting;

/// <summary>A Connector that cannot listen on one of its ports logs why and stops, rather than running on with a listener missing.</summary>
public sealed class ListenerPortTests
{
    [Theory]
    [InlineData(true, false)] // the FID2 port is taken
    [InlineData(true, true)] // the Goldcard port is taken
    [InlineData(false, false)]
    public async Task Taken_port_stops_the_host_with_the_error_in_the_log(bool goldcard, bool goldcardPortTaken)
    {
        using var busy = new TcpListener(IPAddress.Loopback, 0);
        busy.Start();
        int taken = PortOf(busy);
        int free = FreePort();
        using var log = new ErrorLog();
        using IHost host = Build(goldcard, port: goldcardPortTaken ? free : taken, goldcardPort: goldcardPortTaken ? taken : free, log);
        CancellationToken stopping = host.Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStopping;

        try
        {
            await host.StartAsync();
        }
        catch (OperationCanceledException)
        {
            // The listener failed before the start was over.
        }

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Task.Delay(TimeSpan.FromSeconds(10), stopping));
        Assert.Contains(log.Errors, error => error is SocketException { SocketErrorCode: SocketError.AddressAlreadyInUse });
        await host.StopAsync();
    }

    [Theory]
    [InlineData(false)] // the FID2 port is taken
    [InlineData(true)] // the Goldcard port is taken
    public async Task Taken_port_ends_the_process_with_a_failure_code(bool goldcardPortTaken)
    {
        using var busy = new TcpListener(IPAddress.Loopback, 0);
        busy.Start();
        int taken = PortOf(busy);
        int free = FreePort();
        using var log = new ErrorLog();
        using IHost host = Build(goldcard: true, port: goldcardPortTaken ? free : taken, goldcardPort: goldcardPortTaken ? taken : free, log);

        int exitCode = await host.RunForExitCodeAsync().WaitAsync(TimeSpan.FromSeconds(30));

        Assert.Equal(1, exitCode);
    }

    [Fact]
    public async Task Normal_stop_ends_the_process_with_zero()
    {
        using var log = new ErrorLog();
        using IHost host = Build(goldcard: true, port: FreePort(), goldcardPort: FreePort(), log);
        IHostApplicationLifetime lifetime = host.Services.GetRequiredService<IHostApplicationLifetime>();
        using CancellationTokenRegistration stop = lifetime.ApplicationStarted.Register(lifetime.StopApplication);

        int exitCode = await host.RunForExitCodeAsync().WaitAsync(TimeSpan.FromSeconds(30));

        Assert.Equal(0, exitCode);
        Assert.Empty(log.Errors);
    }

    private static IHost Build(bool goldcard, int port, int goldcardPort, ErrorLog log)
    {
        HostApplicationBuilder builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { DisableDefaults = true });
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Sergin:Connector:Port"] = port.ToString(CultureInfo.InvariantCulture),
            ["Sergin:Connector:Goldcard:Enabled"] = goldcard.ToString(),
            ["Sergin:Connector:Goldcard:Port"] = goldcardPort.ToString(CultureInfo.InvariantCulture),
        });
        builder.Logging.AddProvider(log);
        var directory = new InMemoryDeviceDirectory();
        builder.Services.AddSingleton<IDeviceDirectory>(directory);
        builder.Services.AddSingleton<ICosemRequestQueue>(_ => new InMemoryCosemRequestQueue(directory));
        builder.Services.AddSingleton<IObjectListStore>(new InMemoryObjectListStore());
        builder.Services.AddSingleton<IDevicePresenceStore>(new InMemoryDevicePresenceStore());
        builder.Services.AddTestCosemSecrets();
        builder.AddConnectorListener(listeners => listeners.AddGoldcard());
        return builder.Build();
    }

    private static int PortOf(TcpListener listener) => ((IPEndPoint)listener.LocalEndpoint).Port;

    private static int FreePort()
    {
        using var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        return PortOf(probe);
    }

    private sealed class ErrorLog : ILoggerProvider, ILogger
    {
        public ConcurrentQueue<Exception> Errors { get; } = new();

        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Error;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel) && exception is not null)
            {
                Errors.Enqueue(exception);
            }
        }

        public void Dispose()
        {
            // Nothing to release.
        }
    }
}
