# One Unfinished Run Per Record Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A record task that declares `OnePerRecord()` has at most one unfinished run item per record.

**Architecture:** Run items of such a task store the task name in `exclusive_key`, and a partial unique index over `(exclusive_key, target_id)` for unfinished statuses is the guarantee. `TaskRunStarter` asks which records are busy, creates their items as `Skipped` (or refuses the start), and retries when the index refuses a racing insert.

**Tech Stack:** .NET 10, EF Core, PostgreSQL, MediatR, FluentValidation, Blazor/MudBlazor, xUnit with Testcontainers.

**Spec:** `docs/superpowers/specs/2026-11-30-one-run-per-record-design.md`

## Global Constraints

- Paths below: `SK/` is `src/SharedKernel/` (a git submodule, its own repo). `Tests/` is `tests/Sergin.MeterMinder.IntegrationTests.All/`.
- Work in a git worktree of the host repo; run `git submodule update --init --recursive` inside it. Create branch `one-run-per-record` in both the host and `SK/`.
- Each commit step means: commit in `SK/` first (if it changed), then in the host (tests, host files, submodule pointer). Commit messages carry no attribution the repo's CLAUDE.md forbids ("Never add a `Co-Authored-By: Claude` trailer").
- Warnings are errors. A scaffolded migration needs a file-scoped namespace before it builds.
- `.razor` files are markup only.
- Every new text is declared with its English default, added to `Tests/Commands/Types/catalog-keys.txt`, and given an `fa` row in `docker-compose/.files/seed/dev-seed.sql`, in the task that declares it.
- Error code: `Tasks.AlreadyRunningOnRecord`, type Conflict. Texts: "{Task} is already running on {Target}." and "{Task} is already running on all {Count} selected records."
- Index: `ix_task_run_items_exclusive_unfinished` on `(exclusive_key, target_id)`, filter `exclusive_key IS NOT NULL AND status IN ('Pending', 'Running', 'Retrying')`.
- Snackbar: "Started for {Started} records. {Skipped} skipped: already running."
- Collection tasks, the schedule overlap rule, and action button states do not change.
- Test command: `dotnet test Tests/Sergin.MeterMinder.IntegrationTests.All.csproj --filter "FullyQualifiedName~<Class>"` (needs Docker; start Docker Desktop and wait for `docker info`).

## Review Focus

1. A busy meter in a bulk start of many: every free meter still runs, and no 500 or unique violation reaches the user (Task 4).
2. Two users start the same meter at the same moment: exactly one unfinished item exists afterwards (Task 4).
3. A worker dies mid-run: the record stays busy while recovery retries, and frees when the item ends (Task 2).
4. A run mixing skipped and failed or cancelled items: outcome, counts and the finished notification agree (Tasks 3 and 5).
5. A cron schedule whose records are all busy fires: history gets one run, no duplicate Skipped run and no warning log (Task 4).

---

### Task 1: Declaration

**Files:**
- Modify: `SK/Sergin.SharedKernel.Application/Commands/Configuration/TaskBuilder.cs`, `TaskSettings.cs`, `CommandConfigurationRegistry.cs` (`DefaultTask`, `TaskOf`, class summary)
- Test: `Tests/Tasks/TaskDeclarationTests.cs`

**Interfaces:**
- Produces: `TaskBuilder TaskBuilder.OnePerRecord()`; `TaskSettings(string Name, TimeSpan InactivityTimeout, TimeSpan? MaxDuration, bool Cancelable, bool Schedulable, bool OnePerRecord = false)`.

- [ ] **Step 1: Write failing tests**, in the style of the file's existing declaration and refusal tests:
  - `OnePerRecord_IsOffByDefault`: an unconfigured task and a configured one without the call have `Settings.OnePerRecord == false`.
  - `OnePerRecord_IsDeclared`: `Task(t => t.OnePerRecord())` on a record task gives `true`.
  - `OnePerRecord_OnACollectionTask_IsRefused`: building the registry throws `InvalidOperationException` whose message contains the configuration's full name, the request's full name and `OnePerRecord`.
- [ ] **Step 2: Run** `--filter "FullyQualifiedName~TaskDeclarationTests"`. Expected: build fails, `OnePerRecord` not defined.
- [ ] **Step 3: Implement.** `TaskOf` refuses when the declared flag is set and `requestType` implements `ITaskCommand<TRoot>` (the collection shape).
- [ ] **Step 4: Run** the same filter. Expected: PASS.
- [ ] **Step 5: Commit** `feat: declare OnePerRecord on a task`

---

### Task 2: Domain, storage and migration

