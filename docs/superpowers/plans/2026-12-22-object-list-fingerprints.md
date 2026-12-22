# Object List Fingerprints Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Make the Connector's `differs` filter and the firmware page counts compare two stored fingerprints instead of reading every object.

**Architecture:** A Postgres function hashes an object set. Triggers keep an `objects_fingerprint` column on `cn.firmware_object_list` and `cn.device_object_list_read` equal to that hash after every write. `ObjectListStateSql.State` compares the two columns. EF Core does not map the columns.

**Tech Stack:** .NET 10, EF Core migrations (raw `migrationBuilder.Sql`), PostgreSQL 17, Dapper, xUnit with Testcontainers.

**Spec:** `docs/superpowers/specs/2026-12-22-object-list-fingerprints-design.md`

## Global Constraints

- The state is still computed at each read and never stored as a flag.
- The fingerprint ignores access modes. An object is `class_id`, `obis`, `version`.
- The empty set has a fingerprint (the md5 of the empty text). An empty firmware list and an empty Discover match.
- Every writer stays right with no change to it: the app (Dapper and EF), `dev-seed.sql`, tests that insert rows directly, a plain SQL `UPDATE`.
- The columns are not in the EF model. No C# reads them.
- The COSEM page Differences panel (`ObjectListComparison`) and the by-device detail lists are unchanged.
- `dotnet ef migrations add` writes a block-scoped namespace: change the new `<Timestamp>_<Name>.cs` to a file-scoped namespace. Leave `.Designer.cs` and the snapshot.
- Every warning is an error. Run test projects one after another, never in parallel (CS2012).
- Keys never appear in logs, events or HTML. Commit under the user's identity; no `Co-Authored-By` trailer.

## Decisions

- **D1. One function holds the rule:** `cn.object_list_fingerprint(class_ids integer[], obises text[], versions integer[]) RETURNS uuid`, `IMMUTABLE`. It sorts the triples by class id, then OBIS `COLLATE "C"`, joins `class_id:obis:version` with `,`, and returns `md5(...)::uuid`. A null or empty input gives `md5('')::uuid`. Callers pass `array_agg` of the owner's rows.
- **D2. Column:** `objects_fingerprint uuid NOT NULL` on both owner tables, filled for existing rows before `NOT NULL` is set.
- **D3. Object-table triggers:** statement-level `AFTER INSERT OR UPDATE OR DELETE` on `cn.firmware_cosem_object` and on `cn.cosem_object`, with transition tables, recompute the owners the statement touched (old and new owner ids). One trigger per event is fine if Postgres needs it.
- **D4. Owner-table triggers:** `BEFORE INSERT` on `cn.firmware_object_list` and `cn.device_object_list_read` set the column from the rows that exist then. An owner `UPDATE` by EF or `ObjectListStore` never touches the column.
- **D5. Migration name:** `AddObjectListFingerprints`, in `Sergin.MeterMinder.Connector.Infrastructure.Data/Migrations/`, made with the command in `docs/architecture/module-layout.md:108`. The migration has no model change, so the scaffold is empty; write `Up` and `Down` by hand. `Down` drops the triggers, their functions, the columns and `cn.object_list_fingerprint`.

## Review Focus

1. **Delete list.** Deleting a firmware list cascades to its objects; the object trigger then updates a list row that is gone. Expected: the delete succeeds, no error.
2. **A Discover that finds no objects.** `ObjectListStore.ReplaceAsync` runs a `DELETE` and no `INSERT`. Expected: the read record's fingerprint becomes the empty-set value, and an empty firmware list shows Matches.
3. **Existing rows at migration time.** Expected: after the migration every stored fingerprint equals a fresh computation.
4. **A failure-only read record** (`RecordFailureAsync`, no objects, `read_at_utc` null). Expected: the insert succeeds; the state stays `NotDiscovered`.
5. **A version change only** (`ChangeVersion`, a SQL `UPDATE` of `version`). Expected: the fingerprint changes, and the meter shows Differs.

Each line has its test in Task 1.

---

### Task 1: Fingerprint function, columns and triggers

**Files:**
- Create: `src/Modules/Connector/Sergin.MeterMinder.Connector.Infrastructure.Data/Migrations/<Timestamp>_AddObjectListFingerprints.cs` (and its `.Designer.cs`; the snapshot does not change)
- Create: `tests/Sergin.MeterMinder.IntegrationTests.All/Connector/ObjectListFingerprintTests.cs`

**Interfaces:**
- Produces: `cn.object_list_fingerprint(integer[], text[], integer[]) → uuid`; columns `cn.firmware_object_list.objects_fingerprint` and `cn.device_object_list_read.objects_fingerprint`, always equal to the function over the owner's rows.

