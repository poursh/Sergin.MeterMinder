# Task Concurrency Limit Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Replace the core-count limit on background task items with `Sergin:Tasks:MaxConcurrentItems`, default 64, in both engines.

**Architecture:** `TaskOptions` owns the key and its check. The in-process worker reads the bound option. `AddSerginTickerQ` reads the same key from configuration and passes it to TickerQ's scheduler.

**Tech Stack:** .NET 10, TickerQ 10.5.1, xUnit, Testcontainers Postgres.

**Spec:** `docs/superpowers/specs/2026-12-25-task-concurrency-limit-design.md`

## Global Constraints

- Work in `.claude/worktrees/task-limit`. SharedKernel changes go on branch `feature/task-concurrency-limit` in `src/SharedKernel`.
- Key `Sergin:Tasks:MaxConcurrentItems`, default `64`, minimum `1`.
- Every warning is an error. No package version changes.
- Build through `Sergin.MeterMinder.slnx`. Never two builds at once. Build once, then test with `--no-build`.
- Commits carry the user's git identity only, with no co-author trailer. Ask the user before any push or PR.
- No host or simulator runs on Windows. This change needs no live check: the tests run both engines' setup and the in-process engine on a real Postgres.

## Review Focus

- `MaxConcurrentItems` of 0 or below with a TickerQ licence path: Sergin's message must name the key, not TickerQ's `ArgumentOutOfRangeException` (Task 2).
- 64 items at once on one connection pool: heartbeats and other tasks still get a connection (Task 1).
- A place must be free again after a task ends (Task 1).
- A host with no `Sergin:Tasks` section: both engines use 64 (Tasks 1 and 2).

---

### Task 1: The option and the in-process engine

**Files:**
- Modify: `src/SharedKernel/Sergin.SharedKernel.Application/Tasks/TaskOptions.cs`
- Modify: `src/SharedKernel/Sergin.SharedKernel.Infrastructure.Tasks.TickerQ/InProcessRunItemWorker.cs`
- Test: `tests/Sergin.MeterMinder.IntegrationTests.All/Tasks/TaskOptionsBindingTests.cs`
- Test (create): `tests/Sergin.MeterMinder.IntegrationTests.All/Tasks/InProcessConcurrencyTests.cs`

**Interfaces:**
- Produces: `public const int TaskOptions.DefaultMaxConcurrentItems = 64;` and `public int TaskOptions.MaxConcurrentItems { get; set; } = DefaultMaxConcurrentItems;`

- [ ] **Step 1: Add the property and constant only, with no check and no use of them**, so the tests compile.

- [ ] **Step 2: Write the failing tests**

In `TaskOptionsBindingTests`, `MaxConcurrentItems_IsBoundAndValidated`:

```csharp
Assert.Equal(64, Bind([]).MaxConcurrentItems);
Assert.Equal(8, Bind(new Dictionary<string, string?> { ["Sergin:Tasks:MaxConcurrentItems"] = "8" }).MaxConcurrentItems);
TaskOptions zero = Bind(new Dictionary<string, string?> { ["Sergin:Tasks:MaxConcurrentItems"] = "0" });
Assert.False(zero.Validate(out string failure));
Assert.Contains("Sergin:Tasks:MaxConcurrentItems", failure, StringComparison.Ordinal);
```

In `InProcessConcurrencyTests` (collection `IntegrationTestCollection`), each test builds a host with `TaskTestHost.Create(..., standInEngine: true)`, `ProbeGate`, and the `SlowProbeCommand` and `TouchProbeCommand` handlers and validators. One `StartTaskAsync` of `SlowProbeCommand` with N probes makes N items that wait on the gate. Release the gate on dispose.

- `Limit_HoldsTheNextItem_UntilAPlaceIsFree`: setting `2`, 3 slow items. Wait for `Gate.Entered == 2`; after 1 more second it is still 2 and one item is `Pending`. `Gate.Release()`; the run ends with `Succeeded == 3`.
- `DefaultLimit_WaitingItems_DoNotStopAnotherTask`: no setting, 63 slow items. Wait for `Gate.Entered == 63`. Start one `TouchProbeCommand`; its run completes while `Gate.Entered` is 63 and no slow item has finished. `Gate.Release()`; the slow run ends with `Succeeded == 63`.
- `ZeroLimit_RefusesStart`: setting `0`. `CreateClient()` throws `OptionsValidationException` whose message contains `Sergin:Tasks:MaxConcurrentItems`.

