# Object list fingerprints: a fast "differs" filter

Status: draft, for approval. Size: a small change (one migration, one SQL rewrite, docs and tests).

## Intent

The Connector's object list state (`NoFirmwareList`, `NotDiscovered`, `Matches`, `Differs`) is computed at each read by
`ObjectListStateSql.State`. For each device profile it walks every object of the firmware's list and probes the
meter's objects, then counts both sides. A page of 25 rows is cheap. The `differs=true` filter on
`/cn/device-profiles`, its total count, and the counts on the firmware object list page ("Differ: 45") run it for
every profile: about meters × objects index probes, twice per page. At 10,000 meters of 100 objects that is about a
million probes per load.

The goal is the same answers at a cost that does not grow with the number of objects.

## Goals

- The state is still computed at each read and never stored as a flag (the step 3 decision stands).
- Each object list carries a stored fingerprint of its set. `Differs` compares two fingerprints.
- Every writer keeps the fingerprint right without knowing it exists: the app (Dapper and EF), `dev-seed.sql`, the
  integration tests that insert rows directly, and a hand fix in psql.

## Non-goals

- The COSEM page's Differences panel (`ObjectListComparison`, Domain) and the by-device detail lists. They show which
  objects differ, so they still read the objects.
- An index or a stored state on `cn.device_profile`.
- A benchmark in the test suite.

## Anti-goals

- A fingerprint that can go stale and silently show `Matches` for a meter that differs.

## Approaches

| | Approach | Trade-off |
|---|---|---|
| A (chosen) | Stored fingerprints, compared at read. | The state stays computed at read; the cost is keeping the fingerprints in step. |
| B | A stored `differs` column on the profile. | A firmware list edit rewrites every profile expecting it; it reverses the "computed when read" decision. |
| C | Measure first, fix only if slow. | Cheapest now; the user chose to fix it outright. |

Within A, where the fingerprint is computed:

| | Where | Trade-off |
|---|---|---|
| 1 (chosen) | A Postgres trigger. | Every writer stays right, with one copy of the rule. It is the first trigger in the codebase and is invisible from C#. |
| 2 | C# (the aggregate and `ObjectListStore`). | Visible and in the current style, but the backfill and the seed need a SQL copy that must match byte for byte, and a writer that forgets leaves a silently wrong flag. |
| 3 | A SQL function each writer calls. | One copy of the rule, but a missed call leaves a stale value, as in 2. |

The user chose A, then 1, after a side-by-side comparison.

## Design

- **The rule**, one SQL function in `cn`: the md5 of the object set as text, `class_id:obis:version` per object,
  ordered by class id then OBIS (`COLLATE "C"`), joined with a separator. The empty set has a fingerprint too (the md5
  of the empty text), so an empty firmware list and an empty Discover still match. Access modes are not part of it,
  as today. Stored as `uuid` (16 bytes).
- **Columns**: `objects_fingerprint uuid NOT NULL` on `cn.firmware_object_list` and on `cn.device_object_list_read`.
- **Triggers**:
  - After insert, update or delete on `cn.firmware_cosem_object` and on `cn.cosem_object`: recompute the fingerprint
    of each owner the statement touched. Statement-level with transition tables, so a Discover of 100 objects
    recomputes once, not 100 times.
  - Before insert on `cn.firmware_object_list` and `cn.device_object_list_read`: compute it from the rows that exist
    then. A list row is inserted before its objects (EF), and a read record after its objects (`ObjectListStore`), so
    both orders end right.
- **Read**: `ObjectListStateSql.State` keeps its first two branches and becomes
  `WHEN ol.objects_fingerprint <> rr.objects_fingerprint THEN 'Differs' ELSE 'Matches'`. `Joins` is unchanged.
- **EF Core**: the columns are not in the EF model. No aggregate or record reads them, and the database fills them.
- **Migration**: adds the function, the columns (filled for existing rows before `NOT NULL`), the triggers. `Down`
  removes them.
- **Docs**: the Connector CLAUDE.md "State" paragraph names the fingerprint and the triggers, and says a change to the
  rule needs a migration that replaces the function and refills both columns. Also fixes the stale line that says
  the dialog sends an empty number as -1 (the cleanup branch removed that).

## Tests

- `ObjectListStateTests` and `ObjectListComparisonTests` still run the same `ObjectListCases`. The SQL side now goes
  through the triggers, so the shared cases prove the fingerprint rule agrees with the Domain comparison.
- New tests pin the triggers: each write keeps the fingerprint equal to a fresh computation (insert, delete, a version
  change, clear, a Discover replace, a plain SQL `UPDATE`); access modes alone do not change it; an empty list and an
  empty read match.
- The existing list, filter and count tests stay as they are and must pass unchanged.

## Left to the builder

- The function's name and exact text form, the trigger names, and whether one trigger per event is needed for
  transition tables.
- How the migration states the trigger SQL (raw `migrationBuilder.Sql`).
