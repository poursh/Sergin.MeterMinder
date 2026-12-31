using System.Net;
using Microsoft.Extensions.Hosting;
using Sergin.Dlms.Server;
using Sergin.Dlms.Server.Hosting.DlmsService.DependencyInjection;
using Sergin.Dlms.Server.Interfaces;

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Dlms;

/// <summary>
/// Adds listeners beside the one meters dial into. An integration extends it with a method of its own, which binds the listener's
/// options through <see cref="Host"/> and calls <see cref="AddListener{TIdentifier}"/>; the host's Program.cs picks which to call.
/// </summary>
public sealed class ConnectorListenerBuilder
{
    private readonly List<Action<SerginDlmsServiceBuilder>> listeners = [];

    internal ConnectorListenerBuilder(IHostApplicationBuilder host, int receiveTimeoutMilliseconds)
    {
        Host = host;
        ReceiveTimeoutMilliseconds = receiveTimeoutMilliseconds;
    }

    public IHostApplicationBuilder Host { get; }

    /// <summary>The wait for a device's reply that every listener shares: <see cref="ConnectorListenerOptions.ReceiveTimeoutSeconds"/>.</summary>
    public int ReceiveTimeoutMilliseconds { get; }

    /// <summary>The address to listen on. One that is no address becomes loopback, and never listens: the options' validation stops start.</summary>
    public static IPAddress AddressOf(string configured) => IPAddress.TryParse(configured, out IPAddress? address) ? address : IPAddress.Loopback;

    /// <summary>Adds a listener whose connections <typeparamref name="TIdentifier"/> identifies.</summary>
    public ConnectorListenerBuilder AddListener<TIdentifier>(SerginDlmsServerConfiguration configuration)
        where TIdentifier : class, IDeviceIdentifierProvider
    {
        ArgumentNullException.ThrowIfNull(configuration);

        listeners.Add(servers => servers.AddServer<TIdentifier>(configuration));
        return this;
    }

    internal void AddTo(SerginDlmsServiceBuilder servers) => listeners.ForEach(add => add(servers));
}
