# Cleanup after firmware object lists Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [x]`) syntax for tracking.

**Goal:** Turn duplicate-key saves into a Conflict refusal in every module, require the COSEM read right on the four COSEM read queries, and fix five UI flaws from step 3.

**Architecture:** SharedKernel gains a `UniqueKeyConflictException` thrown by `SerginDbContext` and a pipeline behaviour that turns it into `Error.Conflict`, mirroring the version-clash path. The Connector's COSEM read queries reuse the scope checks writes already use. The UI fixes stay in the Connector's Blazor project and the firmware object list validators.

**Tech Stack:** .NET 10, MediatR pipeline via `ISerginDispatcher`, FluentValidation, EF Core + Npgsql, Blazor Server + MudBlazor, xUnit (PG project needs Docker).

**Spec:** `docs/superpowers/specs/2026-12-22-cleanup-after-object-lists-design.md`

## Global Constraints

- Every warning is an error (`AnalysisMode=All`, SonarAnalyzer, nullable). Build `dotnet build Sergin.MeterMinder.slnx` with 0 warnings.
- SharedKernel changes are committed inside `src/SharedKernel` on branch `feature/unique-key-conflict`; the MeterMinder branch is `feature/cleanup-after-object-lists`. SharedKernel PR first, then the pointer bump.
- Never add a `Co-Authored-By` trailer. Commit under the user's git identity. Do not push.
- Error text, verbatim: code `General.UniqueKeyTaken`, type Conflict, title "Saved meanwhile", detail "Someone saved the same value meanwhile. Reload and try again."
- Count texts, verbatim: "Objects: {Count}", "Devices expecting: {Count}", "Differ: {Count}". Promote reason, verbatim: "Already matches the list".
- Every new or changed text key goes into `tests/Sergin.MeterMinder.IntegrationTests.All/Commands/Types/catalog-keys.txt` (ordinal order) and gets an `fa` row in `docker-compose/.files/seed/dev-seed.sql` whose last column is the new English default.
- No key, constraint name or value in any text a person sees, and no new log line that names one (EF Core's own failure logs already include the Postgres message).
- `.razor` holds markup only. Blazor injects `ISerginDispatcher`. Panels stay `MudPaper Outlined="true" Elevation="0"`.
- Do not use the user's `Sergin_DB` or compose stack; tests use their own containers.

## Decisions

- D1. The new behaviour is `UniqueKeyConflictPipelineBehavior<TRequest, TResponse>` (`where TRequest : IBaseCommand`), registered right after `ExpectedVersionPipelineBehavior`, so it wraps validation and the handler.
- D2. The errors class is `UniqueKeyErrors` with `Taken` and `IsTaken(Error)`, beside `VersionErrors`.
- D3. `UniqueKeyConflictException` carries `ConstraintName` (nullable). The two existing catches filter on it; the generic path ignores it.
- D4. The four COSEM reads keep their current result for a person without DM reach (not found). The new right check comes after reach, so the refusal order matches writes.
- D5. "Already matches" is decided on the page (`firmware.Comparison.State == ObjectListState.Matches`), not as a new `PromoteBlock`. Promoting a matching list is harmless on the server; the page only stops a pointless click.
- D6. The dialog's empty-field error reuses `CommonValidationTexts.NotEmptyValidator` with the field's label ("'Class' must not be empty."), which already has an `fa` row. This replaces the spec's bare "Required": same meaning, no new text.
- D7. Validators drop `ClassLevelCascadeMode = CascadeMode.Stop` and set `RuleLevelCascadeMode = CascadeMode.Stop` (one error per field). Lookups run under `.When(<format predicate>)`.

## Review Focus

1. A duplicate inside a task run item (`StartTaskCommand` items run through the pipeline): the item must fail with `General.UniqueKeyTaken`, not retry as Unexpected three times. Test in Task 1.
2. `EfTaskStore` overlap guards: a losing cron fire must still be recorded Skipped, not turned into a Conflict. Existing task overlap tests must pass unchanged in Task 1.
3. A Connector sync race (`TrySaveSyncAsync`) must still return false quietly. Existing sync tests must pass unchanged in Task 2.
4. A person with the module permission but no `cosem-read` on the current scope opens the COSEM page by URL: refused, no objects shown. Test in Task 3.
5. Persian culture with a date before 1979 or an unknown time zone: the culture formatter must not throw. Test in Task 5 with the `fa` culture.

---

### Task 1: SharedKernel duplicate-key path

**Files:**
- Create: `src/SharedKernel/Sergin.SharedKernel.Application/Concurrency/UniqueKeyConflictException.cs`
- Create: `src/SharedKernel/Sergin.SharedKernel.Application/Concurrency/UniqueKeyErrors.cs`
- Create: `src/SharedKernel/Sergin.SharedKernel.Application/Concurrency/UniqueKeyConflictPipelineBehavior.cs`
- Modify: `src/SharedKernel/Sergin.SharedKernel.Application/Localizations/Common/ErrorTexts.cs` (new pair)
- Modify: `src/SharedKernel/Sergin.SharedKernel.Infrastructure.Data.EFCore/SerginDbContext.cs:59-85`
- Modify: `src/SharedKernel/Sergin.SharedKernel.Infrastructure.Data.EFCore/Tasks/EfTaskStore.cs:392-416`
- Modify: `src/SharedKernel/Sergin.SharedKernel.Hosts/SerginCoreExtensions.cs` (registration after `ExpectedVersionPipelineBehavior`)
- Modify: `src/SharedKernel/Sergin.SharedKernel.Application/CLAUDE.md` (pipeline list and Concurrency section), `docs/architecture/requests.md:85`
- Modify: `catalog-keys.txt`, `dev-seed.sql` (keys `common.errors.unique-key-taken.title|detail`)
- Test: `tests/Sergin.MeterMinder.IntegrationTests.All/Concurrency/UniqueKeyConflictTests.cs` (+ a small test context like `TestVersionedDbContext.cs` with one unique index)

**Interfaces:**
- Produces: `public sealed class UniqueKeyConflictException(string? constraintName, Exception innerException) : Exception` with `string? ConstraintName`; `public static class UniqueKeyErrors { Error Taken; bool IsTaken(Error) }`; `ErrorTexts.UniqueKeyTaken`.

- [x] **Step 1: Write the failing tests**
  - `SaveChanges_DuplicateKey_ThrowsUniqueKeyConflictWithIndexName`: insert two rows with the same key in the test context; assert `UniqueKeyConflictException` with `ConstraintName == "<test index>"`, for both `SaveChanges` and `SaveChangesAsync`.
  - `Command_DuplicateKeyOnSave_ReturnsUniqueKeyTaken`: a test command whose handler inserts a taken key; assert `result.FirstError.Code == "General.UniqueKeyTaken"` and `Type == ErrorType.Conflict`.
  - `Problem_UniqueKeyTaken_RendersSavedMeanwhile` (like `VersionProblemRenderingTests`): title "Saved meanwhile", status 409.
  - `TaskItem_DuplicateKey_FailsOnceWithUniqueKeyTaken` (Review Focus 1): item error code `General.UniqueKeyTaken`, attempts 1.
  - `Create_SameFirmwareListTwiceAtOnce_OneSucceedsOtherConflicts` and `Create_SameDeviceIdTwiceAtOnce_OneSucceedsOtherConflicts`: run two dispatches with `Task.WhenAll`, 20 rounds; assert no exception, exactly one success per round, the other a Conflict or Validation error (the validator may win the race).
- [x] **Step 2: Run, expect FAIL** — `dotnet test tests/Sergin.MeterMinder.IntegrationTests.All/Sergin.MeterMinder.IntegrationTests.All.csproj --filter "FullyQualifiedName~UniqueKeyConflict"`.
- [x] **Step 3: Implement.** Wrap in `SerginDbContext`: `catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } pg)` then `throw new UniqueKeyConflictException(pg.ConstraintName, e)`. Behaviour mirrors `ExpectedVersionPipelineBehavior` (catch, `ErrorOrResponse.TryFrom`; rethrow when the response is not `ErrorOr`). `EfTaskStore` catches `UniqueKeyConflictException` by `ConstraintName` with the same three results. Rewrite requests.md:85 to: "Repository rules are advisory. The unique index is the guarantee: a duplicate that slips past the validator ends as a Conflict (`General.UniqueKeyTaken`)."
- [x] **Step 4: Run the new tests plus `FullyQualifiedName~Tasks` and `FullyQualifiedName~Concurrency`, expect PASS.**
- [x] **Step 5: Commit** in `src/SharedKernel` ("Turn duplicate-key saves into a Conflict"), then MeterMinder (tests, docs, seed, keys, pointer).

### Task 2: Connector sync catch moves to the new exception

**Files:**
- Modify: `src/Modules/Connector/Sergin.MeterMinder.Connector.Infrastructure.Data/ConnectorDbContext.cs:50-76`

**Interfaces:**
- Consumes: `UniqueKeyConflictException.ConstraintName` (Task 1).

- [x] **Step 1:** Replace the `DbUpdateException` catch with `catch (UniqueKeyConflictException e) when (<same prefix and copyPrimaryKeys test on e.ConstraintName>)`. Same `ChangeTracker.Clear()` and `return false`.
- [x] **Step 2:** Run `--filter "FullyQualifiedName~Connector"` in the PG project and the LOOP project `tests/Sergin.MeterMinder.Connector.IntegrationTests`, in parallel. Expect PASS unchanged (Review Focus 3).
- [x] **Step 3: Commit** ("Catch duplicate copies through UniqueKeyConflictException").

### Task 3: Scope check on COSEM reads

**Files:**
- Modify: `src/Modules/Connector/Sergin.MeterMinder.Connector.Application/DeviceProfiles/Commands/Cosem/GetCosemObjectListQueryCommandValidator.cs`, `GetCosemObjectValuesQueryCommandValidator.cs`, `GetCosemRequestsQueryCommandValidator.cs`: add `DeviceProfileScopeCheck.Apply(this, DeviceProfilePermissions.CosemRead)`; existing rules go under `WhenCleared`.
- Modify: `GetCosemPageQueryCommandHandler.cs`: after `CosemDeviceReach.CheckAsync`, refuse with the `NotPermittedOnScope` error writes use when `IScopeAuthorization.CurrentUserHasAsync(DeviceProfilePermissions.CosemRead)` is false.
- Test: `tests/Sergin.MeterMinder.IntegrationTests.All/Connector/CosemReadScopeTests.cs`

- [x] **Step 1: Write the failing tests.** For each of the four queries: `<Query>_WithoutCosemReadOnScope_RefusedNotPermittedOnScope` (user holds `cn` read on Root and `cosem-read` only on another scope; current scope is the device's) asserts the code writes return; `<Query>_WithCosemReadOnScope_Answers` asserts success.
- [x] **Step 2: Run, expect FAIL.**
- [x] **Step 3: Implement as listed.**
- [x] **Step 4: Run `FullyQualifiedName~Cosem`, expect PASS** (existing COSEM tests may need the right on their scope; grant it in their setup, never weaken the check).
- [x] **Step 5: Commit** ("Require the COSEM read right on the current scope for COSEM reads").

### Task 4: Firmware object dialog and validators

**Files:**
- Modify: `src/Modules/Connector/Sergin.MeterMinder.Connector.Presentation.Blazor/FirmwareObjectLists/Components/FirmwareObjectDialog.razor.cs:19,57-63,80-84,119-124`
- Modify: the seven validators under `src/Modules/Connector/Sergin.MeterMinder.Connector.Application/FirmwareObjectLists/Commands/*/` (Add, ChangeVersion, Clear, Create, Delete, Promote, Remove)
- Test: `tests/Sergin.MeterMinder.IntegrationTests.All/Connector/FirmwareObjectListCommandTests.cs`, `FirmwareObjectListPageTests.cs`

- [x] **Step 1: Write the failing tests.**
  - `Dialog_EmptyClass_ShowsNotEmptyAndSendsNothing`: Save with `ClassId = null`; the Class field error is the `NotEmptyValidator` text with the Class label; no command sent (version unchanged). Same for Version.
  - `Add_BadClassBadObisBadVersion_ReturnsThreeFieldErrors`: codes `ClassId`, `Obis`, `Version` in one result.
  - `Add_BadObisOnMissingList_ReturnsOnlyObisError`: the lookup does not run while a format rule fails.
- [x] **Step 2: Run, expect FAIL.**
- [x] **Step 3: Implement.** Dialog: when `ClassId` or `ObjectVersion` is null, fill `errors` with `Error.Validation(<property>, <NotEmptyValidator text with label>)` and return before `SendAsync`; drop `?? -1` and the doc line about -1. Validators per D7.
- [x] **Step 4: Run `FullyQualifiedName~FirmwareObjectList`, expect PASS.**
- [x] **Step 5: Commit** ("Show every field error at once in the firmware object dialog").

### Task 5: Promote on match, counts, culture dates

**Files:**
- Modify: `src/Modules/Connector/Sergin.MeterMinder.Connector.Presentation.Blazor/DeviceProfiles/Cosem/CosemPage.razor.cs:220-256,265,467`, `CosemUiTexts.cs` (new `PromoteAlreadyMatches`), `CosemRequestText.cs:144` (take `ICultureFormatter`)
- Modify: `FirmwareObjectLists/FirmwareObjectListUiTexts.cs:33,35,95` (texts per Global Constraints; `CountAndSource` becomes "Objects: {Count} · {Source}")
- Modify: `CosemUiTexts.cs:75` hint (drop "{ReadAt} is yyyy-MM-dd HH:mm")
- Modify: `catalog-keys.txt`, `dev-seed.sql:935,943,944` and new rows
- Test: `CosemPageObjectListTests.cs`, `PromoteObjectListTests.cs`, `FirmwareObjectListPageTests.cs`, `CosemPageTests.cs`

- [x] **Step 1: Write the failing tests.**
  - `Promote_MeterMatchesList_DisabledWithAlreadyMatches`: reason text "Already matches the list"; clicking sends nothing.
  - `Header_ShowsLabelledCounts`: "Devices expecting: 50", "Differ: 45"; model panel "Objects: 28 · …".
  - `CosemPage_FaCulture_ShowsPersianDates` and `RequestHistory_FaCulture_ShowsPersianDates`: rendered stamp equals `Formatter.DateTime(...)` under `fa`, not the ISO text (Review Focus 5 included: a 1970 date renders without throwing).
- [x] **Step 2: Run, expect FAIL.**
- [x] **Step 3: Implement.** Promote per D5: `PromoteReason` returns the new text and the action is disabled when matched; `PromoteAsync` (line 467) returns early on match. `Stamp` and `CosemRequestText.Local` use `ICultureFormatter.DateTime(utc, timeZone)`.
- [x] **Step 4: Run `FullyQualifiedName~Cosem|FullyQualifiedName~FirmwareObjectList|FullyQualifiedName~Catalog`, expect PASS.**
- [x] **Step 5: Commit** ("Label counts, block promoting a matching list, format COSEM dates by culture").

### Task 6: Full suites

- [x] Run in parallel: PG project, LOOP project, Dlms tests, UserAccess unit tests. Expect all green, build 0 warnings.
- [x] Tick this plan's boxes and commit.
