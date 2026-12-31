# CLAUDE.md

Sergin.MeterMinder is a .NET 10 modular monolith: a Head-End System (HES) for smart electricity, gas and water meters.
It uses DDD, Clean Architecture and one vertical slice per feature. Storage is PostgreSQL.

This file holds what every task needs. Details live in the files listed under "Where to read more".
Read the matching file before you work in that area.

## Modules

| Module | Schema | Folder | What it owns |
|---|---|---|---|
| DeviceManagement | `dm` | `src/Modules/DeviceManagement/` | Devices, manufacturers, device models, Read profile task |
| DeviceCommunication | `dc` | `src/Modules/DeviceCommunication/` | DLMS connection profiles and one device profile per meter |
| UserAccess | `ua` | `src/Modules/Administration/UserAccess/` (submodule) | Users, scopes, roles, scoped RBAC |
| Settings | `st` | `src/Modules/Administration/Settings/` (submodule) | Languages and translations |
| Notifications | `nt` | `src/Modules/Administration/Notifications/` (submodule) | Inbox, banner, admin messages |

Each module has its own CLAUDE.md. Read it before you change that module.

## Hosts

- `src/Hosts/Sergin.MeterMinder.Hosts.All`: the Blazor Server UI. It composes all five modules. It is the only UI host.
- `src/Hosts/Sergin.MeterMinder.Hosts.DeviceCommunication.Connector`: a worker. It composes the Device Communication module only and listens for meters on port 4056 and, when it is turned on, for Goldcard DCUs on port 4059. It never migrates the database.
- `tools/Sergin.MeterMinder.DeviceSimulator`: a console tool that plays the development fleet for the Connector: FID2 meters, gateways (DCUs) and Goldcard DCUs, each DCU with meters behind it.

There is no Web API host. The modules still ship WebApi endpoints and DeviceManagement ships gRPC projects.
That code compiles but no host runs it. Keep it working. Do not delete it as unused.
See [docs/architecture/hosts.md](../docs/architecture/hosts.md).

## Submodules

These folders are git submodules, each with its own repo:
`src/SharedKernel/`, `src/Modules/Administration/UserAccess/`, `src/Modules/Administration/Settings/`,
`src/Modules/Administration/Notifications/`, `src/Libraries/Dlms/`.

- Change their code through a PR in their own repo.
- None of them builds alone. Build them through `Sergin.MeterMinder.slnx`.
- This repo holds every package version and every build rule for them too.

## Commands

Run from the repo root.

```bash
# On Windows, once, before cloning (some paths exceed 260 characters)
git config --global core.longpaths true

# After a clone without --recurse-submodules, and in every new worktree
git submodule update --init --recursive

# Build
dotnet build Sergin.MeterMinder.slnx

# Run the UI (Development only), http://localhost:5002
dotnet run --project src/Hosts/Sergin.MeterMinder.Hosts.All

# Run the Connector and the simulator (run Hosts.All once first: it migrates the database)
dotnet run --project src/Hosts/Sergin.MeterMinder.Hosts.DeviceCommunication.Connector
dotnet run --project tools/Sergin.MeterMinder.DeviceSimulator

# Run everything in Docker (app, Postgres, Keycloak, Aspire dashboard, Connector, simulator)
docker compose -f docker-compose/docker-compose.yml up --build

# Tests
dotnet test tests/Sergin.MeterMinder.IntegrationTests.All/Sergin.MeterMinder.IntegrationTests.All.csproj        # needs Docker
dotnet test tests/Sergin.MeterMinder.DeviceCommunication.IntegrationTests/Sergin.MeterMinder.DeviceCommunication.IntegrationTests.csproj  # no Docker
dotnet test tests/Sergin.Administration.UserAccess.UnitTests/Sergin.Administration.UserAccess.UnitTests.csproj  # no Docker
dotnet test src/Libraries/Dlms/Sergin.Dlms.Tests/Sergin.Dlms.Tests.csproj                                    # no Docker
```

Ports: 5002/5003 UI, 5432 Postgres, 8080 Keycloak, 18888 Aspire dashboard, 4317 OTLP, 4056 Connector listener, 4059 Goldcard DCU listener (on in Development only).

Dev seed data, Keycloak and database reset: see [docker-compose/CLAUDE.md](../docker-compose/CLAUDE.md).

## Rules that break the build

- `Directory.Build.props` turns every warning into an error: analyzers (`AnalysisMode=All`), SonarAnalyzer, code style and nullable warnings. Write code that passes analysis the first time.
- Central Package Management is on. A `PackageReference` has no `Version`. Put the version in `Directory.Packages.props` and keep that list alphabetical. A version in a `.csproj` fails with NU1008.
- `dotnet ef migrations add` writes a block-scoped namespace, which fails IDE0161. Change the new `<Timestamp>_<Name>.cs` to a file-scoped namespace before you build. Leave `.Designer.cs` and the snapshot as they are.

## Rules for code

