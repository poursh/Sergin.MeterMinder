# Suggested commands

Run from the repo root.

- Submodules, after a plain clone and in every new worktree: `git submodule update --init --recursive`
- Long paths on Windows, once before cloning: `git config --global core.longpaths true`
- Build: `dotnet build Sergin.MeterMinder.slnx`
- Full dev stack: `docker compose -f docker-compose/docker-compose.yml up --build`. Stop with `down`, never `down -v`.
- UI only: `dotnet run --project src/Hosts/Sergin.MeterMinder.Hosts.All` (http://localhost:5002). Not for live checks, see `mem:task_completion`.
- Integration tests, needs Docker: `dotnet test tests/Sergin.MeterMinder.IntegrationTests.All/Sergin.MeterMinder.IntegrationTests.All.csproj`
- Device Communication tests, no Docker: `dotnet test tests/Sergin.MeterMinder.DeviceCommunication.IntegrationTests/Sergin.MeterMinder.DeviceCommunication.IntegrationTests.csproj`
- UserAccess unit tests, no Docker: `dotnet test tests/Sergin.Administration.UserAccess.UnitTests/Sergin.Administration.UserAccess.UnitTests.csproj`
- DLMS tests, no Docker: `dotnet test src/Libraries/Dlms/Sergin.Dlms.Tests/Sergin.Dlms.Tests.csproj`
- Text search that must cover submodules: `git grep --recurse-submodules <pattern>`. Plain `git grep` skips them.
- EF migration arguments: `docs/architecture/module-layout.md`, section Migrations.
- Dev seed, Keycloak, database reset: `docker-compose/CLAUDE.md`.
- Shells: PowerShell is primary, Git Bash is available.
