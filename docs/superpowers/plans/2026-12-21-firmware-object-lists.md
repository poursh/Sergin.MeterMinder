# Firmware Object Lists Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Each firmware version can hold a reference list of COSEM objects, and every meter whose discovered objects differ from its expected firmware's list is flagged.

**Architecture:** The Connector (`cn`) gets an aggregate `FirmwareObjectList` with owned rows, and a small table that records each device's last `object_list` read. The state (`NoFirmwareList`, `NotDiscovered`, `Matches`, `Differs`) is computed when read: one SQL expression for lists, one C# rule for the Differences view, both run against the same test cases. First contact reads `object_list` by itself when the reported firmware is new, through the same store the operator's Discover uses.

**Tech Stack:** .NET 10, Blazor Server + MudBlazor 9, EF Core + Dapper on PostgreSQL, MediatR via `ISerginDispatcher`, FluentValidation, xUnit (Docker for the Postgres project), Gurux-based device simulator.

**Spec:** `docs/superpowers/specs/2026-12-21-firmware-object-lists-design.md`

## Global Constraints

- Every warning is an error (`AnalysisMode=All`, SonarAnalyzer, nullable). Write code that passes analysis first time.
- `.razor` holds markup only; C# in `.razor.cs`. Blazor injects `ISerginDispatcher`, never `ISender`/`IMediator`. Panels are `MudPaper Outlined="true" Elevation="0"`.
- Every visible text is a `TextDefinition` or `FieldText`. Its key goes, in ordinal order, in `tests/Sergin.MeterMinder.IntegrationTests.All/Commands/Types/catalog-keys.txt`, and its `fa` row in `docker-compose/.files/seed/dev-seed.sql`, in the task that adds the text.
- New ids use `Guid.CreateVersion7()`. Every write command has a validator next to its handler.
- Raw SQL on a soft-deletable table adds `deleted_at_utc IS NULL`. A list whose `cn.firmware_version` row is missing or has `removed_at_utc` counts as absent for every reader.
- A new migration file gets a file-scoped namespace before building (IDE0161). Leave `.Designer.cs` and the snapshot alone.
- **DeviceManagement does not change.** No field, event, column or text there.
- An object is (class id, OBIS). A row is an object plus version. Access modes are never compared.
- State order: `NoFirmwareList`, `NotDiscovered`, `Matches`, `Differs`. Only `Differs` is flagged. The result is never stored.
- The comparison always uses the **expected** firmware's list. Only Promote looks at the reported firmware.
- Bounds: class id 0 to 65535, OBIS six groups of 0 to 255, version 0 to 255.
- Automatic read: `15/0-0:40.0.0.255/2`, step name `discover-objects`, retry after 24 hours for the same firmware.
- Permission: `permission.cn.firmware-object-lists.update`, "Edit firmware object lists".
- Build: `dotnet build Sergin.MeterMinder.slnx`. Tests: `dotnet test tests/Sergin.MeterMinder.IntegrationTests.All/Sergin.MeterMinder.IntegrationTests.All.csproj --filter "FullyQualifiedName~<Class>"` (Docker Desktop must run; called **PG** below) and `dotnet test tests/Sergin.MeterMinder.Connector.IntegrationTests/Sergin.MeterMinder.Connector.IntegrationTests.csproj` (no Docker; called **LOOP** below).
- Commits under the user's git identity, no `Co-Authored-By` trailer. Nothing is pushed without the user's OK.
- `C/` below stands for `src/Modules/Connector/Sergin.MeterMinder.Connector.` (so `C/Domain/…` is `src/Modules/Connector/Sergin.MeterMinder.Connector.Domain/…`).

## Decisions this plan adds to the spec

