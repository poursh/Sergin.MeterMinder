# Integration tests (Hosts.All)

Real host, real Postgres (Testcontainers `postgres:17`). No mocks. Needs Docker running.

```bash
dotnet test tests/Sergin.MeterMinder.IntegrationTests.All/Sergin.MeterMinder.IntegrationTests.All.csproj
```

## Fixture

- Every class shares one `SerginWebApiFactory<Program>` through `[Collection(nameof(IntegrationTestCollection))]`. Do not create a factory per class.
- Inject it through the primary constructor. Call `factory.CreateClient()` to request pages.
- The factory lives in the SharedKernel submodule (`Sergin.SharedKernel.IntegrationTests`). Despite its name it works for the Blazor host.
- It sets `Sergin__ConnectionStrings__Database` before the host builds.
- The project SDK is `Microsoft.NET.Sdk.Razor` because some tests use routable test pages.

## Writing a test

- Send commands through `ISerginDispatcher`, the way a page does. Not over HTTP: there is no API host.
- Resolve the dispatcher from a scope: `using var scope = factory.Services.CreateScope();`. Resolving from `factory.Services` throws.
- The dispatcher opens a new scope per send, so a read really goes to Postgres.
- Plainest example to copy: `Users/CreateAndGetUserTests.cs`.
- Scoped RBAC trees: build a fresh one per test with `RbacScenario`.
- A guarded command: send it with `VersionedDispatch.SendAt…VersionAsync`.
- A test-only configuration: `services.AddSingleton(ModuleConfigurationSource.FromTypes(typeof(X)))`.
- **Isolation**: never raise an audience notification to the real Root scope or outside your own `RbacScenario` tree. It would change other tests' counts.

## Pin files

Some tests compare against a committed list. Update the list on purpose when you change the thing it pins.

| File | Pins |
|---|---|
| `Commands/Types/catalog-keys.txt` | every text catalog key |
| `Commands/Types/MigrationPinTests` | the forty-four version-guarded commands |
| `Tasks/task-names.txt` | every task name |

## Folders

| Folder | Covers |
|---|---|
| `Aggregates/` | aggregate feature registry, generated views, view guards, generated pages per aggregate |
| `Audit/` | audit columns and stamps |
| `Authentication/` | user context from claims, dispatcher identity, external user provisioning, auth options |
| `Authorization/` | scoped RBAC acceptance, current scope, scope picker |
| `Commands/` | command configurations, command types and their guards |
| `Concurrency/` | row version, 428/412, `If-Match`/`ETag` |
| `DeviceCommunication/` | Device Communication module against Postgres |
| `Devices/`, `Manufacturers/`, `Updates/`, `Users/` | feature slices end to end |
| `Domain/` | value object guard (no database) |
| `Events/` | domain events, outbox relay, transport seam |
| `Lists/` | list SQL (no database), list queries, bulk actions |
| `Localization/` | catalog, cultures, RTL, field-text guard, pseudo-locale sweep |
| `Notifications/` | notification center |
| `Permissions/` | permission definitions and catalogue |
| `Scoping/` | scoped devices and record scope check |
| `Shell/` | rendering: nav, breadcrumbs, page types, app bar panel, home slot |
| `SoftDelete/` | soft delete columns and interceptor |
| `Tasks/` | task commands, runs, schedules, engines, Task runs page |
| `Validation/` | validator discovery, rendering, repository rules, form validator |

TickerQ end-to-end tests skip unless `SERGIN_TICKERQ_LICENSE` names a licence file.

## Other test projects

- `tests/Sergin.MeterMinder.DeviceCommunication.IntegrationTests`: listener and simulator on loopback. No Docker. Uses an in-memory `IDeviceDirectory`.
- `tests/Sergin.Administration.UserAccess.UnitTests`: scoped RBAC domain rules, one test per rule. No database.

## One host per test project

Each host ends `Program.cs` with `public partial class Program;` in the global namespace. Two hosts in one test project would clash (`CS0433`). A second host gets its own test project.
