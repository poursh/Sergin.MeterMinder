# Sergin Meter Minder

**A head-end system for smart electricity, gas and water meters — built as a .NET 10 modular monolith, with a Blazor Server front end, PostgreSQL underneath and Keycloak at the door.**

[![.NET 10](https://img.shields.io/badge/.NET-10-512BD4)](https://dotnet.microsoft.com/)
[![Blazor Server](https://img.shields.io/badge/UI-Blazor%20Server%20%2B%20MudBlazor-5C2D91)](src/Hosts/Sergin.MeterMinder.Hosts.All)
[![PostgreSQL 17](https://img.shields.io/badge/PostgreSQL-17-336791)](docker-compose/docker-compose.yml)
[![Keycloak 26](https://img.shields.io/badge/Keycloak-26.7-4D4D4D)](docker-compose/.files/identity/sergin-realm.json)
[![License: MIT](https://img.shields.io/badge/License-MIT-2E7D32)](LICENSE)

Meter Minder is the hostable root of the **Sergin** platform. One process composes four modules: **DeviceManagement** (`dm`), the head-end system that owns devices, manufacturers and their device models; **UserAccess** (`ua`), which owns users, the scope tree, roles and role assignments — the scoped RBAC every permission check is answered from, **Settings** (`st`), which owns the platform's own configuration (languages and translations today), and **Notifications** (`nt`), which owns the notification center (the app bar bell, the banner, the inbox and admin messages to a scope). UserAccess, Settings and Notifications sit together under `src/Modules/Administration/` and share one **Administration** group in the drawer. Each module is a Clean Architecture stack with its own PostgreSQL schema, its own migrations and its own Razor pages. The host is a twenty-line `Program.cs` that hands them to a shared bootstrap.

## At a glance

| | |
|---|---|
| **Runtime** | .NET 10. Warnings are errors: `AnalysisMode=All`, SonarAnalyzer, `EnforceCodeStyleInBuild`. |
| **Front end** | Blazor Server + MudBlazor. One Razor Class Library per module; pages dispatch to handlers in-process through MediatR. Aggregate pages are generated from each aggregate's command types and a small view configuration. |
| **Localization** | Every visible text is declared in code with its English default; translations live in the database and are edited in the Settings module. Right-to-left layout and the Persian calendar for `fa`. |
| **Scheduled work** | Commands run later, on a cron or in the background, for picked records, as the user who started them. TickerQ behind an engine seam, with an in-process stand-in when no licence is configured. An app-bar indicator follows a user's runs. |
| **Storage** | PostgreSQL 17, one schema per module. EF Core on the write side, Dapper and raw SQL on the read side. |
| **Sign-in** | Keycloak over OpenID Connect. Keycloak authenticates; Sergin authorizes. A configuration-only `DevUser` mode for day-to-day local work. |
| **Authorization** | Scoped RBAC: roles belong to a node of a scope tree and are assigned per scope; every check reads stored grants, so a change applies on the next request. The app bar's scope picker sets the working scope. |
| **Platform features** | Declared per aggregate: audit stamps, soft delete, optimistic concurrency (`row_version`, 428/412), and scope stamping with a row filter. Every write command has a FluentValidation validator, run by the pipeline and live in the forms. |
| **Messaging** | Domain events dispatched inside the saving transaction; a transactional outbox with inbox dedup, a background relay and a pluggable transport seam. |
| **Observability** | .NET Aspire service defaults (OpenTelemetry, health checks, resilience) and the Aspire dashboard container. |
| **Tests** | An xUnit integration project driving the real host against a disposable `postgres:17` from Testcontainers, plus a small UserAccess domain unit-test project. |

## Four repositories, one working tree

This is the root of a five-repo split. Four directories are git submodules that point at their own repositories; every `ProjectReference` resolves by relative path from where they are mounted.

| Path | Repository | What it holds |
|---|---|---|
| `.` | [Sergin.MeterMinder](https://github.com/poursh/Sergin.MeterMinder) | The host, the DeviceManagement module, the integration tests, Docker Compose |
| `src/SharedKernel/` | [Sergin.SharedKernel](https://github.com/poursh/Sergin.SharedKernel) | Framework building blocks and host bootstraps. Depends on no other Sergin repository, but builds only inside a host: its build rules and package versions come from this repo's `Directory.Build.props`/`Directory.Packages.props`. |
| `src/Modules/Administration/UserAccess/` | [Sergin.Administration.UserAccess](https://github.com/poursh/Sergin.Administration.UserAccess) | The UserAccess module. Embed-only: it compiles only when mounted here. |
| `src/Modules/Administration/Settings/` | [Sergin.Administration.Settings](https://github.com/poursh/Sergin.Administration.Settings) | The Settings module (languages and translations). Embed-only, like UserAccess. |
| `src/Modules/Administration/Notifications/` | [Sergin.Administration.Notifications](https://github.com/poursh/Sergin.Administration.Notifications) | The Notifications module (bell, banner, inbox, admin messages). Embed-only, like UserAccess. |

> [!IMPORTANT]
> Clone with `--recurse-submodules`, or run `git submodule update --init --recursive` afterwards — a plain clone leaves all four directories empty and the build fails on unresolvable project references. A commit made inside any of them belongs to that submodule's repository, not to this one.

```
.
├── src/
│   ├── Hosts/Sergin.MeterMinder.Hosts.All/     Blazor Server host — the only runnable project
│   ├── Modules/
│   │   ├── DeviceManagement/                    schema dm — Devices, Manufacturers (+ models)
│   │   └── Administration/
│   │       ├── UserAccess/                      schema ua — Users, Roles, Scopes   (submodule)
│   │       ├── Settings/                        schema st — Languages, Translations (submodule)
│   │       └── Notifications/                   schema nt — Inbox, Messages        (submodule)
│   └── SharedKernel/                            building blocks, bootstraps        (submodule)
├── tests/
│   ├── Sergin.MeterMinder.IntegrationTests.All/ the real host against a Testcontainers postgres:17
│   └── Sergin.Administration.UserAccess.UnitTests/ scoped-RBAC domain rules, no database
├── docker-compose/                              app + postgres:17 + Keycloak + Aspire dashboard, dev seeds
└── docs/superpowers/                            design specs and implementation plans
```

## Quick start

Requires the **.NET 10 SDK** (Visual Studio 17.13+ or Rider). Run every command from the repository root.

### Fresh clone

On Windows, enable long paths once before cloning (some UserAccess paths exceed 260 characters in a deep checkout):

```bash
git config --global core.longpaths true
```

```bash
git clone --recurse-submodules https://github.com/poursh/Sergin.MeterMinder.git
cd Sergin.MeterMinder
dotnet build Sergin.MeterMinder.slnx
```

### Run it on your machine

`dotnet run` starts the host in `DevUser` mode: no sign-in, every request runs as the user configured under `Sergin:DevUser`, and the Development environment applies EF migrations on startup. It needs a PostgreSQL instance and a connection string, which is never committed — give it one as a user secret:

```bash
dotnet user-secrets set "Sergin:ConnectionStrings:Database" \
  "Host=localhost;Port=5432;Database=Sergin_DB;Username=postgres;Password=<yours>" \
  --project src/Hosts/Sergin.MeterMinder.Hosts.All

dotnet run --project src/Hosts/Sergin.MeterMinder.Hosts.All
# → http://localhost:5002
```

### Run the whole stack in Docker

Compose builds the app image and starts PostgreSQL, Keycloak and the Aspire dashboard next to it. This stack runs in `Keycloak` mode, so you sign in for real — the realm export seeds a user **`dev`** with password **`dev`**. Submodules must be initialized first; the build context copies the whole working tree.

**After pulling the migration reset** (every module now has a single `InitialCreate`; the old named migrations are gone), see [Upgrading an existing clone](#upgrading-an-existing-clone); the dev database must be dropped once, so stop the stack and delete the database's bind-mounted data folder so the schemas are rebuilt from scratch:

```bash
docker compose -f docker-compose/docker-compose.yml down
rm -rf docker-compose/.containers/database   # Postgres data is a bind mount, so down -v leaves it
```

```bash
docker compose -f docker-compose/docker-compose.yml up --build
```

Tasks run on an in-process stand-in engine by default: started tasks, Run now and Run once work, but saved cron schedules never fire. To run real TickerQ, put a licence file in `docker-compose/.files/tickerq/` (gitignored) and set `SERGIN_TICKERQ_LICENSE_FILE` in `docker-compose/.env` to its file name. For `dotnet run`, set the file's absolute path as the user secret `Sergin:Tasks:TickerQ:LicensePath`. Never commit a licence file.

To try the scoped RBAC with realistic data, two **development-only** psql scripts fill the Compose database once the app has migrated it. `dev-seed.sql` adds a scope tree (4 regions, 12 areas), 5 manufacturers, 11 models and `device_count` devices; `dev-seed-users.sql` adds users, roles and scoped grants for the realm's mock users — `admin.root`, `north.manager`, `tabriz.operator`, `south.viewer`, `multi.auditor`, `expired.user` and `inactive.user`, each with password = username — so each one sees a different part of the tree — plus 40 local `demo.user.<n>` rows, more roles and a mix of assignments for the user and role pages. Both are idempotent; never run them against a real environment.

```bash
docker exec -i -e PGPASSWORD=<pwd> Sergin.Database psql -U postgres -d Sergin_DB -v ON_ERROR_STOP=1 -v device_count=1000 < docker-compose/.files/seed/dev-seed.sql
docker exec -i -e PGPASSWORD=<pwd> Sergin.Database psql -U postgres -d Sergin_DB -v ON_ERROR_STOP=1 < docker-compose/.files/seed/dev-seed-users.sql
```

| Port | Service |
|---|---|
| `5002` / `5003` | Blazor host, http / https |
| `5432` | PostgreSQL |
| `8080` | Keycloak (admin console: `admin` / `admin`, development only) |
| `18888` | Aspire dashboard |
| `4317` | OTLP ingest, mapped to the dashboard container's `18889` |

The same ports apply to `dotnet run` (`launchSettings.json`) and to Compose (`docker-compose.yml`).

In **Visual Studio**, open `Sergin.MeterMinder.slnx`, set `docker-compose` (`docker-compose/docker-compose.dcproj`) as the startup project and press F5 — it builds the images, starts the stack and attaches the debugger.

### Upgrading an existing clone

If you cloned before the `administration-modules` change, do this once after pulling. The old `src/Modules/UserAccess/` and `src/Modules/Platform/` directories stay on disk (untracked), and `.git/config` keeps the old submodule URLs:

```bash
git -C src/Modules/UserAccess status    # commit or copy anything it lists
git -C src/Modules/Platform status      # commit or copy anything it lists
rm -rf src/Modules/UserAccess src/Modules/Platform
git submodule sync --recursive
git submodule update --init --recursive
```

Then reset the dev database, because every module's migrations were replaced by one `InitialCreate`. Keeping the old database fails startup with Postgres `42P07` ("relation ... already exists", for example on `inbox_messages`).

```bash
# Compose database
docker compose -f docker-compose/docker-compose.yml down
rm -rf docker-compose/.containers/database   # Postgres data is a bind mount, so down -v leaves it
# a database used with `dotnet run`
psql -U postgres -c 'DROP DATABASE "Sergin_DB";' -c 'CREATE DATABASE "Sergin_DB";'
```


## Signing in

`Sergin:Auth:Mode` decides whether authentication is on at all.

| Mode | What happens | Where it is used |
|---|---|---|
| `DevUser` (default) | No authentication. Every request runs as `Sergin:DevUser`. At start the host gives that user a `ua.users` row and the `administrator` role at the root scope, so it passes every check. **Development only** — the host refuses to start in any other environment rather than serve unauthenticated pages. | `dotnet run` |
| `Keycloak` | OpenID Connect against the `sergin` realm. During the callback, UserAccess finds or creates the user by the provider's `sub` (a new user gets the seeded `viewer` role at the root) and hands back its Sergin user id, which is the only thing stamped into the auth cookie. | Docker Compose |

Keycloak authenticates; **Sergin authorizes**. The realm grants no permissions, and the cookie carries none. Every check — in the pipeline, the nav menu or a handler — asks UserAccess's stored grants whether the user holds the permission **at a scope**, cached in process, so a change to someone's rights applies on their next request.

### Scoped RBAC

Scopes form one tree (*Company › North Region › Feeder 1*). A role belongs to a scope and may be inheritable below it; a user holds assignments — a role at a scope, for that scope or its whole subtree, optionally time-limited. The **scope picker** in the app bar sets the scope the user is working in: device lists and pages show only devices inside that scope's subtree that the user's grants reach, and a new device lands in it. The manufacturer catalog belongs to no scope. Scopes, roles and assignments are administered at `/ua/scopes` and on each user's page. The design is in [`docs/superpowers/specs/2026-10-09-scoped-rbac-design.md`](docs/superpowers/specs/2026-10-09-scoped-rbac-design.md).

> [!NOTE]
> **`Authority` and `MetadataAddress` differ in `docker-compose.yml` on purpose.** The browser reaches Keycloak on `http://localhost:8080` while the app container reaches it on `http://sergin.identity:8080`, and the issuer in the tokens must be the address the browser saw — so `Authority` is the public URL and `MetadataAddress` the internal one. `KC_HOSTNAME_BACKCHANNEL_DYNAMIC: "true"` on the identity service is the third piece: without it the discovery document sends the app container to `localhost:8080` for signing keys, which inside that container is the app itself. Getting these the wrong way round is the single most common way this setup fails.

> [!WARNING]
> **The local flow rides on the browser's `localhost` exemption for `Secure` cookies.** Keycloak and the OIDC handler both mark their session, correlation and nonce cookies `Secure; SameSite=None`; over plain HTTP only `localhost` keeps them. Serving this stack on any other hostname means real HTTPS on both the app and Keycloak. Command-line clients get no such exemption — `curl` drops those cookies and the login page answers "Restart login cookie not found".

## How it is built

### Anatomy of a module

A module is a set of projects under `src/Modules/<Module>/` whose references enforce the dependency direction. `UserAccess/**/Users/**` is the canonical slice to copy from.

| Project | Owns | Depends on |
|---|---|---|
| `.Domain` | Aggregates built through `static Create(...)` factories, strongly-typed IDs (`Guid.CreateVersion7()`), repository interfaces | `SharedKernel.Domain` only |
| `.Application.Contracts` | The MediatR request and response records — the shapes a presentation layer needs, and nothing else | `.Domain` |
| `.Application.Configurations` | Request policy (`ICommandConfiguration`), aggregate features (`IAggregateFeatureConfiguration`) and the `<Aggregate>Permissions` definitions — the only assembly they are read from | `.Application.Contracts` |
| `.Application` | Handlers, their FluentValidation validators, query-repository interfaces, the module's `IUnitOfWork`. Queries live under `Commands/` too. | `.Application.Contracts`, `.Application.Configurations` |
| `.Infrastructure` | EF Core repositories for writes; Dapper query repositories for reads | `.Application` |
| `.Infrastructure.Data` | The `DbContext`, entity configurations, value converters, migrations, and the outbox opt-in | `.Domain` |
| `.Presentation.WebApi` | Minimal-API endpoints implementing `IEndpoint` — compiled, kept current, currently unhosted | `.Application.Contracts` |
| `.Presentation.Blazor` | A Razor Class Library of MudBlazor pages: markup in `.razor`, every line of C# in `.razor.cs` | `.Application.Contracts` |
| `Sergin.<Module>` | The composition root: one class implementing `ISerginModule`, `ISerginWebApiModule` and `ISerginWebUiModule` | everything above |

DeviceManagement adds a gRPC trio — `.Presentation.Grpc.Contracts` compiles the module's `.proto` exactly once, `.Client` implements `IRemoteInvoker<,>`, `.Server` implements the service. Compiling a service-bearing `.proto` in two projects would duplicate its message classes under one namespace; the split is what lets client and server share a process, which the round-trip test does.

### The path of a request

```mermaid
flowchart LR
    Page["Blazor page"] -->|"SendAsync"| D["ISerginDispatcher<br/>fresh DI scope per send"]
    D --> PB["TaskCommandGuard<br/>behavior"] --> P1["PermissionCheck<br/>behavior"] --> PV["ExpectedVersion<br/>behavior"] --> P2["Validation<br/>behavior"]
    P2 --> H["Handler<br/>(Local module)"]
    P2 -.-> R["RemoteForwardingHandler"] -.->|"gRPC"| S["Module hosted elsewhere"]
    H --> DB[("PostgreSQL")]
```

Pages inject `ISerginDispatcher`, never `ISender`. In Blazor Server a scoped service lives as long as the circuit — the user's whole tab session — so resolving `ISender` there would share one `DbContext` across every interaction. The dispatcher opens a fresh scope per send, carries the caller's `IUserContext` into it, and resolves `ISender` inside; a WebApi endpoint already gets a scope per request and injects `ISender` directly.

Whether a module is **Local** or **Remote** is decided at composition time, not by configuration: `AddSerginCore` takes a `localModules` collection and an optional `remoteModules` one, and which collection a module is passed in *is* the choice. A Remote module registers a `RemoteForwardingHandler<TRequest, TResponse>` per feature — a real MediatR handler that forwards over gRPC — so a remote call traverses the same pipeline behaviors as an in-process one. Today the host registers every module as Local; the gRPC projects are exercised by the integration tests only.

### Reads and writes

- **Writes** go page → command → handler → aggregate method → EF repository → `IUnitOfWork.SaveChangesAsync`. Handlers return `ErrorOr<T>`; the UI renders an error through the same `SerginProblem` mapping an API endpoint would, so both surfaces say the same thing for the same error code.
- **Reads** go through per-feature query repositories that run raw SQL over `IDbConnectionFactory`, bypassing EF. Every list feature declares its own request record deriving from the abstract `ListQuery<TItem>`, which is what lets a command configuration require a permission for it.
- **Permissions** are opt-in per slice: a `<RecordName>Configuration : ICommandConfiguration<<RecordName>>` in the module's `.Application.Configurations` calls `RequirePermissions(<Aggregate>Permissions.X)` (a `PermissionDefinition` registered by the aggregate's configuration), enforced by `PermissionCheckPipelineBehavior` from stored grants — on the current scope for a scoped aggregate (`Device`), on any scope for an unscoped one, the aggregate being the one the record's command type names. The type also decides the version: a command on an existing entity of a versioned root carries the version the page loaded (none is a 428, a stale one a 412) unless its configuration says `WithoutExpectedVersion()`.
- **Aggregate features** are declared once per aggregate root in a `<Root>AggregateFeatureConfiguration` — `Audited()`, `SoftDeletable()`, `Versioned()`, `Scoped()` — and SharedKernel turns them into columns, query filters and save interceptors. Each one turned on ships with its migration.

### Generated pages

Every aggregate's list, detail and form pages are generated. A request record's type says which aggregate it targets and what it does (`ICreateCommand`, `IUpdateCommand`, `ITransitionCommand`, `IDeleteCommand`, `IListOf<TRoot>`, …), and a `<Root>ViewConfiguration` in the module's Blazor library adds what the types cannot say: titles, links, slot components, inline edits, a tree. A page file is `@page`, `@layout SerginPageLayout` and one `SerginGenerated…View<TRoot>`. Host start is refused when a configuration and the command types disagree. `Devices/DeviceViewConfiguration.cs` in DeviceManagement is the plainest reference.

### Localization

Each slice declares its texts in code (`<Aggregate>Texts` in `.Application.Configurations`, `<Aggregate>UiTexts` in the Blazor library), each with an English default and a dot-separated key such as `device-management.devices.fields.device-id.label`. Shared components take a `TextDefinition`, not a string, so a literal label does not compile. The Settings module (`/st/languages`) adds languages, publishes them and edits translations; a draft language is visible to translators only. The app bar's language switcher sets the culture cookie. A right-to-left culture renders `dir="rtl"` with a self-hosted Vazirmatn font, and `fa` uses the Persian calendar and digits. A pseudo-locale test sweep fails on any visible text that is not declared.

### Tasks: background and scheduled work

Work that should not run inside a request is a **task**: a command whose record implements `ITaskCommand<TRoot, TId>` (one record, or several picked ones with `ISelectable`) or `ITaskCommand<TRoot>` (the whole collection in the current scope). A task is never sent inline; a page starts it with `ISerginDispatcher.StartTaskAsync`, and it runs in the background as a tracked run, as the user who started it, with their grants checked live for every record. Its traits are one `Task(...)` block in its configuration: an inactivity timeout that every progress report resets, an optional hard cap, whether a person may cancel it, and whether it may be scheduled. A `Schedulable()` task can also be saved on a cron or run once at a time, from the record's detail page or, for a collection task, the list page; a scheduled run acts for the user who saved the schedule. The generated pages place a task by its type and ask for its arguments in a dialog, a page or an inline section, as the view configuration says. The app-bar activity indicator shows each run's progress, lets the user cancel it, and reports the outcome. DeviceManagement's Read profile (`dm.device.read-device-profile`) is the first task. The engine is TickerQ behind `ITaskEngine`; without a licence an in-process stand-in runs started tasks, Run now and Run once, but never fires a cron.

### Events and the outbox

Two kinds of event, two reaches.

A **domain event** stays inside its module. `EventDispatcherInterceptor` dispatches it from `SavingChangesAsync` — before the transaction opens — through MediatR's `IPublisher` to every `IDomainEventHandler<TEvent>`, so a handler runs on the same `DbContext`, its additions ride the same save, and its exception leaves nothing persisted.

An **integration event** leaves. A module declares an `IIntegrationEventTranslator<TDomainEvent>`; the interceptor writes the translation as an `outbox_messages` row in the same save. The relay then delivers it at least once, unordered:

```mermaid
sequenceDiagram
    participant H as Command handler
    participant I as EventDispatcherInterceptor
    participant O as dm.outbox_messages
    participant R as OutboxRelayService
    participant T as IIntegrationEventDispatcher
    participant C as Consumer (other module)
    H->>I: SaveChangesAsync
    I->>O: write row (same transaction)
    R->>O: claim batch, FOR UPDATE SKIP LOCKED
    R->>T: IntegrationEventEnvelope
    T->>C: IIntegrationEventHandler<TEvent> as relay identity
    R->>O: processed, or retry with backoff
```

The default `IIntegrationEventDispatcher` delivers in-process; a multi-host deployment registers a broker-backed one in `Program.cs` before the bootstrap and it wins. That method is the only seam a transport ever plugs into. Both `dm` and `ua` have opted in (their `InitialCreate` migrations create the tables). **One event is live today**: when a scope moves, UserAccess publishes `ScopesMovedIntegrationEvent`, and a SharedKernel handler registered for every module rewrites the stored scope paths of that module's scoped records (in `dm`, devices). The rest of the pipe is proven by the `Events/` tests with a test-only aggregate. The design is in [`docs/superpowers/specs/2026-09-13-outbox-design.md`](docs/superpowers/specs/2026-09-13-outbox-design.md).

> [!NOTE]
> **There is no Web API host.** It was dropped because the Blazor UI dispatches to handlers in-process and the HTTP hop bought nothing. The capability is intact: both modules implement `ISerginWebApiModule`, ship their `.Presentation.WebApi` endpoints, and `Sergin.SharedKernel.Hosts.WebApi` still builds. Restoring an API is a new twenty-line `Program.cs` in a separate host project — not a rewrite, and not a second `Add…` call in this one.

## Working on it

### Migrations

Each module owns its `DbContext` and migrations, so `--project` points at that module's `Infrastructure.Data` project:

```bash
dotnet ef migrations add <Name> \
  --project src/Modules/DeviceManagement/Sergin.MeterMinder.DeviceManagement.Infrastructure.Data \
  --startup-project src/Hosts/Sergin.MeterMinder.Hosts.All

dotnet ef migrations add <Name> \
  --project src/Modules/Administration/UserAccess/Sergin.Administration.UserAccess.Infrastructure.Data \
  --startup-project src/Hosts/Sergin.MeterMinder.Hosts.All

dotnet ef migrations add <Name> \
  --project src/Modules/Administration/Settings/Sergin.Administration.Settings.Infrastructure.Data \
  --startup-project src/Hosts/Sergin.MeterMinder.Hosts.All
```

Every module starts from `InitialCreate` (UserAccess's also seeds the Root scope and the `administrator` and `viewer` roles). DeviceManagement adds five migrations for tasks after it: `AddScheduledTasks`, `AddRunActivity`, `AddRunCancellation`, `AddRunItemProgress`, and `ReplaceScheduledTasksWithTasks`, which drops the four `scheduled_task*` tables and creates the `task_*` tables in their place. A schema change adds a new migration; the scaffolded file needs converting to a file-scoped namespace by hand before it builds, and `InitialCreate` shows the shape. Migrations apply automatically at startup in the Development environment only — which is why `docker-compose.yml` keeps `ASPNETCORE_ENVIRONMENT: Development` even in `Keycloak` mode.

> [!TIP]
> The design-time factories read `Sergin:ConnectionStrings:Database` from `appsettings.Development.json` only — not from environment variables or user secrets. `migrations add` scaffolds fine without one; `database update` from the CLI needs the key added to that file locally.

### Tests

```bash
dotnet test tests/Sergin.MeterMinder.IntegrationTests.All/Sergin.MeterMinder.IntegrationTests.All.csproj
```

Needs Docker: the shared `SerginWebApiFactory<Program>` fixture starts a `postgres:17` container once per run and every test class joins it through `[Collection(nameof(IntegrationTestCollection))]`. The suite exercises the real host end to end. A second, small project holds the UserAccess domain rules with no database:

```bash
dotnet test tests/Sergin.Administration.UserAccess.UnitTests/Sergin.Administration.UserAccess.UnitTests.csproj
```

| Folder | Covers |
|---|---|
| `Shell/` | Pages render interactively, nav groups and visibility, breadcrumbs, page types and views, trees, the scope picker, the activity indicator, the app name, the home slot |
| `Localization/` | The text catalog and lookup, culture selection, right-to-left, culture formatting, each module's texts, the Settings pages, the field-text guard, the pseudo-locale sweep |
| `Tasks/` | Task commands: declarations and names, the inline-send guard, starting, collection tasks, runs and run items, retries, timeouts, recovery, cancel, progress, schedules, activity, the TickerQ adapter (end-to-end tests skipped without a licence) |
| `Notifications/` | Notification consumer and inbox reach, receipts, admin messages, the bell, the banner and the inbox page, retention and purge, scope moves |
| `Authentication/` | Claims to `IUserContext`, the dispatcher-scope regression, first-sign-in provisioning, `Sergin:Auth` validation |
| `Authorization/` | Scoped RBAC acceptance criteria and rules, the current scope, the scope directory, the `X-Sergin-Scope` header |
| `Permissions/` | Permission definitions, the catalogue per module, its host-start refusals |
| `Commands/`, `Aggregates/` | Request policy, command types and aggregate-feature registries, the configuration placement guard, the generated views and their host-start refusals |
| `Validation/` | Validator discovery, rendering, repository rules, the form validator |
| `Audit/`, `SoftDelete/`, `Concurrency/`, `Scoping/` | Each aggregate feature end to end |
| `Users/`, `Devices/`, `Manufacturers/`, `Updates/`, `Lists/` | Feature slices, read models, list search/sort/filter SQL, the gRPC round trip |
| `Events/` | Domain-event dispatch, the outbox relay and background service, the transport seam |

### Build rules

`Directory.Build.props` turns every analyzer, style and nullable warning into an error. Central Package Management is on: `PackageReference` items carry no `Version`; add the version to `Directory.Packages.props` and keep that list alphabetical.

### Where the reasoning lives

- [`.claude/CLAUDE.md`](.claude/CLAUDE.md) — the full architecture and convention reference, written for Claude Code and equally useful to people. Each submodule and the DeviceManagement module carry their own.
- [`docs/superpowers/specs/`](docs/superpowers/specs/) and [`docs/superpowers/plans/`](docs/superpowers/plans/) — the design decisions behind module registration, the Blazor shell, dual-mode dispatch, the contracts split, domain events and the outbox, validation, aggregate features, optimistic concurrency, command configuration, scoped RBAC, the page types, localization, scheduled and background commands, the generated views and task commands, in the order they were made.
- `/add-feature` and `/add-module` — Claude Code skills that scaffold a CQRS vertical slice or a whole module in the shape described above.

## License

[MIT](LICENSE) © Pejman Pourshirazi. `SharedKernel`, `UserAccess`, `Settings` and `Notifications` are separate repositories, each under its own MIT license.
