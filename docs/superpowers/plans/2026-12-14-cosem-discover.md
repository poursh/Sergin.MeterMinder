# COSEM Discover (step 2) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Read a meter's Association LN `object_list`, store it per device profile, and let the COSEM page's tree show the meter's own objects in place of the standard list.

**Architecture:** The Connector parses and stores the list inside `CosemRequestQueue.CompleteAsync`, in the transaction that marks any successful Get of 15 / `0-0:40.0.0.255` / 2 Succeeded, into a new plain table `cn.cosem_object`. A new task command `ReadCosemObjectListCommand` queues that Get; a new query `GetCosemObjectListQueryCommand` reads the stored rows. The page picks the stored list when present, else the standard list, and maps discovered objects onto the existing class table and row commands; access rights only hide Gets, never add writes.

**Tech Stack:** .NET 10, Blazor Server + MudBlazor 9.12, PostgreSQL (Npgsql + Dapper raw SQL), EF Core migrations, xUnit, Gurux SimpleXml result format.

**Spec:** `docs/superpowers/specs/2026-12-14-cosem-page-redesign-design.md`, section "Step 2: Discover" (plus "Interface class table", "Anti-goals", page header layout).

## Global Constraints

- Every warning is an error (`AnalysisMode=All`, SonarAnalyzer, nullable). Code must pass analysis first time.
- `.razor` holds markup only; all C# in the `.razor.cs` partial. No `@code`.
- Blazor injects `ISerginDispatcher` only, never `ISender`/`IMediator`.
- Every visible text is a `TextDefinition`/`FieldText`; Blue Book identifiers (`logical_name`) stay raw, as step 1 does.
- New ids use `Guid.CreateVersion7()`.
- Every write command has a FluentValidation validator next to its handler.
- Raw SQL reading `cn.device_profile` adds `deleted_at_utc IS NULL`.
- New migration file: change to a file-scoped namespace; leave `.Designer.cs` and the snapshot alone.
- The Connector host never migrates; it reaches `cn.cosem_object` only through `CosemRequestQueue`'s raw Npgsql connection.
- Task name, verbatim: `cn.device-profile.read-cosem-object-list`, permission `cosem-read` (`DeviceProfilePermissions.CosemRead`).
- Table, verbatim: `cn.cosem_object (device_profile_id, class_id, version, obis, attribute_access jsonb, method_access jsonb, read_at_utc)`, primary key `(device_profile_id, obis, class_id)`. Plain table, no aggregate features.
- Object list address, verbatim: class 15, `0-0:40.0.0.255`, attribute 2. Match the dotted spelling `0.0.40.0.0.255` too.
- Caption texts, verbatim shape: "From the meter, read {ReadAt}" and "{Standard} standard list" (renders "FID2 standard list").
- Anti-goal: discovered objects never widen writes. Set/Action buttons come only from the standard catalog matching class id, OBIS and index (already the rule in `CosemRowCommands.Entries`), or from free-form rights.
- Unknown class id: rows "attribute 1…n", Get only; n = highest attribute id in the discovered access rights, or one row "attribute 2" when none.
- Pins: `tests/Sergin.MeterMinder.IntegrationTests.All/Tasks/task-names.txt` and `.../Commands/Types/catalog-keys.txt` regenerate from a full (unfiltered) test run.
- Commits under the user's identity, no `Co-Authored-By` trailer.
- Work in worktree `.claude/worktrees/cosem-discover`, branch `feature/cosem-discover`.

## Review Focus

1. **Malformed or partial object_list** (a meter answers an unexpected shape, or a truncated block): the request stays Succeeded, nothing is stored, the previous list survives, a warning is logged. Test in Task 3.
2. **Association LN version 3 bitmap vs v0–v2 enum**: mode 5 means write-only under v2 (no Get) but read+authenticated-write under v3. A wrong table hides or shows Gets on the simulator (v3). Tests in Task 1.
3. **Dotted OBIS from free-form** (`0.0.40.0.0.255`) must still store the list. Test in Task 3.
4. **Profile switch while a Discover runs** (operator navigates to another device): the list reload must not show device A's list on device B. Covered by the page's existing generation counter; test in Task 6.
5. **Discovered list without the standard's names** (Generic device, or an OBIS the standard does not list): the tree shows the OBIS code, rows still work, and no Set/Run appears without free-form. Test in Task 6.

