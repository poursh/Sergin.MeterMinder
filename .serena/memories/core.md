# Core

.NET 10 modular monolith: Head-End System (HES) for smart electricity, gas and water meters. DDD, Clean Architecture, one vertical slice per feature, PostgreSQL.

The repo's own docs are the source of truth. These memories are a thin index; on any conflict the docs win.
Entry point: `.claude/CLAUDE.md` (rules, commands, topic table). Topic guides: `docs/architecture/*.md`. Design decisions: `docs/superpowers/specs/`.

## Source map

- `src/Hosts/`: `Hosts.All` (Blazor Server UI, all modules, runs migrations), `Hosts.DeviceCommunication.Connector` (worker, Device Communication module only, never migrates).
- `src/Modules/`: business modules, one DB schema each. `src/Modules/Administration/` holds three submodules.
- `src/SharedKernel/`: submodule, building blocks for every module and host.
- `src/Libraries/Dlms/`: submodule, DLMS library.
- `tools/Sergin.MeterMinder.DeviceSimulator`: simulated device fleet for the Connector.
- `tests/`: integration and unit tests. `docker-compose/`: dev stack, seed data, reset script.

## Invariants

- Five git submodules: SharedKernel, UserAccess, Settings, Notifications, Dlms. Each has its own repo and PR; none builds alone. Always build through `Sergin.MeterMinder.slnx`.
- WebApi endpoints and gRPC projects compile but no host runs them. Keep them working; they are not dead code.
- `DeviceIntenralId` and the SharedKernel projects `Sergin.SharedKernel.Infrastracture.*` are misspelled on purpose. Do not rename.
- Multi-file work goes in a git worktree. Serena is bound to the checkout it was activated on: check the active project path before any Serena edit, or the edit lands in the wrong tree.

## Further memories

- Versions, pinned SDK, package and build-rule setup: `mem:tech_stack`
- Build, run, test, migration and Windows-specific commands: `mem:suggested_commands`
- Code rules that analyzers, host start or review enforce: `mem:conventions`
- Checks to run before calling a change done, live-check and git rules: `mem:task_completion`
- Platform base types, pipeline, generated views, and where each platform feature lives: `mem:shared_kernel/core`
- Devices, gateways (DCUs), manufacturers, models, firmware versions: `mem:device_management/core`
- Connection and device profiles, meter listeners, manufacturer integrations: `mem:device-communication/core`
- Users, scopes, roles, permission checks, translations, notifications: `mem:administration/core`
