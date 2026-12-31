# Tasks

A task is a command that never runs inline. It starts, runs in the background as a tracked run, and runs as the user who started it.
A task can also run on a schedule (a cron, or once at a time) if it allows it.

Full mechanics: `src/SharedKernel/Sergin.SharedKernel.Application/CLAUDE.md`, "Tasks" (storage in `Sergin.SharedKernel.Infrastructure.Data.EFCore/CLAUDE.md`, UI in `Sergin.SharedKernel.Presentation.Blazor/CLAUDE.md`). Read it before you add a task.
Design: `docs/superpowers/specs/2026-11-20-task-commands-design.md`.

## Writing a task

- The record implements `ITaskCommand<TRoot, TId>` (one record; add `ISelectable` for several) or `ITaskCommand<TRoot>` (the whole collection in the run's scope).
- It returns no response and never takes an expected version.
- Traits go in one `Task(...)` block in its configuration. All optional:

| Trait | Default |
|---|---|
| `InactivityTimeout` | 5 minutes, at most 1 hour |
| `MaxDuration` | off |
| `NotCancelable()` | cancelable |
| `Schedulable()` | start now only |
| `OnePerRecord()` | several runs per record allowed |
| `Name(...)` | derived: `<schema>.<root>.<command>` in kebab case |

- The handler injects `ITaskProgress` and calls `ReportAsync(percent)` or `KeepAliveAsync()`. Each call resets the inactivity timeout.
- A silent task fails as `Tasks.TimedOut`. One past `MaxDuration` fails as `Tasks.MaxDurationExceeded`.
- Task names are pinned in `tests/.../Tasks/task-names.txt`. After a rename, keep the old name with `Name("<old>")`.

## Starting a task

- A page calls `ISerginDispatcher.StartTaskAsync(template, targets)`. It checks permissions and runs the validator per target before writing anything.
- Sending a task inline is refused (`Tasks.MustRunAsTask`).
- A collection task runs once at a time per scope (`Tasks.AlreadyRunning`).

## Opting a module in

- The `DbContext` implements `ITasksDbContext` and calls `ApplyTasks()`.
- Add `TaskScheduleAggregateFeatureConfiguration` to `AggregateFeatures`.
- Add a migration for `task_schedules`, `task_schedule_targets`, `task_runs`, `task_run_items` in the same PR.
- DeviceManagement is opted in (Read profile).
- DeviceCommunication is opted in: `dc.device-profile.sync-from-device-management` (collection, schedulable), and the three COSEM
  request tasks `dc.device-profile.read-cosem-object`, `dc.device-profile.write-cosem-object`,
  `dc.device-profile.send-cosem-request` (one device profile each; see `src/Modules/DeviceCommunication/CLAUDE.md`, "COSEM requests").
- A worker host that composes an opted-in module but runs no task must drop the task hosted services, as
  `Hosts.DeviceCommunication.Connector` does (`AddConnectorWorker()`): with no `ITaskEngine` the trigger rebuild refuses start.

## Engine

- `ITaskEngine` is TickerQ 10.5.1, in `Sergin.SharedKernel.Infrastructure.Tasks.TickerQ`.
- With `Sergin:Tasks:TickerQ:LicensePath` blank (default), the host uses an in-process stand-in. Start, Run now and Run once work. Cron schedules never fire.
- With a licence file, TickerQ runs. Never commit the licence.
  - `dotnet run`: set the path in user secrets.
  - Compose: put the file in `docker-compose/.files/tickerq/` and its name in `SERGIN_TICKERQ_LICENSE_FILE` in `docker-compose/.env`.
- `Sergin:Tasks:MaxConcurrentItems` (default 64, at least 1) limits the run items one host executes at once, of every module
  together, in both engines. A task that only waits keeps its place, so enough of them delay every other task.
  Before you raise it to near 100, raise the connection limits too: Npgsql's `Maximum Pool Size` and Postgres `max_connections`
  are both 100 by default, and items that end together each need a connection.
- Permission for the schedule UI and cancelling others' runs: `permission.sys.tasks.manage`.
- The Task runs page is `/sys/tasks/runs`.
