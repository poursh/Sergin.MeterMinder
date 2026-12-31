# Hosts and composition

## The two hosts

**`Sergin.MeterMinder.Hosts.All`** is the Blazor Server UI. Its `Program.cs` is about twenty lines:

```csharp
IReadOnlyCollection<ISerginModule> modules =
    [new DeviceManagementModule(), new UserAccessModule(), new SettingsModule(), new NotificationsModule(), new DeviceCommunicationModule()];
builder.AddSerginBlazorApp(modules, configureHome: home => home.UseComponent<MeterMinderHome>());
...
await app.UseSerginWebUiAsync<App>(modules);
```

- Interactive server render mode. No WebAssembly.
- `UseSerginWebUiAsync` checks routes, migrates every module (Development only), and maps the Razor components.
- Host details (home page, RCL references, settings): [src/Hosts/CLAUDE.md](../../src/Hosts/CLAUDE.md).

**`Sergin.MeterMinder.Hosts.DeviceCommunication.Connector`** is a worker. It calls `AddSerginWorker([new DeviceCommunicationModule()], "connector")` and `AddConnectorListener(listeners => listeners.AddGoldcard())`.

- It listens for meters on port 4056. A second listener for Goldcard DCUs, port 4059, is off unless `Sergin:Connector:Goldcard:Enabled` is `true`. Development turns it on.
- The callback picks the listeners that the integrations bring. How to write one: "A listener of an integration" in `src/Modules/DeviceCommunication/CLAUDE.md`.
- No UI, no HTTP pipeline.
- Every send and save runs as one system user. Its id is `SystemActor.Id`, the same as the outbox relay's.
- It never migrates. `ConnectorSchemaCheck` stops start if `dc.device_profile` or its `password` column is missing. Run Hosts.All once to migrate.
- Both hosts load the same device integrations (`DeviceCommunicationIntegrations.Assemblies`). `DeviceStandardsCheck` stops either one if a device model uses a device standard that is not loaded.
- Usage: `src/Hosts/Sergin.MeterMinder.Hosts.DeviceCommunication.Connector/README.md`. Module details: `src/Modules/DeviceCommunication/CLAUDE.md`.

The public demo runs both hosts and the simulator on Docker Swarm: [deploy/swarm/README.md](../../deploy/swarm/README.md).

## Adding a module to the UI host

1. Add a `ProjectReference` to the module's composition root.
2. Add a `ProjectReference` to the module's `.Presentation.Blazor` RCL. This one is not redundant: static web assets do not flow through the plain-SDK composition root. Without it, MudBlazor CSS returns 404 and the UI renders unstyled. Nothing warns.
3. Add the module to the `modules` collection.

## `AddSerginCore`

`AddSerginCore` (in `Sergin.SharedKernel.Hosts`) registers everything that does not depend on the presentation:

- MediatR over each local module's `ApplicationAssembly`, plus the pipeline behaviors.
- Validators, event dispatch, the outbox relay, `IDbConnectionFactory`, the localizer.
- The scoped `IUserContext`, built from the registered `IUserContextFactory`.
- Each module's `AddServices`.

Signature: `AddSerginCore(IReadOnlyCollection<ISerginModule> localModules, IReadOnlyCollection<ISerginRemoteModule>? remoteModules = null)`.

Rules:

- **Every host registers its own `IUserContextFactory` before `AddSerginCore`.** `AddSerginCore` does not register one. A host that forgets it cannot resolve `IUserContext`.
- **One process calls only one bootstrap.** `AddSerginBlazorApp`, `AddSerginWebApi` and `AddSerginWorker` each call `AddSerginCore`. Calling two would register every `DbContext` and handler twice. A new API host is a separate project.
- No two modules (local or remote) may use the same schema. `sys` is reserved for SharedKernel.

## Local and remote modules

Local or remote is decided by which collection you pass a module in. There is no config key.

- A local module runs its handlers in process.
- A remote module's `AddRemoteServices` registers a `RemoteForwardingHandler<TRequest, TResponse>` per feature. It is a normal MediatR handler that forwards over gRPC. The same pipeline behaviors run for it.
- Today every module is local. No module has an `ISerginRemoteModule`. DeviceManagement's was removed until a simpler wiring exists.

## Unhosted code: keep it

Nothing runs this code today. It still builds and it must keep building.

- **WebApi**: every module implements `ISerginWebApiModule` and ships `.Presentation.WebApi` endpoints. `Sergin.SharedKernel.Hosts.WebApi` (`AddSerginWebApi`, `UseSerginWebApiAsync`) builds. A new API host is a short `Program.cs`. New slices still ship an endpoint (see `/add-feature`).
- **gRPC**: DeviceManagement ships three projects:
  - `.Presentation.Grpc.Contracts`: compiles the `.proto` once (`GrpcServices="Both"`). Generated code only.
  - `.Presentation.Grpc.Client`: `GetDeviceByIdGrpcInvoker` (an `IRemoteInvoker<,>`).
  - `.Presentation.Grpc.Server`: `DeviceGrpcService`.

  The proto compiles in one project only. Compiling it in both Client and Server would duplicate the message classes in two assemblies.
  Only `DeviceGrpcRoundTripTests` uses these projects.
  A new module with gRPC copies this three-project shape. In the `.slnx` they sit in a `Presentation/Grpc/` folder. On disk all Presentation projects sit flat beside `.Application` and `.Domain`.

## Authentication

`Sergin:Auth:Mode` selects one of two modes.

| Mode | Used by | Behaviour |
|---|---|---|
| `DevUser` (default) | `dotnet run` | No login. Every request runs as `Sergin:DevUser`. Development only: the host refuses to start elsewhere. At start the dev user gets the `administrator` role at the root. |
| `Keycloak` | Docker Compose | OpenID Connect against the `sergin.identity` container. |

- Keycloak only authenticates. Sergin authorizes. The realm grants no permissions.
- On the OIDC callback, UserAccess finds or creates the `ua.users` row by the provider's `sub`. A new user gets the `viewer` role. The Sergin id goes into the cookie as `sergin:user_id`.
- `IUserContext` holds identity only, never permissions. Each check reads stored grants on the caller's current scope, so a grant change applies on the next request.
- `Sergin:DevUser` is bound only in `DevUser` mode. A bad key fails start and names the key.
- Keycloak address pitfalls: [docker-compose/CLAUDE.md](../../docker-compose/CLAUDE.md).

## Authorization

Scoped RBAC, owned by UserAccess. Roles belong to a node of a scope tree and are assigned per scope.
Every check goes through `IScopeAuthorization` / `IScopedPermissionChecker`. Details: UserAccess's CLAUDE.md and [requests.md](requests.md).

## Aspire

Aspire here means only `AddServiceDefaults` (OpenTelemetry, health checks, resilience, service discovery) and the dashboard container in Compose.
There is no Aspire AppHost. Local orchestration is Docker Compose.