**Files:**
- Modify: `SK/Sergin.SharedKernel.Domain/Tasks/TaskRunItem.cs`, `TaskRun.cs`
- Modify: `SK/Sergin.SharedKernel.Application/Tasks/ITaskStore.cs`
- Modify: `SK/Sergin.SharedKernel.Infrastructure.Data.EFCore/Tasks/TasksModelBuilderExtensions.cs`, `EfTaskStore.cs`
- Create: migration `AddExclusiveRunItems` in `src/Modules/DeviceManagement/Sergin.MeterMinder.DeviceManagement.Infrastructure.Data/Migrations/`
- Test: `Tests/Tasks/TaskModelTests.cs`, `DeviceManagementTasksModelTests.cs`, new `ExclusiveRunStoreTests.cs`

**Interfaces:**
- Produces:
  - `TaskRunItemStatus.Skipped` (last member).
  - `string? TaskRunItem.ExclusiveKey`; `TaskRunItem.Create(Guid runId, Guid? targetId, DateTime at, string? targetLabel = null, string? exclusiveKey = null)`.
  - `void TaskRunItem.MarkSkipped(string code, string description, DateTime at)`: status `Skipped`, error and `CompletedAtUtc` set.
  - `int TaskRun.Skipped` is taken by the factory `TaskRun.Skipped(...)`, so the property is `int TaskRun.SkippedCount`, column `skipped`, default 0.
  - `TaskRun.Complete(int succeeded, int failed, int cancelled, DateTime at, int skipped = 0)`.
  - `Task<IReadOnlyCollection<Guid>> ITaskStore.ListBusyTargetsAsync(string exclusiveKey, IReadOnlyCollection<Guid> targetIds, CancellationToken ct)`.
  - `StartedRunSave.RecordBusy`.

- [ ] **Step 1: Write failing tests.**
  - `TaskModelTests`: the index exists with the exact name, is unique, covers `ExclusiveKey, TargetId`, has the exact filter from Global Constraints; columns are `exclusive_key` and `skipped`.
  - `ExclusiveRunStoreTests` (host and schema reset as in `RunStartTests`; seed runs and items through `ITaskStore`):
    - `ListBusyTargets` theory over every status: `Pending`, `Running`, `Retrying` are returned; `Succeeded`, `Failed`, `Cancelled`, `Skipped` are not.
    - another key on the same target, and a null key, are not returned.
    - `TrySaveStartedRunAsync` for a second unfinished item with the same key and target answers `StartedRunSave.RecordBusy` and leaves one item.
    - `CompleteRunIfFinishedAsync` with items 1 Succeeded + 1 Skipped completes the run with `Succeeded == 1`, `SkippedCount == 1`.
    - a stale `Running` item relinked by `RelinkStaleRunItemAsync` (now `Retrying`) is still busy.
- [ ] **Step 2: Run** `--filter "FullyQualifiedName~ExclusiveRunStoreTests|FullyQualifiedName~TaskModelTests"`. Expected: build fails.
- [ ] **Step 3: Implement.** `ListBusyTargetsAsync` ignores scope (items carry none). `TrySaveStartedRunAsync` gets a third catch on SqlState `23505` with the new index constant, clearing the change tracker. `CompleteRunIfFinishedAsync` treats `Skipped` as finished and passes its count. In `RaiseFinishedAsync`, `total` becomes `run.Total`.
- [ ] **Step 4: Add the migration** (command in CLAUDE.md "EF Core migrations", name `AddExclusiveRunItems`), convert it to a file-scoped namespace, and check it only adds `task_run_items.exclusive_key`, `task_runs.skipped` and the index. Add the two columns and the index to `DeviceManagementTasksModelTests` in that file's style.
- [ ] **Step 5: Run** `--filter "FullyQualifiedName~Tasks"`. Expected: PASS.
- [ ] **Step 6: Commit** `feat: store exclusive and skipped run items`

---

### Task 3: Outcome rule and reads

**Files:**
- Modify: `SK/Sergin.SharedKernel.Application/Tasks/RunOutcome.cs`, `Queries/TaskResponses.cs`, `Activity/ActivityItem.cs`
- Modify: `SK/Sergin.SharedKernel.Infrastructure.Data.EFCore/Tasks/TaskQueries.cs` (`OutcomeSql`, `RunColumns`, runs list and activity SQL, row classes)
- Modify: `SK/Sergin.SharedKernel.Presentation.Blazor/Tasks/ActivityRows.cs` (passes the count; every `RunOutcomes.Of` caller)
- Test: `Tests/Tasks/RunOutcomeTests.cs`, `TaskRunsQueryTests.cs`, `ActivityDirectoryTests.cs`

