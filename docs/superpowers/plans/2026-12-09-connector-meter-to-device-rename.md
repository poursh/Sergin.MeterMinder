# Connector "Meter" to "Device" Rename Implementation Plan (PR 1)

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Rename the Connector's "meter" aggregate and every surface named after it (types, folders, table, permissions, texts, routes, event, metric, docs) to "device", with no change in behaviour and no data lost.

**Architecture:** A pure rename in two layers. Task 1 renames C# identifiers, files, folders and namespaces only, so the build and every test stay green with the runtime surface unchanged. Task 2 renames the runtime surface: the database objects (through a hand-written rename migration), permission names, text keys and English copy, routes, the integration event's wire name and the metric. Task 3 updates seeds and docs, and Task 4 verifies the whole branch.

**Tech Stack:** .NET 10, EF Core (Npgsql, snake_case), Blazor Server + MudBlazor, xUnit + Testcontainers (Postgres 17).

**Spec:** `docs/superpowers/specs/2026-12-09-device-standards-and-model-profiles-design.md`, section "PR 1 — rename 'Meter' to 'Device'".

**Worktree:** `.claude/worktrees/device-standards`, branch `device-standards`. Run `git submodule update --init --recursive` there once before the first build.

## Global Constraints

- `TreatWarningsAsErrors`, `AnalysisMode=All`, SonarAnalyzer: the build must be clean after every task.
- **The Data Protection purpose string stays `"Sergin.Connector.MeterKeys"`** (`DeviceKeyProtector.Purpose` after the rename). Changing it makes every stored key unreadable.
- Historical migrations (`20261206*_*.cs`, `20261209093818_*.cs`) and every `.Designer.cs` are **not edited**. Only the model snapshot changes, and only through `dotnet ef migrations add`.
- A scaffolded migration must be converted to a file-scoped namespace before it builds (IDE0161).
- **Not renamed:** the product name `MeterMinder` (projects, namespaces, `meter-minder.*` texts, the Compose service names); the device simulator (`tools/Sergin.MeterMinder.DeviceSimulator`, its `Meters/` folder, and the tests under `tests/Sergin.MeterMinder.Connector.IntegrationTests/Simulator/`), because it plays physical meters; the MudBlazor icon `Icons.Material.Filled.ElectricMeter`; comments that quote FID2 or DLMS wording; DeviceManagement code.
- Commit as the user's git identity. No `Co-Authored-By` trailer (the repo's CLAUDE.md overrides the default).
- No real deployment exists, so stored grants (`ua`) and translations (`st`) under the old names are **not** migrated.

## Name map

Apply this mapping to identifiers, file names and folder names in `src/Modules/Connector/**`, `src/Hosts/Sergin.MeterMinder.Hosts.Connector/**` and the Connector test files. Any other identifier containing `Meter` (a method, a local, a parameter, a field) follows the same rule, `Meter` → `Device`, except the "Not renamed" list above.

| Old | New |
|---|---|
| folder `MeterProfiles/` (every project) | `DeviceProfiles/` |
| `MeterProfile`, `MeterProfileId`, `MeterProfileStatus` | `DeviceProfile`, `DeviceProfileId`, `DeviceProfileStatus` |
| `MeterKey`, `MeterReadValues`, `MeterReadDomainEvent` | `DeviceKey`, `DeviceReadValues`, `DeviceReadDomainEvent` |
| `IMeterProfileRepository`, `IMeterProfileAllQueryRepository`, `MeterProfileRepository`, `MeterProfileQueryRepository` | `IDeviceProfile…`, `DeviceProfile…` |
| `Get/Update/OpenMissing…MeterProfile…` commands, queries, handlers, validators, configurations, endpoints, models | `…DeviceProfile…` |
| `SetMeterKeysCommand` (+ Response, Handler, Validator, Configuration, Endpoint, Model) | `SetDeviceKeysCommand` (+ …) |
| `MeterProfileListFields`, `MeterProfileQueryResponse`, `GetMeterProfileListItem` | `DeviceProfileListFields`, `DeviceProfileQueryResponse`, `GetDeviceProfileListItem` |
| `MeterReadIntegrationEvent`, `MeterReadTranslator` | `DeviceReadIntegrationEvent`, `DeviceReadTranslator` |
| `MeterProfileTexts`, `MeterProfileUiTexts`, `MeterProfilePermissions` | `DeviceProfileTexts`, `DeviceProfileUiTexts`, `DeviceProfilePermissions` |
| `MeterProfileAggregateFeatureConfiguration`, `MeterProfileViewConfiguration`, `MeterProfileInstallationExtensions` | `DeviceProfile…` |
| `MeterProfileEntityTypeConfiguration`, `MeterProfileIdConverter`, `MeterKeyConverter`, `MeterKeyProtector` | `DeviceProfile…`, `DeviceKeyConverter`, `DeviceKeyProtector` |
| `IMeterDirectory`, `MeterEndpoint`, `EfMeterDirectory`, `IdentifiedMeters`, `MeterReading`, `OnlineMeters` | `IDeviceDirectory`, `DeviceEndpoint`, `EfDeviceDirectory`, `IdentifiedDevices`, `DeviceReading`, `OnlineDevices` |
| `MeterProfileKeysSlot`, `MeterProfileStatusValue`, `MeterProfile{List,Detail,Edit,OpenMissing}Page` | `DeviceProfile…` |
| `IConnectorUnitOfWork.TrySaveMeterProfilesAsync`, `ConnectorNavigation.MeterProfiles` | `TrySaveDeviceProfilesAsync`, `ConnectorNavigation.DeviceProfiles` |
| tests: `InMemoryMeterDirectory`, `EfMeterDirectoryTests`, `MeterKeyProtectionTests`, `MeterProfileCommandTests`, `MeterProfileLifecycleTests`, `MeterProfilePageTests` | `InMemoryDeviceDirectory`, `EfDeviceDirectoryTests`, `DeviceKeyProtectionTests`, `DeviceProfile…Tests` |

