# Cleanup after firmware object lists: design

Date: 2026-12-22. Status: approved. Size: a small change (short design).

## Why

Step 3 (firmware COSEM object lists, PR #101) shipped with three kinds of loose ends:

- **Duplicate saves fail badly.** Two people who save the same unique value at the same instant both pass the
  validator's lookup. The second save hits the unique index and ends as an unhandled `DbUpdateException`: an error page,
  not a refusal. This is true in every module, not only in the Connector.
- **COSEM reads skip the scope right.** COSEM writes require `permission.cn.devices.cosem-read` on the current scope. The
  four COSEM read queries check only the module permission and DeviceManagement reach, so a person without the right on
  the scope can still read a meter's objects, values and request history.
- **Small UI flaws** on the firmware object list page, its dialog and the COSEM page.

## Goals

1. A duplicate key on save, in any module, becomes a normal Conflict refusal with one generic text, the same way a
   version clash becomes a "stale" refusal today.
2. The four COSEM read queries refuse a person who lacks `permission.cn.devices.cosem-read` on the current scope, with the
   refusal COSEM writes give today (`NotPermittedOnScope`). The page query is refused earlier, by the pipeline's permission
   check (a general Forbidden, before reach), because its configuration already requires the right on the current scope.
3. Fix five UI flaws (listed under Design, part 3).

## Non-goals

- Raw SQL (Dapper) writes. The two that hit unique keys (`CosemRequestStore`) handle the violation themselves.
- Per-index texts ("This Device ID is taken"). Possible later (approach B), not now.
- Plural forms in the text system. The counts are reworded instead.
- Foreign-key violations (`23503`). Out of scope.

## Anti-goals

- A duplicate save must never surface as an error page or a 500.
- The two places that already catch duplicate keys on purpose (`ConnectorDbContext.TrySaveSyncAsync`, SharedKernel
  `EfTaskStore.TrySaveStartedRunAsync`) must keep their behaviour exactly.
- No key or constraint value reaches the text a person sees.

## Approaches (duplicate saves)

- **A. Same path as the version clash, generic text (chosen).** `SerginDbContext` turns Postgres `23505` into a
  `UniqueKeyConflictException` with the index name, as it turns `DbUpdateConcurrencyException` into
  `ConcurrencyConflictException`. A pipeline step turns it into `Error.Conflict` with one text. One place, every module,
  no per-slice work.
- **B. Same path, one text per index.** A registry maps index names to texts ("This Device ID is taken"). Better words,
  but every unique index needs an entry and a translation. Can be layered on A later, since the exception carries the
  index name.
- **C. Each handler catches its own.** Rejected: dozens of handlers, easy to forget, and it is the state we are leaving.

The user picked SharedKernel for all modules and approach A.

## Design

### 1. Duplicate saves (SharedKernel)

- New `UniqueKeyConflictException(string? constraintName, Exception inner)` in
  `Sergin.SharedKernel.Application/Concurrency/`, beside `ConcurrencyConflictException`. No EF or Npgsql reference.
- `SerginDbContext.SaveChangesAsync` and `SaveChanges` catch `DbUpdateException` whose inner exception is a
  `PostgresException` with `SqlState` `23505` and throw `UniqueKeyConflictException`.
- A new pipeline behaviour for commands catches `UniqueKeyConflictException` and returns `UniqueKeyErrors.Taken`:
  `Error.Conflict("General.UniqueKeyTaken", …)`, title "Saved meanwhile", detail "Someone saved the same value meanwhile.
  Reload and try again." Texts in English and `fa`.
- `ConnectorDbContext.TrySaveSyncAsync` and `EfTaskStore.TrySaveStartedRunAsync` catch `UniqueKeyConflictException` by
  constraint name instead of `DbUpdateException`. Same results as today.
- `docs/architecture/requests.md` drops "A race still ends as a `DbUpdateException`" and says what happens now.

### 2. Scope check on COSEM reads

`GetCosemObjectListQueryCommand`, `GetCosemObjectValuesQueryCommand`, `GetCosemRequestsQueryCommand` and
`GetCosemPageQueryCommand` require `permission.cn.devices.cosem-read` on the current scope. A missing right gives
`NotPermittedOnScope`, as writes do. The exception is the page query: its configuration already requires the right on the
current scope, so the pipeline's permission check refuses it earlier with the general Forbidden, before reach. The three
id-based reads refuse after reach with `Cosem.NotPermittedOnScope`.

### 3. UI flaws

- Firmware object dialog: an empty Class or Version shows "Required" under the field and sends nothing. Today it sends
  -1 and the server says "You entered -1".
- All field errors at once: the firmware object list validators run format and bounds rules together; lookups (list
  exists, duplicate object) run only after those pass. Today `ClassLevelCascadeMode = CascadeMode.Stop` shows one error at
  a time.
- Promote on a meter that matches its firmware list: disabled, with the reason "Already matches the list".
- Counts reworded as label plus number: "Objects: 28", "Devices expecting: 50", "Differ: 45".
- COSEM page and request history dates use the culture formatter the firmware page uses, so `fa` shows Persian dates.

### 4. Delivery

One worktree. SharedKernel PR first (part 1's SharedKernel half), MeterMinder PR after the pointer bump.

## Left to the builder

- Exact names of the pipeline behaviour and error class (the plan proposes them).
- Whether "Already matches" is a new `PromoteBlock` value or a page-side check (the plan decides).
- Pipeline position of the new behaviour, as long as it wraps the handler and runs for every command.
