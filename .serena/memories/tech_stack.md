# Tech stack

- C#, `net10.0`, nullable enabled. SDK pinned in `global.json` (`rollForward: latestFeature`). Solution format is `.slnx`.
- UI: Blazor Server with MudBlazor. Auth: Keycloak (OIDC).
- Requests: MediatR 12.x, FluentValidation, ErrorOr.
- Data: EF Core with Npgsql for writes, Dapper raw SQL for query repositories, snake_case naming.
- Background tasks: TickerQ. DLMS: Gurux.DLMS. Telemetry: OpenTelemetry.
- Tests: xUnit 2, Testcontainers.PostgreSql.

## Build setup

- `Directory.Build.props`: every warning is an error, `AnalysisMode=All`, SonarAnalyzer, code style enforced in build.
- `Directory.Packages.props`: Central Package Management, alphabetical. A `PackageReference` never has a `Version` (NU1008).
- Both files also govern the submodules, which have no props files of their own. A new package in a submodule therefore needs its version added in this repo.