1. **Counts and the "differs" filter are not limited by scope.** The spec asks for `ScopeColumns.ReachSql`, but device profiles are unscoped and `cn` holds no scope for a device, so no Connector query can apply it. The counts and the filter see exactly the rows `/cn/device-profiles` lists today. Limiting that list by scope would be its own change (it needs the scope on DM's events). This replaces the scope half of the spec's test 3.
2. **SharedKernel changes: a generated list can open with filters set.** The firmware page's links must open `/cn/device-profiles` already filtered, and generated lists read nothing from the URL. Task 6 adds an `InitialFilters` parameter. It needs a SharedKernel PR merged before the MeterMinder PR.
3. **Creating a list and replacing a list are two commands.** A replace must name the version it replaces, and a list that does not exist has none. Create is refused when a list exists, so two operators cannot overwrite each other.
4. **The read record is its own table**, `cn.device_object_list_read`. Columns on `cn.device_profile` would bump its row version or bypass it.
5. **Promote reads the list's version when the button is pressed**, with the object count shown in the confirm, so what is confirmed is what is replaced. The button therefore also needs `permission.cn.device-model-profiles.read`.
6. **Differences is a panel on the COSEM page** above the tree, open on `Differs` and closed on `Matches`.

## Review Focus

1. **A meter that hangs up or refuses in the middle of the automatic `object_list` read**: clock, serial, energy and firmware stay recorded, the old rows stay, the meter stays usable. Test in Task 3.
2. **A meter that redials with a failed firmware read after a firmware change**: an operator Discover stamps no firmware, so Promote is refused instead of poisoning the list. Tests in Tasks 2 and 5.
3. **An OBIS typed as `1.0.1.8.0.255` or `01-0:1.8.0.255`**: stored as `1-0:1.8.0.255`, and refused as a duplicate of it. Test in Task 4.
4. **Promoting a list over one with the same objects**: succeeds and changes only versions and the source; no key conflict from delete plus insert. Test in Task 4.
5. **A meter that listed nothing, seen by a user without free-form rights**: the COSEM page shows the "From the meter" caption and Discover, not "No guided commands". Test in Task 7.

---

### Task 1: State rule, storage and the state in SQL

**Files:**
- Create: `C/Domain/FirmwareObjectLists/{CosemObjectRow,ObjectListComparison,ObjectListState,FirmwareObjectList,IFirmwareObjectListRepository}.cs`
- Create: `C/Application.Configurations/FirmwareObjectLists/{FirmwareObjectListAggregateFeatureConfiguration,FirmwareObjectListPermissions,FirmwareObjectListTexts}.cs`
- Create: `C/Infrastructure.Data/FirmwareObjectLists/FirmwareObjectListEntityTypeConfiguration.cs`, `C/Infrastructure.Data/CosemObjects/DeviceObjectListReadRecord.cs` and its configuration
- Create: migration `AddFirmwareObjectLists`
- Create: `C/Infrastructure/FirmwareObjectLists/ObjectListStateSql.cs`
- Create: `C/Infrastructure/FirmwareObjectLists/Repositories/FirmwareObjectListRepository.cs`; register it in a new `src/Modules/Connector/Sergin.MeterMinder.Connector/FirmwareObjectLists/FirmwareObjectListInstallationExtensions.cs`, called from `ConnectorModule.AddServices`
- Modify: `C/Infrastructure/DeviceProfiles/Repositories/Queries/DeviceProfileQueryRepository.cs`, `C/Application.Contracts/DeviceProfiles/Commands/GetList/{DeviceProfileListFields,GetDeviceProfileListItem}.cs`, `.../GetOne/DeviceProfileQueryResponse.cs`, `C/Application.Configurations/DeviceProfiles/DeviceProfileTexts.cs`
- Test: `tests/Sergin.MeterMinder.IntegrationTests.All/Connector/{ObjectListCases,ObjectListComparisonTests,ObjectListStateTests,FirmwareObjectListSchemaTests}.cs`

**Interfaces:**
- Produces: `readonly record struct CosemObjectRow(ushort ClassId, string Obis, byte Version)`.
- Produces: `enum ObjectListState { NoFirmwareList, NotDiscovered, Matches, Differs }`.
- Produces: `static ObjectListComparison ObjectListComparison.Of(IReadOnlyCollection<CosemObjectRow>? firmware, IReadOnlyCollection<CosemObjectRow>? device)`; null means "no list" or "never discovered". Members: `ObjectListState State`, `IReadOnlyList<CosemObjectRow> Missing`, `IReadOnlyList<CosemObjectRow> Extra`, `IReadOnlyList<ObjectVersionDifference> OtherVersion`, with `record ObjectVersionDifference(ushort ClassId, string Obis, byte FirmwareVersion, byte DeviceVersion)`. Every group is sorted by class id, then OBIS (ordinal).
- Produces: `FirmwareObjectList : AggregateRoot<FirmwareVersionReference>`, with `Source` (`enum FirmwareObjectListSource { Promoted, Manual }`), `PromotedFromProfileId` (`DeviceProfileId?`), `PromotedFromDeviceText` (`string?`), `PromotedReadAtUtc` (`DateTime?`), `IReadOnlyCollection<FirmwareCosemObject> Objects`; statics `CreateEmpty(FirmwareVersionReference id)` and `Promote(FirmwareVersionReference id, PromotedFrom from, IReadOnlyCollection<CosemObjectRow> rows)`; methods `ReplaceWith(PromotedFrom from, IReadOnlyCollection<CosemObjectRow> rows)`, `bool Add(CosemObjectRow row)`, `bool Remove(ushort classId, string obis)`, `bool ChangeVersion(ushort classId, string obis, byte version)`, `Clear()`. `record PromotedFrom(DeviceProfileId ProfileId, string DeviceText, DateTime ReadAtUtc)`. The bools are false for a duplicate or an absent object. Each hand edit, `Clear` included, sets `Source = Manual` and clears the three promoted fields.
- Produces: tables `cn.firmware_object_list` (`firmware_version_id` PK, source, promoted_from_profile_id, promoted_from_device_text, promoted_read_at_utc, audit columns, `row_version`), `cn.firmware_cosem_object` (`firmware_version_id`, `class_id int`, `obis text`, `version smallint`; PK in that order without version; FK cascade to the list; no FK to `cn.firmware_version`), `cn.device_object_list_read` (`device_profile_id` PK, `read_at_utc` null, `object_count int` null, `firmware text` null, `failed_firmware text` null, `failed_at_utc` null; no FK).
- Produces: `ObjectListStateSql.Joins` (aliases `ol`, `rr`; needs `p` and the live expected copy `ef` from `EffectiveJoins`) and `ObjectListStateSql.State`.
- Produces: `GetDeviceProfileListItem` and `DeviceProfileQueryResponse` gain a trailing `ObjectListState ObjectListState`. List fields `expectedFirmwareId` (Identifier, equals) and `objectListDiffers` (Text, equals, `"true"`).
- Produces: `FirmwareObjectListPermissions.Update`.

- [ ] **Step 1: Write the shared cases** in `ObjectListCases` as `TheoryData<string, CosemObjectRow[]?, CosemObjectRow[]?, ObjectListState>`:

| Name | Firmware rows | Device rows | State |
|---|---|---|---|
| no list | null | `(8, 0-0:1.0.0.255, 0)` | `NoFirmwareList` |
| no list, not discovered | null | null | `NoFirmwareList` |
| not discovered | `(8, 0-0:1.0.0.255, 0)` | null | `NotDiscovered` |
| equal, other order | A, B | B, A | `Matches` |
| both empty | empty | empty | `Matches` |
| missing | A, B | A | `Differs` |
| extra | A | A, B | `Differs` |
| other version | A v0 | A v1 | `Differs` |
| same OBIS, other class | `(1, X, 0)` | `(3, X, 0)` | `Differs` |

- [ ] **Step 2: Write failing tests.** `ObjectListComparisonTests` (no database): `State_matches_the_case` over the cases; `Differences_are_grouped_and_sorted` (missing, extra and other version in one comparison; an object in other version appears in neither of the other two groups). `ObjectListStateTests`: `Sql_state_matches_the_case` over the **same** cases, asserting both the list item and `GetDeviceProfileByDeviceIdQueryCommand`; `Access_modes_alone_never_differ`; `No_expected_firmware_is_NoFirmwareList`; `Removed_firmware_copy_is_NoFirmwareList`; `Differs_filter_returns_only_differs` (one device in each state, `Count` asserted too); `Firmware_filter_returns_devices_expecting_it`. `FirmwareObjectListSchemaTests`: `Backfill_adds_a_read_record_with_null_firmware` (insert `cn.cosem_object` rows, run the migration's backfill SQL, expect the rows' `read_at_utc`, their count and a null firmware).
- [ ] **Step 3: Run** PG with `~ObjectListComparisonTests|FullyQualifiedName~ObjectListStateTests|FullyQualifiedName~FirmwareObjectListSchemaTests`. Expected: FAIL (types missing).
- [ ] **Step 4: Implement the domain and EF mapping.** `Objects` is `OwnsMany`, as `DeviceModelProfile.FirmwareConnections`. `ReplaceWith` changes rows in place: drop the absent, update the version of the kept, add the new. Never clear and re-add, since EF refuses two tracked rows with one key. The feature configuration is `Audited().Versioned().Permissions(FirmwareObjectListPermissions.Update)` with the category and singular name, and neither `SoftDeletable()` nor `Scoped()`. The root has no view configuration.
- [ ] **Step 5: Add the migration** and append the backfill as one `internal const string BackfillReadRecords` that `Up` runs and the test calls:

```sql
INSERT INTO cn.device_object_list_read (device_profile_id, read_at_utc, object_count, firmware)
SELECT device_profile_id, max(read_at_utc), count(*)::int, NULL FROM cn.cosem_object GROUP BY device_profile_id
ON CONFLICT DO NOTHING;
```

- [ ] **Step 6: Implement `ObjectListStateSql`** and use it in the list, its count query and the detail. The count query now needs `EffectiveJoins` too, for `ef`; all these joins are one-to-one, so the count does not change.

```sql
-- Joins
LEFT JOIN cn.firmware_object_list ol ON ol.firmware_version_id = ef.firmware_version_id
LEFT JOIN cn.device_object_list_read rr ON rr.device_profile_id = p.id
-- State
CASE WHEN ol.firmware_version_id IS NULL THEN 'NoFirmwareList'
     WHEN rr.read_at_utc IS NULL THEN 'NotDiscovered'
     WHEN EXISTS (SELECT 1 FROM cn.firmware_cosem_object x WHERE x.firmware_version_id = ol.firmware_version_id
                  AND NOT EXISTS (SELECT 1 FROM cn.cosem_object y WHERE y.device_profile_id = p.id
                                  AND y.class_id = x.class_id AND y.obis = x.obis AND y.version = x.version))
       OR EXISTS (SELECT 1 FROM cn.cosem_object y WHERE y.device_profile_id = p.id
                  AND NOT EXISTS (SELECT 1 FROM cn.firmware_cosem_object x WHERE x.firmware_version_id = ol.firmware_version_id
                                  AND x.class_id = y.class_id AND x.obis = y.obis AND x.version = y.version))
     THEN 'Differs' ELSE 'Matches' END
```

- [ ] **Step 7: Add the texts**: the four state names as enum value texts ("No firmware list", "Not discovered", "Matches", "Differs"), field texts "Object list", "Object list differs" and "Firmware". The list column shows as plain text; the detail field is hidden in the generated view, since the panel shows it.
- [ ] **Step 8: Run** the Step 3 filter, then `~DeviceProfile|FullyQualifiedName~FirmwareConnectionTests|FullyQualifiedName~MigrationPinTests` and the solution build. Expected: PASS, 0 warnings.
- [ ] **Step 9: Commit** "Compare a device's objects with its firmware's list".

### Task 2: One store for a meter's object list

**Files:**
- Create: `C/Infrastructure/CosemRequests/{IObjectListStore,ObjectListStore}.cs`
- Modify: `C/Infrastructure/CosemRequests/{CosemRequestQueue,ICosemRequestQueue}.cs`, `C/Infrastructure/Dlms/Reading/OnlineDevices.cs`, `C/Infrastructure/Dlms/Cosem/CosemRequestWorker.cs`, `C/Infrastructure/Dlms/ConnectorListenerExtensions.cs`
- Modify: `tests/Sergin.MeterMinder.Connector.IntegrationTests/Support/InMemoryCosemRequestQueue.cs`, `.../Connector/OnlineDevicesTests.cs`
- Test: `tests/Sergin.MeterMinder.IntegrationTests.All/Connector/{ObjectListStoreTests,CosemRequestQueueTests}.cs`

**Interfaces:**
- Consumes: `cn.device_object_list_read` (Task 1).
- Produces:

```csharp
public interface IObjectListStore
{
    /// <summary>The reported firmware an automatic read should run under, or null when none is due.</summary>
    Task<string?> FindDueAsync(Guid profileId, DateTime connectedAtUtc, DateTime utcNow, CancellationToken cancellationToken);

    /// <summary>Replaces the profile's rows and read record in one transaction. False when the answer is malformed; nothing changes then.</summary>
    Task<bool> StoreAsync(Guid profileId, string resultXml, DateTime connectedAtUtc, DateTime readAtUtc, CancellationToken cancellationToken);

    /// <summary>Records a failed automatic read beside the last good one.</summary>
    Task RecordFailureAsync(Guid profileId, string firmware, DateTime failedAtUtc, CancellationToken cancellationToken);
}
```

- Produces: `internal static Task<ErrorOr<Success>> ObjectListStore.ReplaceAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid profileId, string resultXml, DateTime connectedAtUtc, DateTime readAtUtc, CancellationToken cancellationToken)`, the one replace both paths use.
- Produces: `ICosemRequestQueue.CompleteAsync(…, string? error, DateTime connectedAtUtc, CancellationToken)`; `OnlineDevices.Connected(DeviceConnection connection, DateTime connectedAtUtc)`; `OnlineDevices.TryGetConnected(string, out DeviceConnection?, out DateTime connectedAtUtc)`, which replaces the two-argument form.

- [ ] **Step 1: Write failing tests** in `ObjectListStoreTests`:
  - `Store_replaces_rows_and_writes_the_read_record` (time, count, firmware).
  - `Firmware_read_on_this_connection_is_stamped` and `Firmware_read_before_this_connection_stamps_null` (reported at 10:00, connected at 10:05). Review Focus 2.
  - `Store_never_touches_the_profiles_row_version`.
  - `Malformed_answer_keeps_rows_and_record`, `Empty_list_is_a_successful_read` (count 0, `read_at_utc` set, no rows).
  - `Failure_keeps_rows_and_last_good_read`, and `Store_clears_an_earlier_failure`.
  - `FindDue`: due on a first report; due on a changed report; due for a backfilled record with null firmware; null for the same firmware; null with no reported firmware; null when the firmware was reported before this connection; null 23 h 59 min after a failure under the same firmware; due 24 h after it; due at once when the firmware changed after the failure.
  - `Operator_and_automatic_paths_write_the_same` (one answer through `CompleteAsync`, one through `StoreAsync`: equal rows, equal record except the time).
- [ ] **Step 2: Run** PG `~ObjectListStoreTests`. Expected: FAIL (types missing).
- [ ] **Step 3: Implement.** Move `StoreObjectListAsync` and `AccessJson` out of `CosemRequestQueue` into `ReplaceAsync`, which also upserts the read record. The stamp is a subquery in that upsert: `(SELECT reported_firmware FROM cn.device_profile WHERE id = @ProfileId AND reported_firmware_at_utc >= @ConnectedAtUtc)`. A success nulls both failure columns. `CompleteAsync` keeps logging `connector.cosem.object_list_malformed` and still succeeds. The worker passes the start of the very connection it sent on. Register with `TryAddSingleton<IObjectListStore>` in `AddConnectorListener`, on the same connection string as the queue.
- [ ] **Step 4: Run** PG `~ObjectListStoreTests|FullyQualifiedName~CosemRequestQueueTests`, then LOOP. Expected: PASS.
- [ ] **Step 5: Commit** "Store a meter's object list with the firmware it was read under".

### Task 3: Automatic Discover at first contact

**Files:**
- Modify: `C/Infrastructure/Dlms/Reading/FirstContactReader.cs`
- Create: `tests/Sergin.MeterMinder.Connector.IntegrationTests/Support/InMemoryObjectListStore.cs`; register it in `ConnectorAndFleet`
- Modify: `tests/Sergin.MeterMinder.Connector.IntegrationTests/Connector/FirstContactReaderTests.cs` (constructor)
- Test: `tests/Sergin.MeterMinder.Connector.IntegrationTests/EndToEnd/AutomaticDiscoverTests.cs`

**Interfaces:**
- Consumes: `IObjectListStore`, `OnlineDevices.Connected(connection, connectedAtUtc)` (Task 2); `CosemRequestSender.Interpret(CosemOperation, string[])` (existing), which already joins blocks and names refusals.
- Produces: `InMemoryObjectListStore` with `string? DueFirmware` (default null, so other loopback tests send no extra read), `Stored` and `Failures`.

- [ ] **Step 1: Write failing tests** in `AutomaticDiscoverTests`:
  - `Due_meter_is_discovered_after_its_firmware`: one stored answer. Parsed by `CosemObjectListParser` it holds more than 25 objects, `15/0-0:40.0.0.255` and `1/1-0:0.2.0.255` among them; `OnlineDevices.Failures` is empty.
  - `Block_transfer_answer_is_stored_whole`: the raw response count for that read is above 1 at the test's PDU size, and the parsed list equals the simulator's. If the simulator answers in one block at PDU 1024, let `AddReady` take a max PDU size and use 256.
  - `Not_due_sends_no_object_list_read`.
  - `Refused_firmware_read_sends_no_object_list_read` (`FirmwareVersion` empty, `DueFirmware` set).
  - `Failed_read_is_recorded_and_the_first_read_stands`: a store whose `StoreAsync` answers false. Expect one failure at step `discover-objects`, the reading and the firmware recorded, one `RecordFailureAsync`, and the meter online. Review Focus 1.
- [ ] **Step 2: Run** LOOP `--filter "FullyQualifiedName~AutomaticDiscoverTests"`. Expected: FAIL.
- [ ] **Step 3: Implement.** Take `connectedAtUtc` from `clock` first thing in `OnConnectedAsync`. `ReadFirmwareAsync` returns whether it recorded a text. When it did, a new `DiscoverObjectsAsync(string id, DeviceContext device, DateTime connectedAtUtc, CancellationToken)` calls `FindDueAsync`, sends `Get(15, "0-0:40.0.0*255")`, runs `Interpret(CosemOperation.Get, …)`, then `StoreAsync`. No association, a refusal, an unreadable answer or a false from the store calls `RecordFailureAsync` and is logged at `discover-objects`, like `ReadFirmwareAsync`. Cancellation records nothing. An error from `FindDueAsync` or `RecordFailureAsync` itself is only logged.
- [ ] **Step 4: Run** all of LOOP. Expected: PASS.
- [ ] **Step 5: Commit** "Read a meter's object list when its firmware is new".

### Task 4: Read and hand edit a firmware's list

**Files:**
- Create: Contracts `C/Application.Contracts/FirmwareObjectLists/Commands/{Create,Add,Remove,ChangeVersion,Clear,Delete,GetOne,GetAudit,GetHeader}/…` with handlers, validators and configurations in the mirrored folders
- Create: `C/Application/FirmwareObjectLists/IFirmwareObjectListQueryRepository.cs`, `C/Infrastructure/FirmwareObjectLists/Repositories/Queries/FirmwareObjectListQueryRepository.cs`
- Modify: `tests/Sergin.MeterMinder.IntegrationTests.All/Commands/Types/MigrationPinTests.cs`
- Test: `tests/Sergin.MeterMinder.IntegrationTests.All/Connector/FirmwareObjectListCommandTests.cs`

**Interfaces:**
- Consumes: `FirmwareObjectList`, `IFirmwareObjectListRepository`, `FirmwareObjectListPermissions.Update` (Task 1).
- Produces, all with `FirmwareObjectListPermissions.Update`:
  - `CreateFirmwareObjectListCommand(FirmwareVersionReference FirmwareVersionId, DeviceProfileId? DeviceProfileId) : ICreateCommand`. Null makes an empty `Manual` list. Task 5 implements a given device; until then the validator refuses it.
  - `AddFirmwareObjectCommand(FirmwareVersionReference Id, int ClassId, string Obis, int Version)`, `RemoveFirmwareObjectCommand(FirmwareVersionReference Id, int ClassId, string Obis)`, `ChangeFirmwareObjectVersionCommand(FirmwareVersionReference Id, int ClassId, string Obis, int Version)`, `ClearFirmwareObjectListCommand(FirmwareVersionReference Id)`: each an `ITransitionCommand` with its extra properties `NotShown`, as `SetFirmwareConnectionCommand`.
  - `DeleteFirmwareObjectListCommand(FirmwareVersionReference Id) : IDeleteCommand`.
- Produces, all with `DeviceModelProfilePermissions.Read`:
  - `GetFirmwareObjectListQueryCommand(FirmwareVersionReference Id) : IGetOneQuery`, versioned → `FirmwareObjectListResponse(Guid Id, FirmwareObjectListSource Source, Guid? PromotedFromProfileId, string? PromotedFromDeviceText, DateTime? PromotedReadAtUtc, DateTime ChangedAtUtc, IReadOnlyList<CosemObjectRow> Objects)`, objects sorted by class then OBIS; not found when there is no list.
  - `GetFirmwareObjectListAuditQueryCommand(FirmwareVersionReference Id) : IAuditQuery`.
  - `GetFirmwareObjectListHeaderQueryCommand(Guid FirmwareVersionId) : ICollectionTarget<FirmwareObjectList>` → `FirmwareObjectListHeader(Guid FirmwareVersionId, string Version, Guid DeviceModelId, string? ModelName, Guid? ManufacturerId, bool HasList, int DevicesExpecting, int DevicesDiffering)`; not found for a missing or removed copy. Both counts read live profiles, through `ObjectListStateSql`.

- [ ] **Step 1: Write failing tests**: `Create_makes_an_empty_manual_list`, `Create_twice_is_refused`; `Add_stores_and_sets_manual` (starting from a list `FirmwareObjectList.Promote` built: the promoted fields become null); `Add_bounds` (class -1 and 65536, version -1 and 256, OBIS `1-0:1.8.0`, `1-0:1.8.0.256` and `abc` refused under their property name; 0, 65535 and 255 accepted); `Obis_spellings_are_one_object` (`1.0.1.8.0.255`, `01-0:1.8.0.255` and `1-0:1.8.0*255` store or collide as `1-0:1.8.0.255`), Review Focus 3; `Add_duplicate_is_refused`; `Remove_and_change_version_of_an_absent_object_are_refused`; `Replace_with_the_same_objects_keeps_keys_and_moves_versions` (repository level, `ReplaceWith`), Review Focus 4; `Clear_keeps_an_empty_list` and `Delete_leaves_none` (a discovered device goes to `Differs` and to `NoFirmwareList`); `List_can_be_created_again_after_delete`; `Stale_version_is_refused` for Add; `Without_update_right_is_forbidden` for each command; `Removed_firmware_is_not_found_and_refuses_every_command`; `Header_counts_expecting_and_differing`.
- [ ] **Step 2: Run** PG `~FirmwareObjectListCommandTests`. Expected: FAIL.
- [ ] **Step 3: Implement.** Validators check the bounds, then that the firmware copy is live. Handlers normalize with `Obis.Format(Obis.Parse(text).Value)` before they call the aggregate, and turn its false into `Error.Conflict` (duplicate) or `Error.NotFound` (absent) with a text key. The primary key is the guarantee against two creates at once.
- [ ] **Step 4: Add** `AddFirmwareObject`, `ChangeFirmwareObjectVersion`, `ClearFirmwareObjectList`, `DeleteFirmwareObjectList` and `RemoveFirmwareObject` to `GuardedNames`, and rename the pin test to count forty commands.
- [ ] **Step 5: Run** PG `~FirmwareObjectListCommandTests|FullyQualifiedName~MigrationPinTests|FullyQualifiedName~PermissionGroupTitleTests`. Expected: PASS.
- [ ] **Step 6: Commit** "Edit a firmware version's object list by hand".

### Task 5: Promote a device's list

**Files:**
- Create: `C/Domain/FirmwareObjectLists/PromoteRule.cs`, `C/Application.Contracts/FirmwareObjectLists/Commands/Promote/…` with handler, validator and configuration
- Create: `C/Application/FirmwareObjectLists/{PromoteCheck,IDeviceObjectListReader}.cs`; implement the reader in `FirmwareObjectListQueryRepository`
- Modify: the Create handler and validator (Task 4), `C/Domain/DeviceProfiles/DeviceProfile.cs` (`TrimFirmware` becomes public), `C/Application.Contracts/DeviceProfiles/Commands/Cosem/GetCosemObjectListQueryCommand.cs` and its handler, `C/Infrastructure/DeviceProfiles/Repositories/Queries/CosemRequestQueryRepository.cs`, `MigrationPinTests.cs`
- Test: `tests/Sergin.MeterMinder.IntegrationTests.All/Connector/PromoteObjectListTests.cs`; update `CosemObjectListQueryTests.cs`

**Interfaces:**
- Consumes: Tasks 1 and 4; `DeviceProfileScopeCheck` (existing).
- Produces: `enum PromoteBlock { None, NoExpectedFirmware, FirmwareNotReported, FirmwareDiffers, NotDiscovered, DiscoveredUnderOther }` and `static PromoteBlock PromoteRule.Evaluate(string? expectedVersion, string? reportedFirmware, DateTime? readAtUtc, string? readFirmware)`. The checks run in the enum's order. `expectedVersion` is null when no live copy exists, and is compared after `DeviceProfile.TrimFirmware`.
- Produces: `PromoteCosemObjectListCommand(FirmwareVersionReference Id, DeviceProfileId DeviceProfileId) : ITransitionCommand<FirmwareObjectList, FirmwareVersionReference>`, `DeviceProfileId` `NotShown`; `CreateFirmwareObjectListCommand` now accepts a device.
- Produces: `IDeviceObjectListReader.GetAsync(DeviceProfileId, CancellationToken)` → `DeviceObjectList(DateTime? ReadAtUtc, string? Firmware, IReadOnlyList<CosemObjectRow> Objects)`, read in **one** SQL statement so a Discover cannot fall between the record and the rows.
- Produces: `CosemObjectListResponse(DateTime? ReadAtUtc, IReadOnlyList<CosemDiscoveredObject> Objects, FirmwareComparisonView Firmware)` with `FirmwareComparisonView(Guid? FirmwareVersionId, string? Version, string? ReportedFirmware, string? ReadFirmware, IReadOnlyList<CosemObjectRow>? Objects, ObjectListComparison Comparison, PromoteBlock PromoteBlock)`. `ReadAtUtc` now comes from the read record. `Objects` there is null without a firmware list. This query and `PromoteCheck` both call `PromoteRule`.

- [ ] **Step 1: Write failing tests**: `Rule_order` (one case per `PromoteBlock` value, plus an expected version stored with trailing spaces that matches); `Promote_replaces_the_whole_list` (3 old rows, 2 device rows: exactly the 2 remain; source `Promoted` with the device text and read time; the device then `Matches`); `Create_from_device_makes_a_promoted_list`; `Promote_refused` for each block, the list unchanged; `Null_stamp_is_refused` (Review Focus 2); `Promote_for_a_firmware_the_device_does_not_expect_is_refused`; `Stale_list_version_is_refused_and_keeps_the_list`; `Create_from_device_when_a_list_exists_is_refused`; `Device_out_of_reach_reads_as_missing`; `Devices_read_only_on_another_scope_is_refused`; `Empty_device_list_can_be_promoted`; `Query_and_list_column_agree` over the Task 1 cases (`Firmware.Comparison.State` equals the list item's `ObjectListState`).
- [ ] **Step 2: Run** PG `~PromoteObjectListTests`. Expected: FAIL.
- [ ] **Step 3: Implement.** `PromoteCheck` adds, for both commands: the firmware copy is live, `DeviceProfileScopeCheck` with `DeviceProfilePermissions.Read`, `Id` is the device's expected firmware, and `PromoteRule` is `None`. Each refusal uses the block's name as its code and has its own text. The handler evaluates `PromoteRule` again on what `GetAsync` returned, since the validator only advises.
- [ ] **Step 4: Update** `CosemObjectListQueryTests.InsertAsync` and any other test that inserts `cn.cosem_object` directly to write the read record too (`git grep -l "INSERT INTO cn.cosem_object" tests`). Add `PromoteCosemObjectList` to `GuardedNames` (forty-one).
- [ ] **Step 5: Run** PG `~PromoteObjectListTests|FullyQualifiedName~CosemObjectListQueryTests|FullyQualifiedName~FirmwareObjectListCommandTests|FullyQualifiedName~MigrationPinTests`. Expected: PASS.
- [ ] **Step 6: Commit** "Promote a device's discovered objects to its firmware's list".

### Task 6: Device profiles list, with filters from a link

**Files:**
- Modify (SharedKernel submodule, branch `feature/list-initial-filters`): `src/SharedKernel/Sergin.SharedKernel.Presentation.Blazor/Aggregates/Views/SerginGeneratedListView.razor.cs`, `.../Views/Parts/{GeneratedListBody.razor.cs,GeneratedFilterState.cs}`, that project's `CLAUDE.md`
- Create: `src/SharedKernel/Sergin.SharedKernel.Presentation.Blazor/Aggregates/Model/InitialListFilter.cs`
- Create: `C/Presentation.Blazor/DeviceProfiles/Components/{DeviceObjectListDiffersFilter,DeviceExpectedFirmwareFilter}.razor(.cs)`, `C/Presentation.Blazor/DeviceProfiles/Pages/DeviceProfileListPage.razor.cs`
- Create: `GetFirmwareVersionOptionsQueryCommand` slice in `C/Application.Contracts/DeviceProfiles/Commands/GetFirmwareOptions/` and its mirrors
- Modify: `DeviceProfileListPage.razor`, `DeviceProfileViewConfiguration.cs`
- Test: `tests/Sergin.MeterMinder.IntegrationTests.All/SharedKernel/ListInitialFilterTests.cs` (probes as in `ListTextFilterProbeTypes.cs`), `.../Connector/DeviceProfileListPageTests.cs`

**Interfaces:**
- Consumes: list fields `expectedFirmwareId` and `objectListDiffers` (Task 1).
- Produces: `sealed record InitialListFilter(string FieldId, string Value, string Label)`; `SerginGeneratedListView.InitialFilters` and `GeneratedListBody.InitialFilters` (`IReadOnlyList<InitialListFilter>?`), applied once, before the first load, through `GeneratedFilterState.Seed(IReadOnlyList<InitialListFilter>)`. The chip shows `Label` until the field's value changes. An undeclared field, or an Identifier value that is not a Guid, is ignored.
- Produces: `GetFirmwareVersionOptionsQueryCommand() : ICollectionTarget<DeviceProfile>`, `DeviceProfilePermissions.Read` → `IReadOnlyList<FirmwareVersionOption(Guid Id, string Version, string? ModelName)>`, live copies ordered by model then version.
- Produces: the URL contract `/cn/device-profiles?firmware={guid}` with an optional `&differs=true`.

- [ ] **Step 1: Write failing SharedKernel tests**: `Initial_filters_are_sent_with_the_first_load`, `Chip_shows_the_given_label_before_the_panel_opens`, `Removing_the_chip_clears_the_filter`, `Unknown_field_and_bad_guid_are_ignored`, `Without_initial_filters_nothing_changes`.
- [ ] **Step 2: Run** PG `~ListInitialFilterTests`. Expected: FAIL.
- [ ] **Step 3: Implement** in SharedKernel. Run `~ListInitialFilterTests|FullyQualifiedName~ListTextFilterTests|FullyQualifiedName~GeneratedViewProbeTests`. Expected: PASS. Commit **inside `src/SharedKernel`** on the new branch: "Open a generated list with filters already set".
- [ ] **Step 4: Write failing page tests**: `List_shows_the_object_list_state`; `Link_filters_by_firmware_and_differs` (a prerendered GET of `?firmware={id}&differs=true` shows only the differing device, and chips "Firmware: ITF… · 1.1.0" and "Object list differs: Yes"); `Link_with_an_unknown_firmware_shows_no_rows_and_does_not_fail`; `Link_with_a_malformed_firmware_shows_the_whole_list`.
- [ ] **Step 5: Implement.** The differs filter follows `DeviceFirmwareMismatchFilter`. The firmware filter is a `MudAutocomplete` over the options query, labelled "{model} · {version}", and implements `IListFilterLabel`. The page takes `firmware` as a **string** query parameter: a malformed `Guid` parameter would throw. It resolves the label before it renders the list; an id with no option is still sent, with the id as its label.
- [ ] **Step 6: Run** PG `~DeviceProfileListPageTests|FullyQualifiedName~DeviceProfileListTests|FullyQualifiedName~AggregateView`. Expected: PASS.
- [ ] **Step 7: Commit** the submodule pointer with the Connector change: "Find devices whose object list differs".

### Task 7: COSEM page: tree, differences, promote

**Files:**
- Modify: `C/Presentation.Blazor/DeviceProfiles/Cosem/{CosemTreeSource.cs,CosemPage.razor,CosemPage.razor.cs,CosemObjectTree.razor,CosemObjectTree.razor.cs,CosemUiTexts.cs}`
- Create: `C/Presentation.Blazor/DeviceProfiles/Cosem/CosemDifferences.razor(.cs)`
- Test: `tests/Sergin.MeterMinder.IntegrationTests.All/Connector/{CosemTreeSourceTests,CosemPageObjectListTests}.cs`

**Interfaces:**
- Consumes: `CosemObjectListResponse.Firmware` (Task 5), `GetFirmwareObjectListQueryCommand` (Task 4), `PromoteCosemObjectListCommand` and `CreateFirmwareObjectListCommand` (Task 5).
- Produces: `CosemTreeSource` gains `string? FirmwareVersion`; `CosemTreeSource.From(CosemObjectListResponse, CosemObjectList)` keeps its signature.

- [ ] **Step 1: Write failing `CosemTreeSourceTests`** (no database): `Device_list_wins`; `Successful_empty_read_is_an_empty_tree` (`ReadAtUtc` set, `Objects` empty, although a firmware list exists); `Firmware_list_when_not_discovered` (`FirmwareVersion` "1.1.0", `ReadAtUtc` null, the standard's keys kept for known objects); `Firmware_rows_keep_every_get` (`MeterAllowsRead` true for every attribute); `Standard_when_neither`.
- [ ] **Step 2: Write failing `CosemPageObjectListTests`** (`LiveCosemPage` where a click is needed): `Caption_names_the_firmware_list` ("From firmware 1.1.0 list"); `Differs_shows_the_three_groups` (missing, extra and "0 → 1"); `Matches_shows_a_closed_panel`; `Other_states_say_why` ("This device's firmware has no object list.", "Discover this meter first."); `Meter_that_listed_nothing_shows_the_caption_and_discover` without the free-form right (Review Focus 5); `Promote_hidden_without_the_update_right`; `Promote_disabled_says_why` for each `PromoteBlock`; `Promote_confirms_counts_then_replaces`; `Promote_without_a_list_says_creates`; `Promote_refused_as_stale_reloads_and_tells`.
- [ ] **Step 3: Run** PG `~CosemTreeSourceTests|FullyQualifiedName~CosemPageObjectListTests`. Expected: FAIL.
- [ ] **Step 4: Implement.** `CosemDifferences` is a `MudPaper` with one table (group, class id and name, OBIS, firmware version, device version), shown above the tree grid. The "No guided commands" alert shows only when the tree is empty **and** `source.ReadAtUtc` is null. The promote button sits beside Discover, disabled while a run is active. On click it reads the firmware list with `SendVersionedAsync`, confirms, then sends Promote at that version, or Create when the list is not found. After success it reads the object list again. Exact texts:
  - Button: "Use as firmware {Version} list".
  - Confirm: "Replaces {Old} objects of firmware {Version} with {New} from {Device} (Discovered {Time})."; without a list, "Creates the firmware {Version} list with {New} objects from {Device}."
  - Reasons: "No expected firmware", "The meter has not reported its firmware", "Meter reports {Reported}, expects {Expected}", "Discover first", "Discovered under {Read}; Discover again", and with a null read firmware "Discovered before its firmware was read; Discover again".
- [ ] **Step 5: Run** the Step 3 filter and PG `~CosemPage`. Expected: PASS.
- [ ] **Step 6: Commit** "Show how a meter's objects differ from its firmware's list".

### Task 8: Firmware list page, model table and device panel

**Files:**
- Create: `C/Presentation.Blazor/FirmwareObjectLists/Pages/FirmwareObjectListPage.razor(.cs)`, `.../Components/FirmwareObjectDialog.razor(.cs)`, `.../FirmwareObjectListUiTexts.cs`
- Modify: `DeviceModelConnectionPanel.razor(.cs)`, `FirmwareConnectionItem` (trailing `int? ObjectCount, FirmwareObjectListSource? ObjectListSource`) and its SQL in `DeviceModelProfileQueryRepository.cs`, `DeviceConnectionPanel.razor(.cs)`
- Test: `tests/Sergin.MeterMinder.IntegrationTests.All/Connector/FirmwareObjectListPageTests.cs`; extend `DeviceModelConnectionPanelTests.cs` and `DeviceConnectionPanelTests.cs`

**Interfaces:**
- Consumes: Task 4's queries and commands, Task 6's URL contract, `DeviceProfileQueryResponse.ObjectListState` (Task 1).

- [ ] **Step 1: Write failing tests**: `Page_shows_source_counts_and_sorted_objects`; `Promoted_header_names_device_and_time` ("Promoted from {device}, discovered {time}") and `Manual_header` ("Edited by hand"); `Counts_link_to_the_filtered_list` (exact hrefs `/cn/device-profiles?firmware={id}` and `…&differs=true`); `No_list_offers_create`; `Unknown_or_removed_firmware_is_not_found`; `Without_update_right_no_actions`; `Without_read_right_is_refused`; `Add_dialog_shows_errors_under_fields_and_keeps_input`; `Stale_edit_reloads_and_keeps_the_dialog`; `Clear_and_delete_confirm`. Panels: `Model_table_shows_count_and_source`, `Model_table_shows_create_without_a_list`, `Device_panel_shows_the_state_chip` (all four states), `Chip_links_to_cosem_only_with_cosem_read`.
- [ ] **Step 2: Run** PG `~FirmwareObjectListPageTests|FullyQualifiedName~ConnectionPanelTests`. Expected: FAIL.
- [ ] **Step 3: Implement** the page at `@page "/cn/firmware-versions/{Id:guid}/objects"` with `SerginPageLayout`. The breadcrumb trail goes through the DM model page when `ManufacturerId` is known. The table is a `MudTable` with a filter box (class name or OBIS) and rows of class id and name (`CosemInterfaceClasses`), OBIS, version, Change version, Remove. One dialog serves Add and Change version; it handles a stale version as `SetFirmwareConnectionDialog` does. History opens `ShowInfoAsync` with the audit query.
- [ ] **Step 4: Implement** the panels. Model table column "Object list": "{Count} objects · {Source}" with Open, or "—" with Create for a holder of the update right; both link to the page, where Create list is. The device panel's firmware strip gets an "Object list" row: a chip, `Color.Success` for `Matches`, `Color.Warning` for `Differs`, default otherwise, linking to `/cn/devices/{dmDeviceId}/cosem`.
- [ ] **Step 5: Run** the Step 2 filter, then the build. Expected: PASS, 0 warnings.
- [ ] **Step 6: Commit** "Add the firmware object list page".

### Task 9: Simulator, seed, documents and the full run

**Files:**
- Modify: `tools/Sergin.MeterMinder.DeviceSimulator/{SimulatorOptions.cs,SimulatorFleet.cs,appsettings.json}`, `.../Meters/{SimulatedMeter,SimulatedMeterServer}.cs`
- Modify: `docker-compose/.files/seed/{dev-seed.sql,dev-seed-users.sql}`, `docker-compose/CLAUDE.md`, `src/Modules/Connector/CLAUDE.md`, `docs/architecture/aggregate-features.md` (state table)
- Test: `tests/Sergin.MeterMinder.Connector.IntegrationTests/Simulator/{SimulatorObjectListTests,SeededFirmwareListTests}.cs`, `tests/Sergin.MeterMinder.IntegrationTests.All/Connector/AutomaticDiscoverStateTests.cs`

**Interfaces:**
- Consumes: everything above.
- Produces: `SimulatorOptions.ObjectListMismatchShare` (0 to 1, default 0, validated as `MismatchShare` is). That share of the meters, counted from the **last** serial so it does not overlap `MismatchShare`, leaves out `1/0-0:96.1.5.255` and lists `1/0-0:96.1.4.255` with version 1.

- [ ] **Step 1: Write failing tests**: `Mismatch_share_drops_one_object_and_moves_one_version` (4 meters, share 0.5: the last two differ from the first two by exactly one missing object and one other version, through `ObjectListComparison`); `Share_outside_zero_to_one_fails_start`; `Seeded_list_equals_the_simulators` (the rows between `-- firmware-objects:begin` and `-- firmware-objects:end` in `dev-seed.sql` equal the default simulator's object list; the failure message prints the rows to paste).
- [ ] **Step 2: Run** LOOP `--filter "FullyQualifiedName~SimulatorObjectListTests|FullyQualifiedName~SeededFirmwareListTests"`. Expected: FAIL.
- [ ] **Step 3: Implement** the option. Seed a `Manual` list for firmware `1.0.0` of every seeded model with an `SRG00107%` device, inside the `have_connector_copy` block with `ON CONFLICT DO NOTHING`, and only when `to_regclass('cn.firmware_object_list')` is not null. In `dev-seed-users.sql`, grant `permission.cn.firmware-object-lists.update` to the roles that hold `cosem-write`.
- [ ] **Step 4: Write `AutomaticDiscoverStateTests`** (Postgres store and directory, the reader over loopback): `First_connection_ends_in_Matches`; `Mismatching_meter_ends_in_Differs`; `Second_connection_reads_the_list_once` (`read_at_utc` unchanged); `Changed_firmware_reads_again`. Run PG `~AutomaticDiscoverStateTests`. Expected: PASS.
- [ ] **Step 5: Update the documents.** Connector `CLAUDE.md`: the new aggregate, the read record and its stamp rule, the state SQL with its C# twin, the `discover-objects` step with its 24 hour limit, promote, the page, the tree order, the unscoped counts, and the deploy order (migrate with `Hosts.All` before a Connector of this version starts). `docker-compose/CLAUDE.md`: the seeded list and `Simulator__ObjectListMismatchShare=0.1`.
- [ ] **Step 6: Run everything**: solution build, all of PG, all of LOOP, `Sergin.Administration.UserAccess.UnitTests` and `Sergin.Dlms.Tests`. Expected: PASS, 0 warnings.
- [ ] **Step 7: Check in a browser** with `Hosts.All`, the Connector and the simulator at `ObjectListMismatchShare=0.1`: the profiles list, a differing device's COSEM page, promote and its confirm, the firmware page, the count links, both panels. Use one `fa` page to check the texts. Restore the seeded list afterwards.
- [ ] **Step 8: Commit** "Seed and document firmware object lists", then run `graphify update .` and the repair script.

## After the last task

The SharedKernel PR (`feature/list-initial-filters`) merges first. Then the pointer moves to its merge commit in this branch, and the MeterMinder PR follows. Pushing and both PRs need the user's OK.