**Interfaces:**
- Consumes: `TaskRun.SkippedCount`, `TaskRunItemStatus.Skipped`.
- Produces: `RunOutcomes.Of(TaskRunStatus status, int unfinished, int succeeded, int failed, int cancelled, int skipped)` (all required); `int Skipped = 0` as the last parameter of `TaskRunListItem`, `TaskRunsListItem`, `ActivityItem` and `ActivityRow`.

- [ ] **Step 1: Write failing tests.**
  - `RunOutcomeTests` rows `(status, unfinished, succeeded, failed, cancelled, skipped, expected)`, existing rows with `skipped` 0, plus:
    `(Completed,0,8,0,0,2,Succeeded)`, `(Completed,0,0,0,0,3,Skipped)`, `(Completed,0,0,1,0,2,Failed)`, `(Completed,0,1,1,0,1,PartlyFailed)`, `(Completed,0,0,0,1,2,Cancelled)`, `(Running,1,0,0,0,2,Running)`.
  - `TaskRunsQueryTests`: seed a completed all-skipped run and a 1 succeeded + 1 skipped run; filtering Status `Skipped` returns only the first, `Succeeded` includes only the second; each item's `Skipped` count is right and equals `RunOutcomes.Of`.
  - `ActivityDirectoryTests`: a completed run with `skipped == total` is not listed; a mixed one is, with `Skipped == 1`.
- [ ] **Step 2: Run** `--filter "FullyQualifiedName~RunOutcomeTests|FullyQualifiedName~TaskRunsQueryTests|FullyQualifiedName~ActivityDirectoryTests"`. Expected: FAIL.
- [ ] **Step 3: Implement.** The failed-zero branch becomes: cancelled > 0 gives `Cancelled`; else succeeded == 0 and skipped > 0 gives `Skipped`; else `Succeeded`. `OutcomeSql` mirrors it clause for clause. Activity SQL adds `AND NOT (r.status = 'Completed' AND r.total > 0 AND r.skipped = r.total)`. `EfTaskStore.RaiseFinishedAsync` passes `run.SkippedCount`.
- [ ] **Step 4: Run** the same filter. Expected: PASS.
- [ ] **Step 5: Commit** `feat: count skipped records in run outcomes`

---

### Task 4: Start paths

**Files:**
- Modify: `SK/Sergin.SharedKernel.Application/Tasks/TaskRunStarter.cs`, `TaskErrors.cs`, `TaskTexts.cs`, `TaskScheduleRunner.cs`, `Commands/StartTaskCommand.cs`, `Commands/RunTaskOnceCommand.cs`, `Commands/RunTaskScheduleNowCommand.cs`
- Modify: `Tests/Tasks/TaskTestTypes.cs`, `TaskTestHost.cs` (probe configuration list), catalog keys, dev seed
- Test: new `Tests/Tasks/ExclusiveTaskTests.cs`

