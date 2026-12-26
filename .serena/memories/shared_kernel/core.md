# SharedKernel

Map: `src/SharedKernel/.claude/CLAUDE.md`. Main project folders have their own `CLAUDE.md`; read the one for the project being changed.

- Stable API used by every module. A breaking change means a submodule bump and a retest of every consumer.
- `Sergin.SharedKernel.Domain` has no project dependencies. `Permission` lives there on purpose; do not move it to Application.
- `sys` is the reserved platform schema; no module may use it.
- `Ardalis.GuardClauses` is imported globally, but only SharedKernel's own primitives call it.

## Platform features span projects

- Contracts and policy: `.Application`. Persistence, interceptors, outbox storage: `.Infrastructure.Data.EFCore`. Startup guards and relay: `.Hosts`. Dispatcher, shell, generated views: `.Presentation.Blazor`.
- Modules plug in through `ISerginModule`, `ISerginWebApiModule`, `ISerginWebUiModule` in `.Modules`.
- Guides: requests and pipeline `docs/architecture/requests.md`; audit, soft delete, scope, version `aggregate-features.md`; outbox `events-and-outbox.md`; tasks `tasks.md`; texts `localization.md`; pages `blazor-ui.md`.