---

### Task 1: Domain — access modes, discovered object, fallback class

**Files:**
- Create: `src/Modules/Connector/Sergin.MeterMinder.Connector.Domain/DeviceStandards/Cosem/Discovery/CosemAccess.cs`
- Create: `src/Modules/Connector/Sergin.MeterMinder.Connector.Domain/DeviceStandards/Cosem/Discovery/CosemDiscoveredObject.cs`
- Modify: `src/Modules/Connector/Sergin.MeterMinder.Connector.Domain/DeviceStandards/Cosem/Classes/CosemInterfaceClasses.cs` (add `Fallback`)
- Test: `tests/Sergin.MeterMinder.Connector.IntegrationTests/Cosem/CosemAccessTests.cs`

**Interfaces:**
- Produces:
  - `public sealed record CosemAccessItem(byte Index, byte Mode) : IValueObject;`
  - `public sealed record CosemDiscoveredObject(ushort ClassId, byte Version, string Obis, IReadOnlyList<CosemAccessItem> Attributes, IReadOnlyList<CosemAccessItem> Methods) : IValueObject;` — `Obis` in `A-B:C.D.E.F`.
  - `public static class CosemAccess { public static bool CanRead(byte associationVersion, byte mode); public static byte VersionOf(IReadOnlyList<CosemDiscoveredObject> objects); }` — `VersionOf` returns the version of the list's own class 15 `0-0:40.0.0.255` entry, else 0.
  - `CosemInterfaceClasses.Fallback(ushort classId, byte attributeCount) -> CosemInterfaceClass` — key `"unknown"`, attributes 1..`attributeCount` (one attribute, index 2, when `attributeCount` is 0), no methods.

- [ ] **Step 1: Write the failing tests**

```csharp
[Theory]
[InlineData(2, 0, false)] [InlineData(2, 1, true)] [InlineData(2, 2, false)] [InlineData(2, 3, true)]
[InlineData(2, 4, true)]  [InlineData(2, 5, false)] [InlineData(2, 6, true)]
[InlineData(3, 0, false)] [InlineData(3, 1, true)] [InlineData(3, 2, false)] [InlineData(3, 5, true)] [InlineData(3, 7, true)]
public void Can_read_follows_association_version(byte version, byte mode, bool expected) =>
    Assert.Equal(expected, CosemAccess.CanRead(version, mode));

[Fact] public void Version_of_reads_own_association_entry() // list with (15, v3, "0-0:40.0.0.255") and (8, v0, ...) → 3
[Fact] public void Version_of_is_zero_without_association_entry()

[Fact] public void Fallback_lists_attributes_one_to_n()
{
    CosemInterfaceClass c = CosemInterfaceClasses.Fallback(9999, 4);
    Assert.Equal([1, 2, 3, 4], c.Attributes.Select(a => (int)a.Index));
    Assert.All(c.Attributes, a => Assert.Equal(string.Empty, a.Name));
    Assert.Empty(c.Methods);
}

[Fact] public void Fallback_without_rights_is_attribute_two() // Fallback(9999, 0).Attributes → single, Index 2
```

- [ ] **Step 2: Run, expect compile failure**

Run: `dotnet test tests/Sergin.MeterMinder.Connector.IntegrationTests/Sergin.MeterMinder.Connector.IntegrationTests.csproj --filter CosemAccessTests`
Expected: FAIL, `CosemAccess` not defined.

- [ ] **Step 3: Implement**

`CanRead`: version < 3 → mode ∈ {1, 3, 4, 6}; version ≥ 3 → `(mode & 1) == 1`. `Fallback(classId, n)`: n == 0 → one attribute, index 2; else indexes 1..n. Name and DataType `string.Empty`, `Static` false. Each doc comment names the Blue Book table it follows.

- [ ] **Step 4: Run tests, expect PASS**

- [ ] **Step 5: Commit** — `Add COSEM access modes and discovered objects to the Connector domain`

---

### Task 2: Infrastructure — object_list parser

**Files:**
- Create: `src/Modules/Connector/Sergin.MeterMinder.Connector.Infrastructure/CosemRequests/CosemObjectListParser.cs`
- Test: `tests/Sergin.MeterMinder.Connector.IntegrationTests/Cosem/CosemObjectListParserTests.cs`
- Test: `tests/Sergin.MeterMinder.Connector.IntegrationTests/EndToEnd/CosemRequestTests.cs` (add one test)

