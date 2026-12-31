# Hosts

Composition and authentication: [docs/architecture/hosts.md](../../docs/architecture/hosts.md).

## Hosts.All

- The host references each module twice: the composition root and the `.Presentation.Blazor` RCL. Keep both. Without the RCL reference, static assets return 404.
- `App.razor` is the root component. `Routes.razor` reads `SerginUiModuleCatalog` for `AdditionalAssemblies`.
- The site root `/` belongs to the shell. Do not declare `@page "/"` in the host. Choose the home component with `configureHome: home => home.UseComponent<T>()`. This host uses `Components/MeterMinderHome.razor`.
- Product copy goes in `Components/MeterMinderTexts.cs` (`meter-minder.home.*`). Never put it in SharedKernel's `SerginWelcome`.
- `UseComponent<T>` needs a parameterless component. Blazor creates components with `Activator.CreateInstance`.

Settings in `appsettings.json`:

| Key | Meaning | On a bad value |
|---|---|---|
| `Sergin:ApplicationName` | Title in the app bar. Default `Sergin Application`. | Blank fails start. |
| `Sergin:TimeZone` | Fallback zone before the browser's zone is known. Default `UTC`. IANA or Windows id. | Unknown id fails start. |
| `Sergin:Auth:Mode` | `DevUser` or `Keycloak`. | `DevUser` outside Development fails start. |
| `Sergin:DevUser:*` | The one user in `DevUser` mode. | Fails start naming the key. |
| `Sergin:ConnectionStrings:Database` | Not committed. From env var `Sergin__ConnectionStrings__Database` or user secrets. | |
| `Sergin:Tasks:TickerQ:LicensePath` | Blank uses the in-process stand-in engine. See [tasks.md](../../docs/architecture/tasks.md). | |

`ASPNETCORE_ENVIRONMENT=Development` stays set in Compose because migrations run at start only in Development.

## Hosts.DeviceCommunication.Connector

See its `README.md` and `src/Modules/DeviceCommunication/CLAUDE.md`.

- Never migrates. `ConnectorSchemaCheck` stops start when `dc.device_profile` or its `password` column is missing.
- In Development, `Sergin:Connector:DevSeed` creates FID2 model profiles with the test keys and the Ready device profiles of the simulated fleet: 200 direct meters and 20 DCUs with 40 meters each.