**Interfaces:**
- Consumes: Task 1 and 2 members.
- Produces:
  - `internal sealed record StartedRun(Guid RunId, int Skipped)`; `TaskRunStarter.StartAsync` returns `Task<ErrorOr<StartedRun>>`.
  - `TaskRunStartedResponse(TaskRunRef Run, int Skipped = 0)`. `TaskScheduleRunStartedResponse` is unchanged.
  - `TaskErrors.AlreadyRunningOnRecordCode` and `Error AlreadyRunningOnRecord(string taskLabel, string target, int count)` (`count == 1` uses `{Target}`, else `{Count}`).
  - `TaskTexts.AlreadyRunningOnRecord`, `AlreadyRunningOnRecords`, `SkippedAlreadyRunning` ("Skipped: already running on this record.", the skipped item's stored description).
  - Test probe `ExclusiveProbeCommand(ScheduleProbeId Id, string Note) : ITaskCommand<ScheduleProbe, ScheduleProbeId>, ISelectable`, permission `Touch`, `Task(t => t.Schedulable().OnePerRecord().Name("tst.probes.exclusive"))`, handled like `SlowProbeCommand`.

- [ ] **Step 1: Write failing tests** in `ExclusiveTaskTests` (fake engine; an undrained item stays busy):

| Test | Asserts |
|---|---|
| `SecondStart_OnABusyRecord_IsRefused_AndWritesNothing` | code `Tasks.AlreadyRunningOnRecord`, type Conflict, description "… is already running on {label}."; still 1 run, 1 queued item |
| `Start_OnAnotherRecord_Runs` | success, `Skipped == 0` |
| `Start_ByAnotherUserInAnotherScope_IsRefused` | same code |
| `AnotherTask_OnTheSameRecord_Runs` and `ATaskWithoutTheSetting_Overlaps` | both succeed |
| `Start_AfterTheItemEnds_Runs` | theory: drained success, handler failure, cancelled run |
| `BulkStart_SkipsBusyRecords` | 3 records, 1 busy: `Skipped == 1`, 3 items, 1 `Skipped` with the code and description, 2 queued; after drain `Succeeded == 2`, `SkippedCount == 1` |
| `BulkStart_AllBusy_IsRefused` | text "… on all 2 selected records."; nothing written |
| `RunOnce_AllBusy_IsRefused` | nothing written |
| `RunNow_AllBusy_SavesOneSkippedRun_AndAnswersTheRefusal` | exactly one new run, completed, all items `Skipped`, nothing queued, error code |
| `CronFire_AllBusy_SavesOneSkippedRun` | same, and no warning log from `TaskScheduleRunner` |
| `LostRace_SavesTheBusyRecordAsSkipped` | `ITaskStoreResolver` replaced by a `DispatchProxy` wrapper whose first `ListBusyTargetsAsync` answers empty; bulk start of 1 busy + 1 free succeeds with `Skipped == 1` |
| `ConcurrentStarts_LeaveOneUnfinishedItem` | 8 parallel starts on one record: exactly 1 success, 7 refusals with the code, 1 unfinished item |
| `EngineFailure_LeavesSkippedItems` | `FailNextCall`: the pending item is `Failed`, the skipped one stays `Skipped` |

- [ ] **Step 2: Run** `--filter "FullyQualifiedName~ExclusiveTaskTests"`. Expected: FAIL.
- [ ] **Step 3: Implement `TaskRunStarter.StartAsync`.** The collection check stays first. Then at most 3 attempts:

```text
busy = task.OnePerRecord ? store.ListBusyTargetsAsync(command.Name, targetIds) : none
if all targets busy and trigger is Manual or Once: return refusal
build run and items (exclusiveKey = command.Name when OnePerRecord); MarkSkipped the busy ones
if no Pending item: run.Complete(0, 0, 0, now, skippedCount)
save with TrySaveStartedRunAsync when ScheduleId, collection or OnePerRecord; else SaveAsync
RecordBusy: next attempt.  ScheduleRunning / CollectionRunning: as today
after 3 lost saves: return refusal
```

  Only `Pending` items are enqueued, and the engine-failure path fails only unqueued `Pending` items. When every item was skipped (`ScheduleNow`, `Schedule`): publish `RunChanged`, then return the refusal. `{Target}` is the stored label, else the id; `{Task}` comes from `ITaskLabels` as in `AlreadyRunningAsync`. `TaskScheduleRunner` treats the new code as already recorded: no log, no second run. `RunTaskScheduleNowCommandHandler` needs only the new return type.
- [ ] **Step 4: Run** `--filter "FullyQualifiedName~Tasks|FullyQualifiedName~Localization"`. Expected: PASS.
- [ ] **Step 5: Commit** `feat: skip or refuse a start on a busy record`

---

### Task 5: Screens and notifications

**Files:**
- Modify: `SK/Sergin.SharedKernel.Application/Tasks/TaskNotifications.cs`, `TaskTexts.cs`; `SK/…EFCore/Tasks/EfTaskStore.cs` (`RaiseFinishedAsync`)
- Modify in `SK/Sergin.SharedKernel.Presentation.Blazor/`: `Localizations/ShellTexts.cs`, `Aggregates/Views/Parts/GeneratedTaskForm.razor.cs` (`GeneratedTaskStarts`), `GeneratedListBody.razor.cs`, `Tasks/TaskUiTexts.cs`, `Tasks/TaskUiFormat.cs`, `Tasks/Runs/TaskRunRows.cs`, `Tasks/SerginRunStatus.razor.cs`, `Tasks/Runs/SerginTaskRunsView.razor`, `Tasks/SerginTaskRunsDialog.razor`, `Tasks/SerginTaskSchedulesSection.razor`, `Layout/SerginAppBarPanel.razor.cs`
- Modify: catalog keys, dev seed (the `fa` rows must include every new `notifications` text)
- Test: `Tests/Tasks/TaskNotificationRuleTests.cs`, `TaskNotificationStoreTests.cs`, `TaskUiTests.cs`, `Tests/Shell/AppBarPanelRenderingTests.cs`

**Interfaces:**
- Consumes: `Skipped` counts (Task 3), `TaskRunStartedResponse.Skipped` (Task 4).
- Produces:
  - `TaskNotifications.KindFor(TaskRunTrigger trigger, RunOutcome outcome, int skipped = 0)`; kinds `sys.task.succeeded-skipped`, `sys.task.partly-failed-skipped`, `sys.task.failed-skipped`, `sys.task.cancelled-skipped`, same titles, bodies = the existing body plus " {Skipped} skipped: already running.", argument `Skipped`.
  - `GeneratedTaskStarts.Notify(…, int targets, int skipped)`.
  - `TaskRunRows.Summary(localizer, formatter, succeeded, total, failed, cancelled, skipped)`; `[Parameter] int SerginRunStatus.Skipped`.
  - Texts: `ShellTexts.CommandActions.TaskStartedSkipped` (Global Constraints wording); `TaskUiTexts.Runs.ItemSkipped` "Skipped"; `TaskUiTexts.RunList.SummaryWithSkipped` "{Succeeded} of {Total} succeeded, {Failed} failed, {Skipped} skipped"; `SummaryWithCancelledAndSkipped` "{Succeeded} of {Total} succeeded, {Failed} failed, {Cancelled} cancelled, {Skipped} skipped"; `TaskUiTexts.Activity.FinishedSucceededSkipped` "{Command} finished for {Done} of {Total} records; {Skipped} skipped: already running."

- [ ] **Step 1: Write failing tests.**
  - Rule: `(Manual, Succeeded, 1)` gives `sys.task.succeeded-skipped`; each other outcome likewise; `(Schedule, Succeeded, 1)` and `(Manual, Skipped, 2)` give null.
  - Store: a Manual run of 2 succeeded + 1 skipped raises `sys.task.succeeded-skipped` with `Skipped` "1" and `Target` "3".
  - UI: summary text for each of the four count combinations; a `Skipped` item renders status "Skipped" and its reason in the run items table; a bulk start with one busy record shows the snackbar "Started for 2 records. 1 skipped: already running."
  - Panel: a run finishing with 2 succeeded + 1 skipped raises the `FinishedSucceededSkipped` text.
- [ ] **Step 2: Run** `--filter "FullyQualifiedName~TaskNotification|FullyQualifiedName~TaskUiTests|FullyQualifiedName~AppBarPanel"`. Expected: FAIL.
- [ ] **Step 3: Implement.** `ItemStatusText` maps `Skipped` to `ItemSkipped` (its default arm is "Failed", so the arm is required). The three `SerginRunStatus` usages pass `Skipped`. Progress bars need no change: skipped items are not unfinished.
- [ ] **Step 4: Run** `--filter "FullyQualifiedName~Tasks|FullyQualifiedName~Shell|FullyQualifiedName~Localization|FullyQualifiedName~Notifications"`. Expected: PASS.
- [ ] **Step 5: Commit** `feat: show skipped records`

---

### Task 6: Read profile, documentation and full check

**Files:**
- Modify: `src/Modules/DeviceManagement/Sergin.MeterMinder.DeviceManagement.Application.Configurations/Devices/Commands/ReadProfile/ReadDeviceProfileCommandConfiguration.cs`
- Modify: `SK/.claude/CLAUDE.md` (Tasks section), `.claude/CLAUDE.md` (Tasks bullet, migration list), `src/Modules/DeviceManagement/CLAUDE.md`
- Test: `Tests/Tasks/DeviceScheduleUiTests.cs`

**Interfaces:**
- Consumes: `OnePerRecord()`.

- [ ] **Step 1: Write the failing test** `ReadProfile_OnABusyDevice_IsRefused`: in that file's host setup, start `ReadDeviceProfileCommand` twice on one device with the item left unfinished; the second answers `Tasks.AlreadyRunningOnRecord`.
- [ ] **Step 2: Run** `--filter "FullyQualifiedName~ReadProfile_OnABusyDevice"`. Expected: FAIL, second start succeeds.
- [ ] **Step 3: Add `.OnePerRecord()`** to the configuration's `Task(...)` block.
- [ ] **Step 4: Update the three CLAUDE.md files** with the rule, the column and index, the `Skipped` status, the new error and the migration name.
- [ ] **Step 5: Verify.** Run `dotnet build Sergin.MeterMinder.slnx` (0 warnings, 0 errors), then `dotnet test Tests/Sergin.MeterMinder.IntegrationTests.All.csproj` and `dotnet test tests/Sergin.Administration.UserAccess.UnitTests/Sergin.Administration.UserAccess.UnitTests.csproj` (all pass). Then `graphify update .` and `python .claude/skills/graphify/scripts/graphify_repair.py`.
- [ ] **Step 6: Commit** `feat: allow one unfinished profile read per device`

Pull requests (SharedKernel first, then host) are opened only when the user asks.