**Interfaces:**
- Consumes: `CosemDiscoveredObject`, `CosemAccessItem` (Task 1).
- Produces: `internal static class CosemObjectListParser { public static ErrorOr<IReadOnlyList<CosemDiscoveredObject>> Parse(string resultXml); }` (make it visible to the test project the way existing Infrastructure internals are; check `InternalsVisibleTo` in the csproj).
- Produces: `internal static class CosemObjectListAddress { public static bool Matches(ushort classId, string obis, byte index); }` in the same file — true for 15 / `0-0:40.0.0.255` or `0.0.40.0.0.255` / 2. Use `Obis.Parse` to normalize.

- [ ] **Step 1: Write failing tests**

```csharp
[Fact] public void Parses_object_with_access_rights()
// input: the sample XML from CosemResultFormatterTests.Object_list_becomes_table_with_headers
// expect one object: ClassId 8, Version 0, Obis "0-0:1.0.0.255",
//   Attributes [(1,1),(2,3)], Methods [(1,1)]

[Fact] public void Reads_first_two_elements_of_attribute_item_with_selectors()
// attribute item Structure Qty="03" (Int8, Enum, Array of selectors) → (id, mode) taken, selectors ignored

[Fact] public void Boolean_method_mode_becomes_zero_or_one()
// method item <Boolean Value="true" /> → Mode 1; "false" → 0

[Fact] public void Malformed_list_is_an_error()
// "<Structure Qty=\"00\" />", "<Array Qty=\"01\"><UInt8 Value=\"00\" /></Array>", "not xml" → IsError

[Fact] public void Empty_array_is_empty_list() // <Array Qty="00" /> → success, empty
```

EndToEnd (no Docker, against the simulator):

```csharp
[Fact]
public async Task Object_list_get_parses()
{
    await using ConnectorAndFleet system = await StartWithOneMeterAsync();
    Guid id = system.Requests.Add(Meter, CosemOperation.Get, 15, "0-0:40.0.0.255", 2);
    RowState row = await system.Requests.WaitForFinalAsync(id, Wait);

    Assert.Equal(Status.Succeeded, row.Status);
    IReadOnlyList<CosemDiscoveredObject> objects = CosemObjectListParser.Parse(row.ResultXml!).Value;
    Assert.Contains(objects, o => o.ClassId == 8 && o.Obis == "0-0:1.0.0.255");
    Assert.Contains(objects, o => o.ClassId == 15 && o.Obis == "0-0:40.0.0.255");
    Assert.All(objects, o => Assert.NotEmpty(o.Attributes));
}
```

- [ ] **Step 2: Run, expect compile failure**

Run: `dotnet test tests/Sergin.MeterMinder.Connector.IntegrationTests/Sergin.MeterMinder.Connector.IntegrationTests.csproj --filter "CosemObjectListParserTests|Object_list_get_parses"`

- [ ] **Step 3: Implement `Parse`** with `XElement`. Values are hex (`UInt16 Value="0008"`). Logical name: 6-byte hex → `A-B:C.D.E.F` with decimal parts. Any shape mismatch → `Error.Validation("CosemObjectList.Malformed", …)`; never throw on bad input (catch `XmlException`, `FormatException`).

- [ ] **Step 4: Run tests, expect PASS**

- [ ] **Step 5: Commit** — `Parse the association object_list in the Connector`

---

### Task 3: Migration and storage in CompleteAsync

**Files:**
- Create: `src/Modules/Connector/Sergin.MeterMinder.Connector.Infrastructure.Data/Migrations/<timestamp>_AddCosemObjects.cs` (+ Designer, snapshot via `dotnet ef`)
- Create: `src/Modules/Connector/Sergin.MeterMinder.Connector.Infrastructure.Data/CosemObjects/CosemObjectRecord.cs` and `CosemObjectEntityTypeConfiguration.cs` — a persistence-only class (no domain entity: nothing in the domain writes it) so EF owns the table and the snapshot stays in step. Register it in `ConnectorDbContext` the way `CosemRequestEntityTypeConfiguration` is picked up.
- Modify: `src/Modules/Connector/Sergin.MeterMinder.Connector.Infrastructure/CosemRequests/CosemRequestQueue.cs` (`CompleteAsync`)
- Test: `tests/Sergin.MeterMinder.IntegrationTests.All/Connector/CosemRequestQueueTests.cs`