## Review Focus

- **An existing dev database with `cn.meter_profile` rows**: after the migration, the same rows are in `cn.device_profile` with their keys still readable. Pinned by `DeviceProfileSchemaTests` (Task 2) and by the purpose-string test (Task 1).
- **Undelivered `cn.meter.read.v1` outbox rows**: the migration rewrites their `type` to `cn.device.read.v1`, so the relay does not dead-letter them on an unknown wire name. Checked by hand in Task 4 against a dev database. No automated test, because the shared test fixture migrates an empty database.
- **Index names that code matches on**: `IConnectorUnitOfWork.TrySaveDeviceProfilesAsync` recognises a race by the index prefix (`DeviceProfileEntityTypeConfiguration.IndexPrefix`). The prefix must become `ix_device_profile_` in the same change as the database rename, or the race turns into a 500. Pinned by `DeviceProfileSchemaTests` and the existing `OpenMissing` race test.
- **Old bookmarks** `/cn/meter-profiles…` return 404. This is accepted, because there is no deployment. No redirect.
- **Old dev grants** (`permission.cn.meters.*`) show under "Unknown" on the role pages and stay revocable. This is existing behaviour, already covered by the permission catalogue tests.

---

### Task 1: Rename identifiers, files and folders (no runtime change)

**Files:**
- Modify/move: every `.cs`, `.razor`, `.razor.cs` file under `src/Modules/Connector/**` and `src/Hosts/Sergin.MeterMinder.Hosts.Connector/**` that holds a name from the map, including `GlobalUsings.cs` and `_Imports.razor` namespace imports.
- Modify/move: the Connector test files in `tests/Sergin.MeterMinder.IntegrationTests.All/Connector/`, `tests/Sergin.MeterMinder.IntegrationTests.All/Localization/PseudoLocaleSweepTests.cs`, and `tests/Sergin.MeterMinder.Connector.IntegrationTests/{Connector,EndToEnd,Support}/`.
- Do not touch: `Migrations/*` (except that the snapshot is not regenerated in this task), the simulator, DeviceManagement.

**Interfaces:**
- Produces: every new name in the map. Task 2 relies on `DeviceProfileTexts.Category`, `DeviceProfilePermissions.{Read,Update,Keys}`, `DeviceProfileEntityTypeConfiguration.IndexPrefix`, `DeviceKeyProtector.Purpose`, `DeviceReadIntegrationEvent`, `OnlineDevices`, `ConnectorNavigation.DeviceProfiles`.

**Strings stay as they are in this task:** the table name `"meter_profile"`, `IndexPrefix = "ix_meter_profile_"`, the permission names, `TextCategory.Create("Connector", "MeterProfiles")`, the English copy, the `@page` routes, `"cn.meter.read.v1"` and `"connector.meters.online"`. Because of this, the EF model is unchanged and no migration is needed yet.

- [ ] **Step 1: Write the purpose-pin test**

In `tests/Sergin.MeterMinder.IntegrationTests.All/Connector/DeviceKeyProtectionTests.cs` (the renamed `MeterKeyProtectionTests`), add:

```csharp
[Fact]
public void Purpose_KeepsItsOriginalName_SoStoredKeysStayReadable()
    => Assert.Equal("Sergin.Connector.MeterKeys", DeviceKeyProtector.Purpose);
```

