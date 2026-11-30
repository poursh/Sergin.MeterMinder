# One unfinished run per record: design

Date: 2026-11-30. Status: approved.

## Intent

A user can start Read profile on a meter while a Read profile run item for that meter is still unfinished. Both
run, and both talk to the same physical meter. A task must be able to declare that one record takes one unfinished
run of it at a time.

## Goals

- Each record task (`ITaskCommand<TRoot, TId>`) chooses whether it allows this overlap.
- The rule holds on every start path and under concurrent starts.
- A bulk start runs the free records and shows the busy ones.

## Non-goals

- Collection tasks. They keep their existing rule (one Running run per task and scope).
- Blocking different tasks from running on the same record.
- Queueing a refused start to run later.
- Comparing arguments. Two starts with different arguments on one record still conflict.
- Changing the saved-schedule overlap rule (`ix_task_runs_schedule_id_running`).

## Rules

| Rule | Decision |
|---|---|
| Declaration | Opt-in: `Task(task => task.OnePerRecord())`. Default is unchanged behavior. |
| Where allowed | Record tasks only. On a collection task, host start is refused and names the configuration. |
| Key | Task name and record id. User, scope and arguments do not matter. |
| Busy | A run item with that key is `Pending`, `Running` or `Retrying`. |
| Free | The item ends: `Succeeded`, `Failed`, `Cancelled` or `Skipped`. A timeout ends it as `Failed`. |
| First user | `ReadDeviceProfileCommand` declares `OnePerRecord()`. |

A cancel-requested item that is still running stays busy until it ends. A lost item stays busy until the recovery
re-sends it and it ends. No new expiry is added.

## Behavior by start path

"All busy" includes a start over one record that is busy.

| Start | Some records busy | All records busy |
|---|---|---|
| Start now (`Manual`) | Run starts. Busy items are `Skipped`. | Refused, no run saved. |
| Run once (`Once`) | Same. | Refused, no run saved. |
| Run now (`ScheduleNow`) | Same. | Run saved with every item `Skipped`; the call answers the refusal, as it does for an overlap today. |
| Cron fire (`Schedule`) | Same. | Run saved with every item `Skipped`. History shows why nothing ran. |

- New error `Tasks.AlreadyRunningOnRecord`, type Conflict. One record: "{Task} is already running on {Target}."
  Several records: "{Task} is already running on all {Count} selected records." `{Task}` and `{Target}` follow
  `TaskRunStarter.AlreadyRunningAsync` and the stored target label (the record id when there is no label).
- `Tasks.AlreadyRunning` (collection) is not reused: its text names a scope.
- The refusal says nothing about the other run (no user, no scope).
- Argument and permission checks run first, unchanged. A busy record the caller may not act on is still refused by
  `TaskArgumentCheck`.

## Approaches

| Approach | Trade-off | Result |
|---|---|---|
| Partial unique index on run items | Migration per opted-in module, retry logic in the starter. The database guarantees the rule on every path. | **Chosen** |
| Advisory lock, then check | No new column. Holds only if every insert path takes the lock; up to 1000 locks per bulk start. | Rejected |
| Check before insert only | Smallest. Two simultaneous starts both run. | Rejected |
| Check when the worker claims the item | The user gets no refusal at start. | Rejected |

## Design

### Declaration (`Sergin.SharedKernel.Application`)

- `TaskBuilder.OnePerRecord()`; `TaskSettings` gains `bool OnePerRecord`.
- `CommandConfigurationRegistry` refuses it for a collection task, beside the timeout checks.

### Storage

- `TaskRunItem.ExclusiveKey` (`string?`): the task name when the task declares `OnePerRecord()`, else null. Set at
  creation, never changed.
- `ApplyTasks()`: column `task_run_items.exclusive_key` and a unique index `ix_task_run_items_exclusive_unfinished`
  on `(exclusive_key, target_id)`, filtered to
  `exclusive_key IS NOT NULL AND status IN ('Pending', 'Running', 'Retrying')`.
- `TaskRunItemStatus.Skipped` (stored as its name), created with `ErrorCode` `Tasks.AlreadyRunningOnRecord` and
  `CompletedAtUtc` set. It is never enqueued.
- `task_runs.skipped` integer, default 0, written by `Complete(...)`.
- `ITaskStore`: a query answering which of the given record ids are busy for a task name (not scope filtered), and
  `StartedRunSave.RecordBusy` from `TrySaveStartedRunAsync` for the new index.
- Migration in `dm`, the only opted-in module. Items that exist before the migration keep a null key and are
  ignored by the rule.

### Start (`TaskRunStarter`)

1. For an `OnePerRecord` task, query the busy records.
2. Apply the table above: refuse, or build the run with busy items already `Skipped`.
3. Save through `TrySaveStartedRunAsync` (also for runs with no schedule). On `RecordBusy` the pending changes are
   discarded; repeat from step 1. After 3 lost saves, answer `Tasks.AlreadyRunningOnRecord`.
4. Enqueue only `Pending` items. The engine-failure path fails only unqueued `Pending` items.
5. A run with no `Pending` item is completed at once, then notified as any finished run.

The schedule overlap and collection rules are checked as today and take precedence. `TaskScheduleRunner` and
`RunTaskScheduleNowCommandHandler` must not log or record a second Skipped run for a run the starter already saved.
The fire of a task that is no longer schedulable is unchanged.

### Completion and outcome

- `CompleteRunIfFinishedAsync` treats `Skipped` as finished and counts it.
- `RunOutcomes.Of` takes the skipped count: failures decide first (as today), then any cancelled item gives
  `Cancelled`, then no success with skipped items gives `Skipped`, else `Succeeded`.
- The SQL form of the same rule in `TaskQueries` (status filter and sort) changes with it.
- `TaskNotifications.KindFor` already raises nothing for `Skipped`.

### Screens and texts

- Start response carries the skipped count. The "started" snackbar says "Started for {Started} records.
  {Skipped} skipped: already running." when it is above zero.
- Run items table: item status "Skipped" with the reason.
- Run summaries (activity panel, Task runs page, runs dialog, schedules section, finished notification) show the
  skipped count when above zero, as they do for cancelled. Progress bars count skipped items as done.
- The app bar panel does not list a run whose items were all skipped.
- Task action buttons are unchanged. The server refusal is the guard.
- New texts are declared with English defaults; `fa` rows go into `dev-seed.sql`; pinned catalog keys are updated.

## Tests (`tests/.../Tasks/`, test-first)

- Declaration: default off; refused on a collection task.
- Second start on a busy record is refused and saves nothing; another record starts; another task on the same
  record starts; a task without the setting overlaps as before.
- Busy in each of `Pending`, `Running`, `Retrying`; free after each final status.
- Another user and another scope are refused.
- Bulk start: busy items `Skipped`, only the others enqueued, run completes with the right counts and outcome.
- Cron fire and Run now with all records busy; Run once refusal.
- Lost race: the index refuses the insert and the retry saves the item as `Skipped`.
- Engine failure leaves `Skipped` items as they are.
- `RunOutcomes` combinations, SQL status filter included.

## Left to the builder

Exact text keys and wording beyond the sentences above, query shapes, and how the skipped count is laid out in each
summary.

## Delivery

Two pull requests: `Sergin.SharedKernel` (mechanism and screens), then this repo (submodule pointer, `dm`
migration, Read profile configuration, seed texts, tests, CLAUDE.md updates).