**Interfaces:**
- Consumes: `CosemObjectListParser.Parse`, `CosemObjectListAddress.Matches` (Task 2).
- Produces: table `cn.cosem_object`, columns `device_profile_id uuid NOT NULL` (no foreign key, like `cn.cosem_request`: profiles are soft deleted, never removed), `class_id integer`, `version smallint`, `obis text`, `attribute_access jsonb`, `method_access jsonb`, `read_at_utc timestamptz`. JSON shape: `[{"index":1,"mode":1}, …]` (camelCase, the shape Task 5 reads).

- [ ] **Step 1: Write failing tests** (Docker), in `CosemRequestQueueTests`:

```csharp
[Fact] public async Task Completing_object_list_get_stores_objects()
// queue Get 15/"0-0:40.0.0.255"/2 for a live profile, claim, CompleteAsync(succeeded: true, resultXml: sample with 2 objects)
// → SELECT count(*) FROM cn.cosem_object WHERE device_profile_id = … = 2;
//   read_at_utc equals the request's completed_at_utc

[Fact] public async Task New_list_replaces_old_rows()   // complete two object_list gets, second with 1 object → 1 row
[Fact] public async Task Dotted_obis_stores_too()        // Obis "0.0.40.0.0.255" → rows stored
[Fact] public async Task Malformed_list_keeps_old_rows_and_succeeds()
// first complete stores 2 rows; second complete with "<Array Qty=\"01\"><UInt8 Value=\"00\" /></Array>"
// → request status 'succeeded', still 2 rows
[Fact] public async Task Other_gets_store_nothing()      // Get 8/"0-0:1.0.0.255"/2, and failed object_list get → 0 rows
```

- [ ] **Step 2: Run, expect FAIL** (relation `cn.cosem_object` does not exist).

Run: `dotnet test tests/Sergin.MeterMinder.IntegrationTests.All/Sergin.MeterMinder.IntegrationTests.All.csproj --filter CosemRequestQueueTests` (Docker Desktop must be up).

- [ ] **Step 3: Add the migration**

Run: `dotnet ef migrations add AddCosemObjects --project src/Modules/Connector/Sergin.MeterMinder.Connector.Infrastructure.Data` (startup project as for `AddCosemRequests`). Fix the new file to a file-scoped namespace.

- [ ] **Step 4: Hook `CompleteAsync`**

Add `RETURNING device_profile_id, operation, class_id, obis, "index", completed_at_utc` to the UPDATE. When it returns a row, `succeeded`, operation `get`, and `CosemObjectListAddress.Matches(...)`: parse `resultXml`; on success `DELETE FROM cn.cosem_object WHERE device_profile_id = @P` then one multi-row insert (or `unnest` arrays) with `read_at_utc = completed_at_utc`, all on the same connection and transaction, before `NotifyAsync`. On parse error log a warning through a `[LoggerMessage]` partial (`LogObjectListMalformed(id, error)`) and store nothing.

- [ ] **Step 5: Run tests, expect PASS.** Also run `dotnet test tests/Sergin.MeterMinder.Connector.IntegrationTests/...` (no regression; in-memory queue untouched).

- [ ] **Step 6: Commit** — `Store the meter's object_list when its Get succeeds`

---

### Task 4: ReadCosemObjectListCommand

**Files:**
- Create: `src/Modules/Connector/Sergin.MeterMinder.Connector.Application.Contracts/DeviceProfiles/Commands/Cosem/ReadCosemObjectListCommand.cs`
- Create: `.../Application.Configurations/DeviceProfiles/Commands/Cosem/ReadCosemObjectListCommandConfiguration.cs`
- Create: `.../Application/DeviceProfiles/Commands/Cosem/ReadCosemObjectListCommandHandler.cs`
- Create: `.../Application/DeviceProfiles/Commands/Cosem/ReadCosemObjectListCommandValidator.cs`
- Modify: wherever `ReadCosemAttributeCommand` registers its task view label (grep `ReadCosemAttributeCommand` in Presentation.Blazor and the task-name text list) — mirror it.
- Modify: `tests/Sergin.MeterMinder.IntegrationTests.All/Tasks/task-names.txt`
- Test: the Docker test class holding `ReadCosemAttributeCommand` tests (grep `ReadCosemAttributeCommand` under `tests/Sergin.MeterMinder.IntegrationTests.All/Connector/`).