- [ ] **Step 2: Rename with `git mv` (folders and files) and update the identifiers per the map**

Use `git mv` so history follows the files. Rename namespaces with the folders (`…Domain.MeterProfiles` → `…Domain.DeviceProfiles`, and so on in every project). In XML docs and comments, "meter profile" becomes "device profile", and "meter" used for our record becomes "device". FID2/DLMS quotes stay as they are.

- [ ] **Step 3: Check that no identifier is left**

Run: `git grep -nP '(?<!para)Meter(?!Minder)' -- src/Modules/Connector src/Hosts/Sergin.MeterMinder.Hosts.Connector tests ':!tests/Sergin.MeterMinder.Connector.IntegrationTests/Simulator' ':!**/Migrations/**'`
Expected: only the strings this task keeps (listed above), `Icons.Material.Filled.ElectricMeter`, the `Purpose` literal, and FID2/DLMS quotes.

- [ ] **Step 4: Build**

Run: `dotnet build Sergin.MeterMinder.slnx`
Expected: `Build succeeded`, 0 warnings.

- [ ] **Step 5: Run the Connector tests**

Run: `dotnet test tests/Sergin.MeterMinder.Connector.IntegrationTests/Sergin.MeterMinder.Connector.IntegrationTests.csproj`
Run (Docker up; see memory note on Docker Desktop): `dotnet test tests/Sergin.MeterMinder.IntegrationTests.All/Sergin.MeterMinder.IntegrationTests.All.csproj --filter "FullyQualifiedName~.Connector.|FullyQualifiedName~Localization|FullyQualifiedName~Commands.Types|FullyQualifiedName~Domain"`
Expected: all pass, the new purpose test included. `MigrationPinTests` derives names from the record types, so this task also updates its list (`SetMeterKeys` → `SetDeviceKeys`, `UpdateMeterProfile` → `UpdateDeviceProfile`, kept sorted).

Run: `dotnet ef migrations has-pending-model-changes --project src/Modules/Connector/Sergin.MeterMinder.Connector.Infrastructure.Data --startup-project src/Hosts/Sergin.MeterMinder.Hosts.All`
Expected: "No changes have been made to the model since the last migration." The CLR renames must not change the relational model. If EF reports changes, the cause is a table, column or index name that changed by accident: fix it in this task, and do not add a migration.

- [ ] **Step 6: Commit**

```bash
git add -A src/Modules/Connector src/Hosts/Sergin.MeterMinder.Hosts.Connector tests
git commit -m "Rename the Connector's meter types, files and folders to device"
```

---

### Task 2: Rename the runtime surface (schema, permissions, texts, routes, event, metric)

**Files:**
- Modify: `src/Modules/Connector/Sergin.MeterMinder.Connector.Infrastructure.Data/DeviceProfiles/DeviceProfileEntityTypeConfiguration.cs`: `ToTable("device_profile")`, `IndexPrefix = "ix_device_profile_"`.
- Create: `src/Modules/Connector/Sergin.MeterMinder.Connector.Infrastructure.Data/Migrations/<timestamp>_RenameMeterProfileToDeviceProfile.cs` (+ `.Designer.cs`, snapshot update), via `dotnet ef migrations add RenameMeterProfileToDeviceProfile --project src/Modules/Connector/Sergin.MeterMinder.Connector.Infrastructure.Data --startup-project src/Hosts/Sergin.MeterMinder.Hosts.All`.
- Modify: `…Application.Configurations/DeviceProfiles/DeviceProfilePermissions.cs`, `DeviceProfileTexts.cs`; `…Presentation.Blazor/DeviceProfiles/DeviceProfileUiTexts.cs`, `ConnectorNavigation.cs`, the four `DeviceProfile*Page.razor` `@page` lines; `…Application.Contracts/DeviceProfiles/Events/DeviceReadIntegrationEvent.cs`; `…Infrastructure/Dlms/Reading/OnlineDevices.cs`; log message texts in `…Infrastructure/Dlms/**` that say "meter profile".
- Modify: `tests/Sergin.MeterMinder.IntegrationTests.All/Commands/Types/catalog-keys.txt`, `Localization/PseudoLocaleSweepTests.cs` (routes and the raw SQL `cn.meter_profile`), and any Connector test holding the old route, table or permission strings.
- Create: `tests/Sergin.MeterMinder.IntegrationTests.All/Connector/DeviceProfileSchemaTests.cs`.

