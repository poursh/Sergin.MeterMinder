# A configurable limit for background tasks

Status: approved 2026-12-25. Size: a small change (one setting in SharedKernel, tests and docs here).

## Intent

`Hosts.All` runs at most `Environment.ProcessorCount` task run items at once, of every module together. A COSEM request
task that waits for a busy gateway keeps its place for the whole wait, though it uses almost no CPU. With as many
waiting requests as cores, every other task stops: Sync, Read profile, and requests to direct meters.

Both engines have this limit. The in-process stand-in sets it itself. TickerQ's `MaxConcurrency` defaults to the core
count, holds a place across asynchronous waits, and is never set by Sergin.

## Goals

- One setting, `Sergin:Tasks:MaxConcurrentItems`, limits both engines. The default is 64.
- A value below 1 refuses start, with a message that names the key.
- Modules and task handlers do not change.

## Non-goals

- A guarantee that waiting tasks never fill the limit. 64 waiting requests still would. Operators start COSEM requests one
  meter at a time, so this is unlikely today. Look again if bulk COSEM requests are added.
- A limit across processes. Each host has its own.

## Approaches

| | Approach | Trade-off |
|---|---|---|
| A (chosen) | One higher limit, configurable. | Small. Enough waiting tasks can still fill it. |
| B | A trait for tasks that mostly wait, with their own places. | A guarantee, but a new trait, a second TickerQ function and more tests. |

A task giving up its place while it waits was dropped: TickerQ offers no way to do it.

## Design

- `TaskOptions.MaxConcurrentItems` (int, default 64), checked in `TaskOptions.Validate` like the other keys.
- `InProcessRunItemWorker` sizes its semaphore from the option. A retry still waits out its interval without a place.
- `AddSerginTickerQ` sets TickerQ's `MaxConcurrency` from the same key. It reads the key from configuration, because
  TickerQ is configured before options are bound. TickerQ throws its own error for a value below 1 at registration, before
  Sergin's check runs. So a value below 1 is passed on as 1, and Sergin's check then refuses start.

With TickerQ, a cron firing also takes a place for the moment it needs to create its run.

## Side effects

- A bulk Read profile runs up to 64 records at once, not one per core.
- More items at once means more short database calls: each running item writes a heartbeat every second. A waiting item
  holds no connection between calls. A test runs 64 items at once against a real Postgres.

## Tests

- The option: default 64, bound from configuration, 0 refused.
- In-process engine, limit 2: a third item starts only when a place is free.
- In-process engine, default limit: 63 waiting items do not stop another task.
- A host with the value 0 refuses start, with either engine, and names the key.
- TickerQ receives the configured value, and 64 when none is set.

## Delivery

SharedKernel PR first. Then a PR here: submodule pointer, tests, `docs/architecture/tasks.md`, and the "Known limit" note in
the Connector's CLAUDE.md.