**Interfaces:**
- Produces: `public sealed record ReadCosemObjectListCommand(DeviceProfileId Id) : ITaskCommand<DeviceProfile, DeviceProfileId>;`
- Configuration: same as `ReadCosemAttributeCommandConfiguration` (`CosemRead`, `OnePerRecord()`, `InactivityTimeout(TimeSpan.FromMinutes(5))`).
- Validator: `check.Apply(this, DeviceProfilePermissions.CosemRead, shape: () => { }, catalog: () => { })`.
- Handler: `runner.RunAsync(request.Id, _ => new CosemTarget(CosemOperation.Get, 15, "0-0:40.0.0.255", 2, CatalogEntry: null, ValueXml: null), ct)`.

- [ ] **Step 1: Failing tests**

```csharp
[Fact] public async Task Read_object_list_queues_association_get()
// StartTask(ReadCosemObjectListCommand) → one cn.cosem_request row: operation 'get', class_id 15,
//   obis '0-0:40.0.0.255', index 2, catalog_entry NULL
[Fact] public async Task Read_object_list_refused_without_cosem_read()
[Fact] public async Task Read_object_list_for_generic_profile_is_accepted()
```

- [ ] **Step 2: Run, expect compile failure.**
- [ ] **Step 3: Implement the four files; add `cn.device-profile.read-cosem-object-list` to `task-names.txt` (alphabetical, after `read-cosem-object`).**
- [ ] **Step 4: Run the tests and `TaskNames` pin test, expect PASS.**
- [ ] **Step 5: Commit** — `Add the Discover task: read the association object_list`

---

### Task 5: GetCosemObjectListQueryCommand

**Files:**
- Create: `.../Application.Contracts/DeviceProfiles/Commands/Cosem/GetCosemObjectListQueryCommand.cs` (with response records)
- Create: `.../Application.Configurations/DeviceProfiles/Commands/Cosem/GetCosemObjectListQueryCommandConfiguration.cs`
- Create: `.../Application/DeviceProfiles/Commands/Cosem/GetCosemObjectListQueryCommandHandler.cs`, `...Validator.cs`
- Modify: `.../Application/DeviceProfiles/Commands/Cosem/ICosemRequestQueryRepository.cs`, `.../Infrastructure/DeviceProfiles/Repositories/Queries/CosemRequestQueryRepository.cs`
- Test: a new `tests/Sergin.MeterMinder.IntegrationTests.All/Connector/CosemObjectListQueryTests.cs`

**Interfaces:**
- Consumes: `CosemDiscoveredObject`, `CosemAccessItem` (Task 1); table and JSON shape (Task 3).
- Produces:
  - `public sealed record GetCosemObjectListQueryCommand(DeviceProfileId Id) : IQuery<CosemObjectListResponse>, IEntityViewQuery<DeviceProfile, DeviceProfileId>;`
  - `public sealed record CosemObjectListResponse(DateTime? ReadAtUtc, IReadOnlyList<CosemDiscoveredObject> Objects);` — `ReadAtUtc` null and `Objects` empty when nothing is stored. Objects ordered by class id, then OBIS.
  - `Task<CosemObjectListResponse> ICosemRequestQueryRepository.GetObjectListAsync(DeviceProfileId id, CancellationToken ct = default)` — joins `cn.device_profile p … AND p.deleted_at_utc IS NULL`.
- Configuration and validator: same as `GetCosemRequestsQueryCommand`'s (`CosemRead`). Handler: same reach check as `GetCosemRequestsQueryCommandHandler` (`GetDmDeviceIdAsync` → `CosemDeviceReach.CheckAsync`).

- [ ] **Step 1: Failing tests**

```csharp
[Fact] public async Task Empty_when_nothing_stored()            // ReadAtUtc null, Objects empty
[Fact] public async Task Returns_stored_objects_with_access()   // insert two rows by SQL → both back, Attributes/Methods parsed
[Fact] public async Task Retired_profile_is_not_found()
[Fact] public async Task Out_of_reach_device_is_not_found()
```