**Interfaces:**
- Consumes: Task 1 names.
- Produces, as runtime values:
  - table `cn.device_profile`; constraints `pk_device_profile`, `ck_device_profile_soft_delete`, `fk_device_profile_connection_profile_connection_profile_id`; indexes `ix_device_profile_connection_profile_id`, `ix_device_profile_device_id`, `ix_device_profile_logical_device_name`, `ix_device_profile_system_title`.
  - permissions `permission.cn.devices.read` ("View device profiles"), `permission.cn.devices.update` ("Name devices, choose their settings and open missing profiles"), `permission.cn.devices.keys` ("Set device keys").
  - text category `TextCategory.Create("Connector", "DeviceProfiles")`, so keys become `connector.device-profiles.*`.
  - routes `/cn/device-profiles`, `/cn/device-profiles/{Id:guid}`, `/cn/device-profiles/{Id:guid}/edit`, `/cn/device-profiles/open-missing`.
  - wire name `[IntegrationEventName("cn.device.read.v1")]`.
  - metric `connector.devices.online`, description "Devices with an open connection to this Connector."

- [ ] **Step 1: Write the failing schema test**

`DeviceProfileSchemaTests` (collection `IntegrationTestCollection`, raw SQL through the factory's connection string, the same shape as `ConnectorSchemaCheckTests`):
- `Table_IsDeviceProfile`: `to_regclass('cn.device_profile')` is not null and `to_regclass('cn.meter_profile')` is null.
- `Indexes_CarryTheDeviceProfilePrefix`: `SELECT indexname FROM pg_indexes WHERE schemaname='cn' AND tablename='device_profile'` equals, as a set, `{pk_device_profile, ix_device_profile_connection_profile_id, ix_device_profile_device_id, ix_device_profile_logical_device_name, ix_device_profile_system_title}`.
- `Constraints_AreRenamed`: `pg_constraint` for `cn.device_profile` holds `ck_device_profile_soft_delete` and `fk_device_profile_connection_profile_connection_profile_id`.

- [ ] **Step 2: Run it and check that it fails**

Run: `dotnet test tests/Sergin.MeterMinder.IntegrationTests.All/... --filter FullyQualifiedName~DeviceProfileSchemaTests`
Expected: FAIL, because `cn.device_profile` does not exist.

- [ ] **Step 3: Change the table and prefix, then scaffold the migration**

Set `ToTable("device_profile")` and `IndexPrefix = "ix_device_profile_"`, then run the `dotnet ef migrations add` command above. **Replace the scaffolded `Up`/`Down` bodies** (EF writes drop and create) with one `migrationBuilder.Sql` each, in the shape of `20261209093818_RenameConnectionSettingsToConnectionProfile.cs`:
- `Up`: `ALTER TABLE cn.meter_profile RENAME TO device_profile`. Then rename each constraint and index, old to new, from the lists above (old names: `pk_meter_profile`, `ck_meter_profile_soft_delete`, `fk_meter_profile_connection_profile_connection_profile_id`, `ix_meter_profile_connection_profile_id`, `ix_meter_profile_device_id`, `ix_meter_profile_logical_device_name`, `ix_meter_profile_system_title`). Finally `UPDATE cn.outbox_messages SET type = 'cn.device.read.v1' WHERE type = 'cn.meter.read.v1';`.
- `Down`: the exact reverse, in reverse order.
- Add an XML summary saying that data is kept and nothing is dropped. Convert the file to a file-scoped namespace. Keep the `.Designer.cs` and the snapshot as EF wrote them.

- [ ] **Step 4: Change permissions, texts, routes, event name, metric and log texts to the produced values**

The English copy: `Singular` "Device profile", `Title` "Device profiles", `EditTitle` "Edit device profile", `OpenMissingDone` "Opened {Count} device profiles.". In `OpenMissingExplained`, "devices created before meter profiles existed" becomes "devices created before device profiles existed". Log messages: "meter profile" becomes "device profile", and "the meter is refused" becomes "the device is refused". Leave the `LogicalDeviceName` hint and the FID2 error text unchanged: they move in PR 3.

- [ ] **Step 5: Update the pins**

In `catalog-keys.txt`, replace the 39 `connector.meter-profiles.*` lines with the same suffixes under `connector.device-profiles.*`. Keep the file in ordinal order, so the block now sits after `connector.connection-profiles.title` and before `connector.menu-title`. Update the routes and the `cn.meter_profile` SQL in `PseudoLocaleSweepTests`, and any route, table or permission literal left in Connector tests (`git grep -n "meter-profiles\|meter_profile\|cn.meters\|cn.meter.read" -- tests src`).

- [ ] **Step 6: Run the tests**

Run: `dotnet build Sergin.MeterMinder.slnx`, then the same two `dotnet test` commands as Task 1 Step 5.
Expected: all pass, `DeviceProfileSchemaTests` included. `git grep -n "meter-profiles\|meter_profile\|permission.cn.meters\|cn.meter.read\|connector.meters" -- src tests ':!**/Migrations/2026120[6]*' ':!**/*.Designer.cs' ':!**/*Snapshot.cs'` returns only the new migration's SQL.

- [ ] **Step 7: Commit**

```bash
git add -A src/Modules/Connector tests
git commit -m "Rename the Connector's meter profile table, permissions, texts, routes and event to device"
```

---

### Task 3: Seeds and docs

**Files:**
- Modify: `docker-compose/.files/seed/dev-seed.sql` (lines ~872–880: `cn.meter_profile` → `cn.device_profile`; the comment at ~844 keeps "meter" where it means the simulator's meters).
- Modify: `docker-compose/docker-compose.yml` comment at ~119 ("100 Ready meter profiles" → "100 Ready device profiles").
- Modify: `src/Modules/Connector/CLAUDE.md`: every aggregate, table, permission, route, event and metric name per the map and Task 2. Add one line under "Aggregates": "Named `MeterProfile` (table `cn.meter_profile`) until migration `RenameMeterProfileToDeviceProfile`; the Data Protection purpose kept `Sergin.Connector.MeterKeys`."
- Modify: `.claude/CLAUDE.md` (root): the Overview's Connector paragraph, the outbox and domain-events bullets (`cn.meter.read.v1` → `cn.device.read.v1`, `MeterProfile` → `DeviceProfile`), the test-folder list (`MeterProfile*Tests`, `EfMeterDirectoryTests`, `MeterKeyProtectionTests`), and `connector.meters.online`.
- Modify: `src/Hosts/Sergin.MeterMinder.Hosts.Connector/README.md`: profile, table, route and metric names. Leave "meters dial in" prose, which is about physical meters.

- [ ] **Step 1: Make the edits above**

- [ ] **Step 2: Check the seed against a migrated database**

Run (Compose database up and migrated by `Hosts.All` from this branch): `docker exec -i -e PGPASSWORD=<pwd> Sergin.Database psql -U postgres -d Sergin_DB -v ON_ERROR_STOP=1 -v device_count=1000 < docker-compose/.files/seed/dev-seed.sql`
Expected: exits 0, and `SELECT count(*) FROM cn.device_profile WHERE device_id IS NOT NULL` is ≥ 100.

- [ ] **Step 3: Check the docs**

Run: `git grep -nP '(?<!para)meter[_ -]?profile|MeterProfile|cn\.meter\.read|connector\.meters' -- '*.md' ':!docs/superpowers'`
Expected: only the history line added to the Connector `CLAUDE.md`.

- [ ] **Step 4: Commit**

```bash
git add docker-compose src/Modules/Connector/CLAUDE.md .claude/CLAUDE.md src/Hosts/Sergin.MeterMinder.Hosts.Connector/README.md
git commit -m "Update seeds and docs for the device profile rename"
```

---

### Task 4: Whole-branch verification

- [ ] **Step 1: Build and run the full suites**

Run: `dotnet build Sergin.MeterMinder.slnx`, then `dotnet test tests/Sergin.MeterMinder.Connector.IntegrationTests/Sergin.MeterMinder.Connector.IntegrationTests.csproj`, then `dotnet test tests/Sergin.MeterMinder.IntegrationTests.All/Sergin.MeterMinder.IntegrationTests.All.csproj`.
Expected: build clean and both suites pass. Report any failure with its output; do not skip.

- [ ] **Step 2: Upgrade an existing dev database**

On a dev database migrated from `main` that holds profiles with keys:
1. Insert one outbox row: `INSERT INTO cn.outbox_messages (id,type,content,occurred_on_utc,correlation_id,attempts) VALUES (gen_random_uuid(),'cn.meter.read.v1','{}',now(),'manual',0);`
2. Start `Hosts.All` from this branch (it migrates).
3. Check that `cn.device_profile` holds the same row count as `cn.meter_profile` did, that the inserted row's `type` is now `cn.device.read.v1`, and that `/cn/device-profiles/{id}` shows its keys as "Set".
4. Start `Hosts.Connector` and the simulator, and check in the worker log that at least one device is identified and read (keys unprotected under the unchanged purpose).

- [ ] **Step 3: Rebuild the knowledge graph** (`graphify update .`, then `python .claude/skills/graphify/scripts/graphify_repair.py`) if `graphify-out/graph.json` exists in the worktree. Commit nothing from `graphify-out/` except a changed `cache/semantic/` file, if any.