- Blazor pages and views inject `ISerginDispatcher`. Never inject `ISender` or `IMediator` in Blazor.
- A `.razor` file holds markup only. All C# goes in the matching `.razor.cs` partial class. There are no `@code` blocks.
- Every module page route starts with `/{schema}/` (for example `/dm/devices`). Host start checks this.
- New ids use `Guid.CreateVersion7()`, never `Guid.NewGuid()`.
- Every write command has a FluentValidation validator next to its handler.
- Every text a person sees is declared in code as a `TextDefinition` or `FieldText`. UI components do not take string labels.
- A raw-SQL read of a soft-deletable table adds `deleted_at_utc IS NULL`. A raw-SQL read of a scoped table adds `ScopeColumns.ReachSql`.
- A new alternate key (`IUniqueKeyRepository<TKey>`) needs its unique index in the same PR.
- Turning on an aggregate feature (`Audited`, `SoftDeletable`, `Scoped`, `Versioned`, tasks) needs its migration in the same PR.
- The type name `DeviceIntenralId` is misspelled on purpose. Use that spelling.
- Policy (permissions, expected version) is opt-in per slice. A command without a configuration is not a bug to fix on the side.

## Live checks

A live check means running the app to see a change work: a manual walk, a browser check or a simulator run. Unit and integration tests are not live checks. Run those with `dotnet test`, as above.

- Run live checks only in Docker Compose, with `up --build` so the containers hold your code. This covers Hosts.All, the Connector, the simulator and Postgres.
- Never start a host or the simulator on Windows for a live check, with `dotnet run` or its `.exe`. The Connector listens on every network interface, so Windows Firewall prompts the user.
- A headless browser may run on Windows and open `http://localhost:5002`.
- Container names and ports are fixed. Check `docker ps` first, and ask the user before you replace a running stack.
- From a worktree, set your own Compose project name (`-p <name>`) and image prefix (`DOCKER_REGISTRY=<name>/`), so you do not overwrite the main checkout's images and volumes.
- Stop with `down`, never `down -v`.
- Put this rule in the brief of every subagent that may do a live check.

## Git

- Work in a git worktree by default: for a feature, a refactor, an experiment, a change across several files, or parallel agents. Stay in the main tree for read-only work or one small fix. Say which you chose in one line.
- In a new worktree, run `git submodule update --init --recursive` before you build.
- Never add a `Co-Authored-By: Claude` trailer. Commit under the user's git identity only.
- `.gitignore` ignores `/publish/`, anchored. An unanchored `publish/` hides `Publish/` feature folders on Windows.

## Where to read more

| Topic | File |
|---|---|
| Hosts, `AddSerginCore`, Keycloak, Local/Remote dispatch, gRPC | [docs/architecture/hosts.md](../docs/architecture/hosts.md) |
| Projects in a module, folders, naming, EF and SQL shapes | [docs/architecture/module-layout.md](../docs/architecture/module-layout.md) |
| Commands, queries, pipeline, permissions, validation | [docs/architecture/requests.md](../docs/architecture/requests.md) |
| Audit, soft delete, scope, row version | [docs/architecture/aggregate-features.md](../docs/architecture/aggregate-features.md) |
| Domain events and the outbox | [docs/architecture/events-and-outbox.md](../docs/architecture/events-and-outbox.md) |
| Background tasks and schedules | [docs/architecture/tasks.md](../docs/architecture/tasks.md) |
| Texts, cultures, translations | [docs/architecture/localization.md](../docs/architecture/localization.md) |
| Blazor pages, views, forms, lists | [docs/architecture/blazor-ui.md](../docs/architecture/blazor-ui.md) |
| Integration tests | [tests/Sergin.MeterMinder.IntegrationTests.All/CLAUDE.md](../tests/Sergin.MeterMinder.IntegrationTests.All/CLAUDE.md) |
| SharedKernel mechanics | `src/SharedKernel/.claude/CLAUDE.md` (a map; each project folder has its own CLAUDE.md) |
| Design decisions | `docs/superpowers/specs/` |

## Skills

- `/add-feature`: scaffold a command or query slice. Use it instead of writing the layout from memory.
- `/add-module`: scaffold a new module.

## graphify

`graphify-out/graph.json` is not committed. A fresh clone has no graph. Build it once:

```bash
graphify update .
python .claude/skills/graphify/scripts/graphify_repair.py
```

- When the graph exists, run `graphify query "<question>"` before you search raw files. Use `graphify path` and `graphify explain` for relationships.
- After you change code, run both commands above again. The repair script restores edges the extractor drops.
- Do not edit `.claude/skills/graphify/references/extraction-spec.md` lightly. A change invalidates the committed semantic cache and the next build costs about 510K tokens.

## Serena

Serena is an optional MCP server that answers from the C# language server. Its project notes are in `.serena/memories/`; on a conflict, this file and `docs/` win.

Use graphify to find where to look. Use Serena for exact answers about a symbol.

| Need | Tool |
|---|---|
| An unknown area, or how two things connect | graphify `query`, `path`, `explain` |
| References, implementations or the body of a known symbol | Serena `lsp.*`, without a graphify query first |
| Text keys, SQL, `.razor` markup, config | grep, after graphify when the area is unknown |

- Serena works on the checkout it was activated on, usually the main one. In a worktree, check its active project path first. If it is another checkout, do not use Serena: it reads and edits the wrong tree.
- The graph is a snapshot. For code changed since the last `graphify update .`, trust Serena or the file.
- After a Serena rename or delete, build the solution. Also grep `.razor` files for the old name.