- [ ] **Step 2: Run, expect compile failure.**
- [ ] **Step 3: Implement** (Dapper reads jsonb as text; deserialize with `System.Text.Json` web defaults into `CosemAccessItem[]`).
- [ ] **Step 4: Run, expect PASS.**
- [ ] **Step 5: Commit** — `Add the stored object list query`

---

### Task 6: COSEM page — stored list, Discover, access-aware rows

**Files:**
- Modify: `src/Modules/Connector/Sergin.MeterMinder.Connector.Presentation.Blazor/DeviceProfiles/Cosem/CosemPage.razor` and `.razor.cs`
- Modify: `.../Cosem/CosemObjectTree.razor` / `.razor.cs` (caption parameter)
- Modify: `.../Cosem/CosemObjectPanel.razor.cs` (class lookup, access)
- Modify: `.../Cosem/CosemAttributeRow.razor` (empty `Name`/`DataType` rendering)
- Modify: `.../Cosem/CosemRowCommands.cs`
- Modify: `.../Cosem/CosemUiTexts.cs`
- Create: `.../Cosem/CosemTreeSource.cs`
- Modify: `tests/Sergin.MeterMinder.IntegrationTests.All/Commands/Types/catalog-keys.txt`
- Test: `tests/Sergin.MeterMinder.IntegrationTests.All/Connector/CosemPageTests.cs`

**Interfaces:**
- Consumes: Task 1 (`CosemAccess`, `CosemInterfaceClasses.Fallback`), Task 4 command, Task 5 query.
- Produces (Presentation, `internal`):
  - `CosemSendKind.Discover` — sends `new ReadCosemObjectListCommand(profileId)`.
  - `sealed record CosemTreeSource(IReadOnlyList<CosemObjectDefinition> Objects, IReadOnlyDictionary<string, CosemDiscoveredObject> Discovered, byte AssociationVersion, DateTime? ReadAtUtc)` with `static CosemTreeSource From(CosemObjectListResponse stored, CosemObjectList standard)`:
    - stored non-empty → one `CosemObjectDefinition` per stored object: `Key` = the standard object's key when `standard.Find(obis)` has the same class id, else the OBIS code; `Version` and `Obis` from the meter. `Discovered` keyed by OBIS. `AssociationVersion = CosemAccess.VersionOf(stored.Objects)`.
    - stored empty → `standard.Objects`, empty `Discovered`, `ReadAtUtc` null.
    - `CosemInterfaceClass ClassFor(CosemObjectDefinition obj)` → `CosemInterfaceClasses.Find(obj.ClassId)` ?? `Fallback(obj.ClassId, max attribute index in Discovered[obj.Obis], or 0)`.
    - `bool MeterAllowsRead(CosemObjectDefinition obj, byte index)` → true when `obj` is not discovered or the index has no access item; else `CosemAccess.CanRead(AssociationVersion, mode)`.
  - `CosemRowCommands.ForAttribute(obj, attribute, catalog, rights, bool meterAllowsRead = true)`: plain Get, "Get scaled" and "Get all" membership need `meterAllowsRead`. New extra: class 15, OBIS `0-0:40.0.0.255`, index 2, `rights.Read` → `new($"{prefix}:discover", CosemOperation.Get, 2, CosemSendKind.Discover, null, CosemValueKind.None, false, true, CosemUiTexts.RefreshTree)`.
  - `CosemObjectPanel` new parameter `CosemTreeSource Source`; `Class => Source.ClassFor(CosemObject)`; passes `Source.MeterAllowsRead(...)` per row.
  - `CosemObjectTree` new parameter `string Caption`.
- Texts (`CosemUiTexts`): `Discover` "Discover", `RefreshTree` "Refresh tree", `FromMeter` "From the meter, read {ReadAt}", `StandardList` "{Standard} standard list", `UnnamedAttribute` "attribute {Index}", `UnknownType` "unknown type".