- [x] **Step 1: Write the failing tests** in `ObjectListFingerprintTests` (`[Collection(nameof(IntegrationTestCollection))]`, `SerginWebApiFactory<Program>`, rows inserted with raw SQL as `ObjectListStateTests` does). A helper `FreshAsync(owner)` computes `cn.object_list_fingerprint(array_agg(...))` over the owner's rows; `StoredAsync(owner)` reads the column.

  | Test | Arrange | Assert |
  |---|---|---|
  | `Stored_equals_fresh_after_each_write` | firmware list; insert 3 objects; update one version; delete one; delete all | after each step `StoredAsync == FreshAsync` |
  | `Discover_replace_keeps_fingerprint` | `ObjectListStore.StoreAsync` with a 3-object answer, then a 0-object answer | stored = fresh each time; after the empty answer stored = `md5('')::uuid` |
  | `Empty_list_and_empty_read_match` | empty firmware list; read record with no objects | equal fingerprints; `ObjectListStateSql` state `Matches` |
  | `Access_modes_do_not_change_it` | same set, different `attribute_access` | equal fingerprints |
  | `Version_change_changes_it` | same set, one version differs (Review Focus 5) | fingerprints differ; state `Differs` |
  | `Plain_update_is_tracked` | `UPDATE cn.cosem_object SET obis = ...` by hand | stored = fresh |
  | `Delete_list_succeeds` | `DeleteFirmwareObjectListCommand` on a list with objects (Review Focus 1) | success; no list row |
  | `Failure_only_record_inserts` | `RecordFailureAsync` for a profile with no objects (Review Focus 4) | row exists; fingerprint = `md5('')::uuid`; state `NotDiscovered` |
  | `Every_stored_row_is_fresh` | the shared database as it is (Review Focus 3) | no row in either owner table where stored ≠ fresh |
  | `Order_does_not_matter` | same set inserted in two orders for two owners | equal fingerprints |

- [x] **Step 2: Run them to see them fail**

  Run: `dotnet test tests/Sergin.MeterMinder.IntegrationTests.All/Sergin.MeterMinder.IntegrationTests.All.csproj --filter "FullyQualifiedName~ObjectListFingerprintTests"`
  Expected: FAIL, `function cn.object_list_fingerprint(...) does not exist` or `column "objects_fingerprint" does not exist`.

- [x] **Step 3: Write the migration** per D1–D5: the function, the columns (`ADD COLUMN ... uuid`, `UPDATE` both tables from the function, then `SET NOT NULL`), the trigger functions and triggers. Fix the namespace to file-scoped.

- [x] **Step 4: Run the new tests and the existing object list tests**

  Run: `dotnet test ... --filter "FullyQualifiedName~ObjectListFingerprintTests|FullyQualifiedName~ObjectList|FullyQualifiedName~FirmwareObjectList"`
  Expected: all pass. The existing ones pass unchanged.

- [x] **Step 5: Commit**

  ```bash
  git add src/Modules/Connector/Sergin.MeterMinder.Connector.Infrastructure.Data/Migrations tests/Sergin.MeterMinder.IntegrationTests.All/Connector/ObjectListFingerprintTests.cs
  git commit -m "Keep a fingerprint of each object list with Postgres triggers"
  ```

### Task 2: Compare fingerprints in the state, and document the trigger

**Files:**
- Modify: `src/Modules/Connector/Sergin.MeterMinder.Connector.Infrastructure/FirmwareObjectLists/ObjectListStateSql.cs`
- Modify: `src/Modules/Connector/CLAUDE.md` (the "State" paragraph near line 273, and line 58)

**Interfaces:**
- Consumes: the two columns from Task 1.
- Produces: `ObjectListStateSql.State` with the same names (`NoFirmwareList`, `NotDiscovered`, `Differs`, `Matches`) and the same `Joins`.

- [x] **Step 1: Change `State`.** Keep its first two branches. Replace the `EXISTS` and count branches with `WHEN ol.objects_fingerprint <> rr.objects_fingerprint THEN 'Differs' ELSE 'Matches'`. Rewrite the summary: the state compares the stored fingerprints, kept by triggers; it reads no object rows.

- [x] **Step 2: Run the state and list tests** (these prove the change; no new test is needed because `ObjectListCases` already runs every case through the SQL)

  Run: `dotnet test ... --filter "FullyQualifiedName~ObjectListStateTests|FullyQualifiedName~ObjectListComparisonTests|FullyQualifiedName~DeviceProfileList|FullyQualifiedName~FirmwareObjectList|FullyQualifiedName~ObjectListFingerprintTests"`
  Expected: all pass.

- [x] **Step 3: Update the Connector CLAUDE.md.**
  - In the "State" paragraph: the list, the count and the filter compare `objects_fingerprint` on both owner tables; `cn.object_list_fingerprint` and the triggers keep them right for every writer; a change to the rule needs a migration that replaces the function and refills both columns; the columns are not in the EF model.
  - Line 58: replace "an empty number is sent as -1 so the command's own bounds refuse it under its field" with "an empty Class or Version is refused under its field and nothing is sent".

- [x] **Step 4: Commit**

  ```bash
  git add src/Modules/Connector/Sergin.MeterMinder.Connector.Infrastructure/FirmwareObjectLists/ObjectListStateSql.cs src/Modules/Connector/CLAUDE.md
  git commit -m "Compare object list fingerprints instead of reading every object"
  ```

### Task 3: Full suites

- [x] **Step 1: Build.** `dotnet build Sergin.MeterMinder.slnx`. Expected: 0 warnings, 0 errors.
- [x] **Step 2: Run the suites one after another.** PG (`tests/Sergin.MeterMinder.IntegrationTests.All`), then LOOP (`tests/Sergin.MeterMinder.Connector.IntegrationTests`). Expected: all pass, with the same skips as main (3).
- [x] **Step 3: Seed check.** Start a throwaway `postgres:17` container on a free port (never `Sergin_DB` or the compose stack). Run `Hosts.All` once with `Sergin__ConnectionStrings__Database` pointing at it, so every module migrates, then stop that process by its id. Run `docker-compose/.files/seed/dev-seed.sql` into it with `psql`, then run the `Every_stored_row_is_fresh` query by hand. Expected: zero rows. Remove the container.