- [ ] **Step 3: Build, run them, see them fail**

Run: `dotnet build Sergin.MeterMinder.slnx`, then `dotnet test tests/Sergin.MeterMinder.IntegrationTests.All/Sergin.MeterMinder.IntegrationTests.All.csproj --no-build --filter "FullyQualifiedName~InProcessConcurrencyTests|FullyQualifiedName~TaskOptionsBindingTests"`
Expected: the new tests fail, because the limit is still the core count and 0 is accepted.
The two tests that count places depend on the machine: on one with 2 cores the first passes, on one with 64 or more the second does. Record the core count.

- [ ] **Step 4: Implement**

`Validate` refuses a value below 1 with `Sergin:Tasks:MaxConcurrentItems must be at least 1.`, built like the others. `InProcessRunItemWorker` takes `IOptions<TaskOptions>` and sizes `slots` from it. Correct its XML summary.

- [ ] **Step 5: Build, run the same filter, see it pass.**

- [ ] **Step 6: Commit** in SharedKernel (`Limit in-process task items by configuration, not core count`) and here (tests only).

### Task 2: TickerQ

**Files:**
- Modify: `src/SharedKernel/Sergin.SharedKernel.Infrastructure.Tasks.TickerQ/TickerQEngineExtensions.cs`
- Modify: `tests/Sergin.MeterMinder.IntegrationTests.All/Tasks/TickerQTestStore.cs`
- Test: `tests/Sergin.MeterMinder.IntegrationTests.All/Tasks/TickerQGateTests.cs`

**Interfaces:**
- Consumes: `TaskOptions.SectionName`, `TaskOptions.MaxConcurrentItems`, `TaskOptions.DefaultMaxConcurrentItems`.
- Produces: `TickerQTestStore.BareProvider(string connectionString, string licensePath, int? maxConcurrentItems = null)`.

- [ ] **Step 1: Write the failing tests** in `TickerQGateTests`

- `MaxConcurrentItems_ReachesTheScheduler`, a theory with `(null, 64)` and `(8, 8)`: `BareProvider(...).GetRequiredService<SchedulerOptionsBuilder>().MaxConcurrency` equals the expected value.
- `ZeroMaxConcurrentItems_FailsStart_NamingTheKey`: a host with a temporary licence file and the setting `0`. `CreateClient()` throws `OptionsValidationException` whose message contains `Sergin:Tasks:MaxConcurrentItems`.

- [ ] **Step 2: Build, run `FullyQualifiedName~TickerQGateTests`.** Expected: the theory fails with the core count. The zero test may pass already; it guards step 3.

- [ ] **Step 3: Implement** in `AddSerginTickerQ`: read the key from `serginSection.GetSection(TaskOptions.SectionName)`, falling back to the default, and call `tickerQ.ConfigureScheduler(scheduler => scheduler.MaxConcurrency = Math.Max(1, value))`. A comment says why a value below 1 is raised: Sergin's own check then refuses start and names the key.

- [ ] **Step 4: Build, run the same filter, see it pass.**

- [ ] **Step 5: Commit** in SharedKernel (`Give TickerQ the configured task limit`) and here (tests only).

### Task 3: Docs and full check

**Files:**
- Modify: `src/SharedKernel/Sergin.SharedKernel.Application/CLAUDE.md` (the `Options` line)
- Modify: `src/SharedKernel/Sergin.SharedKernel.Infrastructure.Tasks.TickerQ/CLAUDE.md` (the stand-in's limit, and TickerQ's)
- Modify: `docs/architecture/tasks.md` ("Engine")
- Modify: `src/Modules/Connector/CLAUDE.md` ("Known limit")

- [ ] **Step 1: Update the docs.** State the key, the default 64, that it is per host and covers every module, and that a waiting task keeps its place. The Connector note says that 64 waiting requests would still delay other tasks, and that the cure is a higher value.
- [ ] **Step 2: Check that no text still names the core count.** Run: `grep -rn "ProcessorCount" src docs/architecture --include=*.cs --include=*.md`. Expected: nothing.
- [ ] **Step 3: Full check.** Build with 0 warnings. Then run all four test projects with `--no-build`, `IntegrationTests.All` split by `FullyQualifiedName~.Connector.` and `FullyQualifiedName!~.Connector.`. Expected: 0 failed; only the TickerQ licence tests are skipped.
- [ ] **Step 4: Commit** in both repos. The commit here includes the submodule pointer. After the SharedKernel PR is merged, move the pointer to the merged commit before the PR here.