Page behaviour:
- Header actions: `[Discover] [Reload]` (Discover first). Discover shows when the profile exists; disabled while `Working`; spinner while its key `"discover"` sends; sends through the existing `StartRunAsync` path with `CosemSendKind.Discover`.
- `Objects` and `Selected` come from `source` (field, built by `CosemTreeSource.From`). `Selected` finds by `Obis` in `source.Objects` (normalized).
- Load: `LoadAsync` sends `GetCosemObjectListQueryCommand` after the page query; failure leaves the standard list.
- Reload the list in `RefreshAsync` when the latest finished request is a succeeded Get of 15 / object_list / 2 whose id differs from `objectListLoadedFor`; set `objectListLoadedFor` to that id. Apply only if `loadedDevice` is unchanged after the await (the existing device-switch guard).
- Caption: `ReadAtUtc` → `FromMeter` with the time in the page's time zone (`yyyy-MM-dd HH:mm`); else `StandardList` with `StandardText`; Generic with no stored list → no caption.
- `GetAllAsync` uses `source.ClassFor(obj).Attributes` and the access-aware `ForAttribute`.
- No-guided alert (`Objects.Count == 0 && !canFreeForm`) stays; it now clears once a Generic device has a stored list.
- Attribute row: empty `Name` → `UnnamedAttribute`; empty `DataType` → `UnknownType`.

- [ ] **Step 1: Failing tests** (prerendered, Docker), helpers: insert `cn.cosem_object` rows by SQL for the profile.

```csharp
[Fact] public async Task Tree_uses_stored_list_with_caption()
// FID2 profile + stored rows (clock 8/0-0:1.0.0.255, 3/1-0:99.99.99.255)
// → html contains "From the meter, read", "1-0:99.99.99.255", and the clock's standard name; not the standard-only registers
[Fact] public async Task Tree_without_stored_list_says_standard() // html contains "FID2 standard list"
[Fact] public async Task Header_has_discover_button()            // data-command="discover" present, before Reload
[Fact] public async Task No_access_attribute_has_no_get()
// stored 8/0-0:1.0.0.255 v0 attr access [(1,1),(2,0)] with association 15 v2 stored
// → "0-0:1.0.0.255:a1:get" present, "0-0:1.0.0.255:a2:get" absent
[Fact] public async Task Unknown_class_falls_back_to_numbered_attributes()
// stored class 9999 with attribute ids 1..3 → three rows "attribute 1".."attribute 3", only :get commands
[Fact] public async Task Generic_device_with_stored_list_shows_objects_without_writes()
// Generic profile, stored 70/0-0:96.3.10.255, caller with cosem-write but no free-form → no ":set"/":run" in html
[Fact] public async Task Object_list_row_has_refresh_tree()      // select 0-0:40.0.0.255 → "0-0:40.0.0.255:a2:discover"
```

The reload rule and the device-switch guard need a live circuit; prerendering cannot show them. Task 7's walkthrough checks them in a headless browser.

- [ ] **Step 2: Run, expect FAIL.**
- [ ] **Step 3: Implement the files above.**
- [ ] **Step 4: Run `CosemPageTests` then the full `IntegrationTests.All` suite; regenerate `catalog-keys.txt` from the full run; expect all PASS.**
- [ ] **Step 5: Build** `dotnet build Sergin.MeterMinder.slnx` → 0 warnings, 0 errors.
- [ ] **Step 6: Commit** — `Show the meter's discovered objects on the COSEM page`

---

### Task 7: Walkthrough and docs

**Files:**
- Modify: `src/Modules/Connector/CLAUDE.md` (COSEM page section: Discover, `cn.cosem_object`, storage in `CompleteAsync`, access-mode rule, fallback class)

- [ ] **Step 1: Walkthrough.** Run Hosts.All, the Connector and the simulator (Docker compose or `dotnet run`). In a headless browser (Playwright, see the headless-browser-checks memory): open a FID2 device's COSEM page, click Discover, wait for the history row to succeed, confirm the caption reads "From the meter, read …" and the tree lists the simulator's objects (including 0-0:40.0.0.255). Select the Association, click "Refresh tree", confirm a second request and an updated caption time without a page reload. Start a Discover, switch to another device's COSEM page before it ends, and confirm that page shows its own list (or its standard list). Screenshot each state to the scratchpad.
- [ ] **Step 2: Full checks.** `dotnet build Sergin.MeterMinder.slnx`; `IntegrationTests.All` (Docker); `Connector.IntegrationTests`. Record counts.
- [ ] **Step 3: Update the module CLAUDE.md.**
- [ ] **Step 4: Commit** — `Document COSEM Discover`
