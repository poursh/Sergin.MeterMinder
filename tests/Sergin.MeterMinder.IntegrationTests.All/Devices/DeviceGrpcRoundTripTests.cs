using System.Net;
using ErrorOr;
using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Sergin.MeterMinder.DeviceManagement.Application;
using Sergin.MeterMinder.DeviceManagement.Application.Configurations;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Commands.GetOne;
using Sergin.MeterMinder.DeviceManagement.Application.Devices.Commands.GetOne;
using Sergin.MeterMinder.DeviceManagement.Domain.Devices;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers.DeviceModels;
using Sergin.MeterMinder.DeviceManagement.Presentation.Grpc.Client.Devices;
using Sergin.MeterMinder.DeviceManagement.Presentation.Grpc.Contracts;
using Sergin.MeterMinder.DeviceManagement.Presentation.Grpc.Server.Devices;
using Sergin.SharedKernel.Application.Commands.Configuration;
using Sergin.SharedKernel.Application.Concurrency;
using Sergin.SharedKernel.Application.Securities.Authorization;
using Sergin.SharedKernel.Application.Securities.Users;
using Sergin.SharedKernel.Domain;
using Sergin.SharedKernel.Domain.Securities;
using Sergin.SharedKernel.Domain.Users;
using Sergin.SharedKernel.Presentation.Grpc.Dispatching;
using Grpc.Net.Client;
using Grpc.Core.Interceptors;
using Sergin.SharedKernel.Presentation.Grpc.Authorization;
using Sergin.SharedKernel.Presentation.Grpc.Concurrency;
using Sergin.MeterMinder.DeviceManagement.Application.Configurations.Devices;

namespace Sergin.MeterMinder.IntegrationTests.All.Devices;

/// <summary>
/// Real Kestrel server on a loopback port, real HTTP/2 gRPC call, real DeviceGrpcService ->
/// ISender.Send -> the actual GetDeviceByIdQueryCommandHandler — just with an in-memory
/// IGetDeviceQueryRepository instead of Postgres, so it needs no Testcontainers. Proves Local and
/// Remote agree, byte for byte, for the same input. Both sides are a plain ISender: "Local" is the
/// server app's own bespoke MediatR registration (InitializeAsync, below); "Remote" is
/// BuildRemoteProvider's bespoke registration, whose GetDeviceByIdQueryCommand handler is
/// RemoteForwardingHandler&lt;GetDeviceByIdQueryCommand, DeviceQueryResponse&gt; wrapping
/// GetDeviceByIdGrpcInvoker's real gRPC call into the Kestrel server started here. There is no
/// dispatcher and no Local/Remote routing decision left anywhere in this file — MediatR dispatches
/// by request type on both sides, exactly as it does in production.
/// </summary>
public sealed class DeviceGrpcRoundTripTests : IAsyncLifetime
{
    private static readonly Permission DevicesReadPermission = DevicePermissions.Read.Permission;

    private WebApplication server = null!;
    private GrpcChannel channel = null!;
    private StubDeviceQueryRepository repository = null!;
    private readonly SeenExpected seenExpected = new();

    public async Task InitializeAsync()
    {
        WebApplicationBuilder builder = WebApplication.CreateBuilder();

        // ListenLocalhost(0, ...) throws ("Dynamic port binding is not supported when binding to
        // localhost") on this Kestrel version, because localhost resolves to both the IPv4 and IPv6
        // loopback addresses and a single OS-assigned port can't be shared across both. Listen(Loopback,
        // 0, ...) binds explicitly to 127.0.0.1 with an OS-assigned port instead -- exactly the
        // http://127.0.0.1:0 loopback address this test's design calls for.
        builder.WebHost.ConfigureKestrel(options =>
            options.Listen(IPAddress.Loopback, 0, listenOptions => listenOptions.Protocols = HttpProtocols.Http2));

        repository = new StubDeviceQueryRepository();

        builder.Services.AddGrpc(options =>
        {
            options.Interceptors.Add<ConcurrencyServerInterceptor>();
            options.Interceptors.Add<AuthorizationScopeServerInterceptor>();
        });
        builder.Services.AddSingleton<IGetDeviceQueryRepository>(repository);
        builder.Services.AddSingleton<IUserContextFactory>(new StubUserContextFactory());
        builder.Services.AddScoped(p => p.GetRequiredService<IUserContextFactory>().CreateUserContext());
        builder.Services.AddScoped<ConcurrencyContext>();
        builder.Services.AddScoped<IAuthorizationScopeContext, AuthorizationScopeContext>();
        builder.Services.AddSingleton(seenExpected);

        // Deliberately no PermissionCheckPipelineBehavior/ValidationPipelineBehavior registered on this
        // "Local" comparison side, even though Task 5's InternalsVisibleTo grant would now let this test
        // project reference them directly (see BuildRemoteProvider, below, which does). This side exists
        // purely to prove Local and Remote agree on the handler's own output for the same input; it never
        // enforced permissions before the redesign and doesn't need to now. The forbidden-path test below
        // is exercised entirely by BuildRemoteProvider's own real PermissionCheckPipelineBehavior — this
        // server-side registration plays no part in it.
        builder.Services.AddMediatR(o =>
        {
            o.RegisterServicesFromAssembly(DeviceManagementApplicationAssemblyReference.Assembly);
            o.AddOpenBehavior(typeof(CaptureExpectedBehavior<,>));
        });

        server = builder.Build();
        server.MapGrpcService<DeviceGrpcService>();
        await server.StartAsync();

        AppContext.SetSwitch("System.Net.Http.SocketsHttpHandler.Http2UnencryptedSupport", true);
        channel = GrpcChannel.ForAddress(server.Urls.First());
    }

    public async Task DisposeAsync()
    {
        channel.Dispose();
        await server.StopAsync();
        await server.DisposeAsync();
    }

    [Fact]
    public async Task RemoteDispatch_ForExistingDevice_ReturnsSameResultAsLocalHandler()
    {
        // GetDeviceByIdQueryCommandHandler wraps request.Id directly into a DeviceIntenralId for the
        // repository lookup, and the real DeviceQueryRepository.GetDeviceById selects the row's own id
        // column straight into DeviceQueryResponse.Id. For this feature, unlike the write side (where
        // Device.DeviceId is a separate business-facing string, distinct from the DeviceIntenralId
        // primary key), the GetOne read path carries only one Guid identity end to end: the command's
        // Id, the DeviceIntenralId used to look the row up, and the response's Id are the same value.
        // Seeding the stub with an unrelated internal id here would make every lookup miss.
        var deviceGuid = Guid.CreateVersion7();
        DeviceIntenralId internalId = new(deviceGuid);
        DeviceQueryResponse expected = new(deviceGuid, "DEV-42", Guid.CreateVersion7(), "XYZ-200", Guid.CreateVersion7(), "ACME");
        repository.Add(internalId, expected, RowVersion.Create());

        GetDeviceByIdQueryCommand command = new(new DeviceIntenralId(deviceGuid));

        ISender remoteSender = BuildRemoteProvider([DevicesReadPermission]).GetRequiredService<ISender>();
        ErrorOr<DeviceQueryResponse> remoteResult = await remoteSender.Send(command);

        // "Local" comparison goes through the server app's own bespoke MediatR setup wired in
        // InitializeAsync: ISender -> GetDeviceByIdQueryCommandHandler, with no pipeline behaviors
        // registered (see the comment there) — not a hand-constructed handler, since
        // GetDeviceByIdQueryCommandHandler is internal to the Application project.
        ISender localSender = server.Services.GetRequiredService<ISender>();
        ErrorOr<DeviceQueryResponse> localResult = await localSender.Send(command);

        Assert.False(remoteResult.IsError, remoteResult.IsError ? remoteResult.FirstError.Description : string.Empty);
        Assert.False(localResult.IsError, localResult.IsError ? localResult.FirstError.Description : string.Empty);
        Assert.Equal(localResult.Value, remoteResult.Value);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Grpc_round_trip_carries_expected_firmware(bool expects)
    {
        var deviceGuid = Guid.CreateVersion7();
        var firmwareGuid = Guid.CreateVersion7();
        DeviceQueryResponse expected = expects
            ? new(deviceGuid, "DEV-9", Guid.CreateVersion7(), "XYZ-9", Guid.CreateVersion7(), "ACME", firmwareGuid, "2.1.0", new DateOnly(2026, 4, 2))
            : new(deviceGuid, "DEV-9", Guid.CreateVersion7(), "XYZ-9", Guid.CreateVersion7(), "ACME");
        repository.Add(new DeviceIntenralId(deviceGuid), expected, RowVersion.Create());

        ISender remoteSender = BuildRemoteProvider([DevicesReadPermission]).GetRequiredService<ISender>();
        ErrorOr<DeviceQueryResponse> remote = await remoteSender.Send(new GetDeviceByIdQueryCommand(new DeviceIntenralId(deviceGuid)));

        Assert.False(remote.IsError, remote.IsError ? remote.FirstError.Description : string.Empty);
        Assert.Equal(expected, remote.Value);
        Assert.Equal(expects, remote.Value.ExpectedFirmwareId is not null);
    }

    [Theory]
    [InlineData(FirmwareState.NotReported, false)]
    [InlineData(FirmwareState.Differs, true)]
    [InlineData(FirmwareState.NoVersionsDefined, true)]
    public async Task Grpc_round_trip_carries_reported_firmware_and_state(FirmwareState state, bool reported)
    {
        var deviceGuid = Guid.CreateVersion7();
        var readAt = new DateTime(2026, 12, 20, 10, 30, 15, DateTimeKind.Utc);
        DeviceQueryResponse expected = new(
            deviceGuid, "DEV-10", Guid.CreateVersion7(), "XYZ-10", Guid.CreateVersion7(), "ACME",
            ReportedFirmware: reported ? "2.1.0" : null, ReportedFirmwareAtUtc: reported ? readAt : null, FirmwareState: state);
        repository.Add(new DeviceIntenralId(deviceGuid), expected, RowVersion.Create());

        ISender remoteSender = BuildRemoteProvider([DevicesReadPermission]).GetRequiredService<ISender>();
        ErrorOr<DeviceQueryResponse> remote = await remoteSender.Send(new GetDeviceByIdQueryCommand(new DeviceIntenralId(deviceGuid)));

        Assert.False(remote.IsError, remote.IsError ? remote.FirstError.Description : string.Empty);
        Assert.Equal(expected, remote.Value);
        Assert.Equal(state, remote.Value.FirmwareState);
        Assert.Equal(reported, remote.Value.ReportedFirmwareAtUtc is not null);
    }

    [Theory]
    [InlineData(DeviceKind.Meter)]
    [InlineData(DeviceKind.Gateway)]
    public async Task Grpc_round_trip_carries_the_device_kind(DeviceKind kind)
    {
        var deviceGuid = Guid.CreateVersion7();
        DeviceQueryResponse expected = new(
            deviceGuid, "DEV-11", Guid.CreateVersion7(), "XYZ-11", Guid.CreateVersion7(), "ACME", Kind: kind);
        repository.Add(new DeviceIntenralId(deviceGuid), expected, RowVersion.Create());

        ISender remoteSender = BuildRemoteProvider([DevicesReadPermission]).GetRequiredService<ISender>();
        ErrorOr<DeviceQueryResponse> remote = await remoteSender.Send(new GetDeviceByIdQueryCommand(new DeviceIntenralId(deviceGuid)));

        Assert.False(remote.IsError, remote.IsError ? remote.FirstError.Description : string.Empty);
        Assert.Equal(expected, remote.Value);
        Assert.Equal(kind, remote.Value.Kind);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task Grpc_round_trip_carries_the_gateway(bool registered, bool named)
    {
        var deviceGuid = Guid.CreateVersion7();
        DeviceQueryResponse expected = new(
            deviceGuid, "DEV-12", Guid.CreateVersion7(), "XYZ-12", Guid.CreateVersion7(), "ACME",
            GatewayId: registered ? Guid.CreateVersion7() : null, GatewayDeviceId: named ? "DCU-1" : null);
        repository.Add(new DeviceIntenralId(deviceGuid), expected, RowVersion.Create());

        ISender remoteSender = BuildRemoteProvider([DevicesReadPermission]).GetRequiredService<ISender>();
        ErrorOr<DeviceQueryResponse> remote = await remoteSender.Send(new GetDeviceByIdQueryCommand(new DeviceIntenralId(deviceGuid)));

        Assert.False(remote.IsError, remote.IsError ? remote.FirstError.Description : string.Empty);
        Assert.Equal(expected, remote.Value);
    }

    [Fact]
    public async Task RemoteDispatch_ForMissingDevice_ReturnsNotFound()
    {
        ISender sender = BuildRemoteProvider([DevicesReadPermission]).GetRequiredService<ISender>();

        ErrorOr<DeviceQueryResponse> result = await sender.Send(new GetDeviceByIdQueryCommand(new DeviceIntenralId(Guid.NewGuid())));

        Assert.True(result.IsError);
        Assert.Equal(ErrorType.NotFound, result.FirstError.Type);
    }

    [Fact]
    public async Task RemoteDispatch_WithoutRequiredPermission_ReturnsForbidden()
    {
        // Deliberately queries for a device the shared `repository` field was never given — if the real
        // PermissionCheckPipelineBehavior (registered below in BuildRemoteProvider, reachable only via
        // Task 5's InternalsVisibleTo grant into the SharedKernel Application assembly) ever stopped
        // running ahead of RemoteForwardingHandler's gRPC call, this would fail as NotFound (from a real
        // round trip that reached the server) instead of Forbidden, not silently pass either way.
        ISender sender = BuildRemoteProvider([]).GetRequiredService<ISender>();

        ErrorOr<DeviceQueryResponse> result =
            await sender.Send(new GetDeviceByIdQueryCommand(new DeviceIntenralId(Guid.NewGuid())));

        Assert.True(result.IsError);
        Assert.Equal(ErrorType.Forbidden, result.FirstError.Type);
    }

    [Fact]
    public async Task RemoteDispatch_CarriesTheVersion_BothWays()
    {
        var deviceGuid = Guid.CreateVersion7();
        var stored = RowVersion.Create();
        repository.Add(new DeviceIntenralId(deviceGuid), new DeviceQueryResponse(deviceGuid, "DEV-7", Guid.CreateVersion7(), "XYZ-7", Guid.CreateVersion7(), "ACME"), stored);
        var sent = RowVersion.Create();

        using ServiceProvider provider = BuildRemoteProvider([DevicesReadPermission]);
        using IServiceScope scope = provider.CreateScope();
        ConcurrencyContext concurrency = scope.ServiceProvider.GetRequiredService<ConcurrencyContext>();
        concurrency.Expected = sent;

        ErrorOr<DeviceQueryResponse> result = await scope.ServiceProvider.GetRequiredService<ISender>()
            .Send(new GetDeviceByIdQueryCommand(new DeviceIntenralId(deviceGuid)));

        Assert.False(result.IsError, result.IsError ? result.FirstError.Description : string.Empty);
        Assert.Equal(sent, seenExpected.Value);
        Assert.Equal(stored, concurrency.Current);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RemoteDispatch_CarriesTheCurrentScope(bool setScope)
    {
        var deviceGuid = Guid.CreateVersion7();
        repository.Add(new DeviceIntenralId(deviceGuid), new DeviceQueryResponse(deviceGuid, "DEV-8", Guid.CreateVersion7(), "XYZ-8", Guid.CreateVersion7(), "ACME"), RowVersion.Create());
        var picked = Guid.CreateVersion7();

        using ServiceProvider provider = BuildRemoteProvider([DevicesReadPermission]);
        using IServiceScope scope = provider.CreateScope();

        if (setScope)
        {
            scope.ServiceProvider.GetRequiredService<IAuthorizationScopeContext>().Set(picked);
        }

        ErrorOr<DeviceQueryResponse> result = await scope.ServiceProvider.GetRequiredService<ISender>()
            .Send(new GetDeviceByIdQueryCommand(new DeviceIntenralId(deviceGuid)));

        Assert.False(result.IsError, result.IsError ? result.FirstError.Description : string.Empty);
        Assert.Equal(setScope ? picked : AuthorizationScope.RootId, seenExpected.Scope);
    }

    private ServiceProvider BuildRemoteProvider(Permission[] granted)
    {
        ServiceCollection services = new();

        services.AddSingleton<IUserContextFactory>(new StubUserContextFactory());

        // What AddSerginCore registers for a remote module: its ConfigurationsAssembly's declarations, so the
        // gateway's permission check refuses before the gRPC hop.
        // Its permission catalogue too, from the same source: ScopeAuthorization denies a definition missing from it.
        var configurations = ModuleConfigurationSource.FromAssemblies(
            DeviceManagementApplicationConfigurationsAssemblyReference.Assembly,
            DeviceManagementApplicationContractsAssemblyReference.Assembly,
            "dm");
        services.AddSingleton(CommandConfigurationRegistry.FromSources([configurations]));
        services.AddSingleton(PermissionCatalog.FromSources([configurations]));
        services.AddScoped(p => p.GetRequiredService<IUserContextFactory>().CreateUserContext());
        services.AddScoped<ConcurrencyContext>();

        // What AddSerginCore registers for scoped checks. A gateway without UserAccess would get the deny-all
        // checker and refuse every request; GrantingChecker stands in for the remote checker a gateway needs, so the
        // test can exercise the gateway's own refusal before the hop.
        services.AddLogging();
        services.AddScoped<IAuthorizationScopeContext, AuthorizationScopeContext>();
        services.AddScoped<IScopedPermissionChecker>(_ => new GrantingChecker(granted));
        services.AddScoped<IScopePathResolver, UnknownScopePathResolver>();
        services.AddScoped<IScopeAuthorization, ScopeAuthorization>();
        services.AddScoped<RequiredPermissionsContext>();
        services.AddScoped<ScopeFilter>();
        services.AddScoped<RequestPermissionGate>();
        services.AddScoped(provider => new DeviceService.DeviceServiceClient(
            channel
                .Intercept(new ConcurrencyClientInterceptor(provider.GetRequiredService<ConcurrencyContext>()))
                .Intercept(new AuthorizationScopeClientInterceptor(provider.GetRequiredService<IAuthorizationScopeContext>()))));
        services.AddScoped<IRemoteInvoker<GetDeviceByIdQueryCommand, DeviceQueryResponse>, GetDeviceByIdGrpcInvoker>();

        // AddMediatR throws ("No assemblies found to scan") if given no assembly at all, even though the
        // one handler this test needs is registered explicitly below — so it's pointed at
        // GetDeviceByIdQueryCommand's own assembly (.Application.Contracts) purely to satisfy that
        // requirement. That assembly holds only request/response records, never handlers (see root
        // CLAUDE.md's Application.Contracts split), so the scan itself finds nothing and can't shadow the
        // explicit RemoteForwardingHandler registration below.
        services.AddMediatR(o =>
        {
            o.RegisterServicesFromAssemblyContaining<GetDeviceByIdQueryCommand>();
            o.AddOpenBehavior(typeof(PermissionCheckPipelineBehavior<,>));
        });

        // Not discovered by AddMediatR's assembly scan (generic, lives outside any scanned assembly) —
        // registered explicitly, same as production's AddDeviceManagementRemoteServices (Task 11).
        services.AddTransient<
            IRequestHandler<GetDeviceByIdQueryCommand, ErrorOr<DeviceQueryResponse>>,
            RemoteForwardingHandler<GetDeviceByIdQueryCommand, DeviceQueryResponse>>();

        return services.BuildServiceProvider();
    }

    private sealed class StubDeviceQueryRepository : IGetDeviceQueryRepository
    {
        private readonly Dictionary<DeviceIntenralId, Versioned<DeviceQueryResponse>> devices = [];

        public void Add(DeviceIntenralId id, DeviceQueryResponse response, RowVersion version) =>
            devices[id] = new Versioned<DeviceQueryResponse>(response, version);

        public Task<Versioned<DeviceQueryResponse>?> GetDeviceById(DeviceIntenralId Id, CancellationToken cancellationToken = default) =>
            Task.FromResult(devices.GetValueOrDefault(Id));
    }

    /// <summary>Grants exactly <paramref name="granted"/>, on every scope.</summary>
    private sealed class GrantingChecker(Permission[] granted) : IScopedPermissionChecker
    {
        public Task<bool> HasPermissionAsync(Guid userId, Permission permission, Guid scopeId, CancellationToken cancellationToken = default) =>
            Task.FromResult(granted.Contains(permission));

        public Task<ScopeReach> GetReachAsync(Guid userId, Permission permission, CancellationToken cancellationToken = default) =>
            Task.FromResult(granted.Contains(permission)
                ? ScopeReach.Of([new ScopeReachEntry(AuthorizationScope.RootId, AuthorizationScope.RootPath, IncludeSubtree: true)])
                : ScopeReach.Nothing);
    }

    private sealed class StubUserContextFactory : IUserContextFactory
    {
        public IUserContext CreateUserContext() => new StubUserContext();
    }

    private sealed class StubUserContext : IUserContext
    {
        public UserId Id { get; } = new(Guid.NewGuid());
        public string UserName => "stub";
        public string FirstName => "Stub";
        public string LastName => "User";
        public string Email => "stub@sergin.local";
    }

    private sealed class SeenExpected
    {
        public RowVersion? Value { get; set; }

        public Guid? Scope { get; set; }
    }

    private sealed class CaptureExpectedBehavior<TRequest, TResponse>(
        ConcurrencyContext concurrency, IAuthorizationScopeContext scopeContext, SeenExpected seen)
        : IPipelineBehavior<TRequest, TResponse>
        where TRequest : notnull
    {
        public Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
        {
            seen.Value = concurrency.Expected;
            seen.Scope = scopeContext.ScopeId;
            return next(cancellationToken);
        }
    }
}
