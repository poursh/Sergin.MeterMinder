# COSEM page redesign (steps 0 and 1) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Join multi-block GET answers in the DLMS library (step 0), then rebuild the COSEM page as an object tree with attribute and method rows, open Get, curated Set/Run, latest values, a result dialog and full-width history (step 1).

**Architecture:** Step 0 adds one pure function to the Dlms submodule that turns a block chain into one `GetResponseNormal` XML; the Connector's sender calls it. Step 1 adds a code-declared interface class table and a per-standard object list to the Connector Domain, a new `ReadCosemAttributeCommand` (open Get), a `TypedValue` write kind, a latest-values query, a data-type formatter, and a pure row-command builder that the new Blazor components render.

**Tech Stack:** .NET 10, MudBlazor 9.12, FluentValidation, Dapper raw SQL on PostgreSQL, Gurux.DLMS (simulator, translator), xUnit.

**Spec:** `docs/superpowers/specs/2026-12-14-cosem-page-redesign-design.md` (commit 29317dc). Visual reference: design B, <https://claude.ai/artifact/VUWMz8Vu8SpM9f1tqmDQ8o#artboard-Combined>.

Abbreviation used in paths below: `CN = src/Modules/Connector/Sergin.MeterMinder.Connector`, so `CN.Domain/...` means
`src/Modules/Connector/Sergin.MeterMinder.Connector.Domain/...`. `IT = tests/Sergin.MeterMinder.IntegrationTests.All`,
`CIT = tests/Sergin.MeterMinder.Connector.IntegrationTests`.

## Global Constraints

- `Directory.Build.props` makes every analyzer, Sonar, style and nullable warning an error: code must pass analysis first time.
- A `.razor` file holds markup only; all C# is in the `.razor.cs` partial. Blazor injects `ISerginDispatcher`, never `ISender`/`IMediator`.
- Every visible text is a `TextDefinition` or `FieldText` (Connector Presentation, `CosemUiTexts`). Components take no string labels.
- New ids use `Guid.CreateVersion7()`. Every write command has a FluentValidation validator beside its handler.
- A raw-SQL read of `cn.device_profile` adds `deleted_at_utc IS NULL` (the existing COSEM queries already do; keep it).
- New task names are pinned in `IT/Tasks/task-names.txt` (alphabetical).
- Permissions: Get = `permission.cn.devices.cosem-read`; curated Set/Action = `permission.cn.devices.cosem-write`; any other Set/Action = `permission.cn.devices.cosem-free-form`. A curated entry wins when both apply.
- Profile generic (class 7) attribute 2 `buffer` has **no plain Get** in step 1, in the UI and in `ReadCosemAttributeCommand`'s validator.
- The interface class table is keyed by **class id only**; curated entries match a row by class id, OBIS and index, whatever the version.
- Colours: Get = `Color.Primary`, Set = `Color.Warning`, Run = `Color.Error`; guided extras `Variant.Outlined` in their operation's colour.
- `src/Libraries/Dlms` is a submodule: its change is a PR in its own repo, merged before this repo bumps the pointer. Nothing is pushed without the user's go-ahead.
- No `Co-Authored-By: Claude` trailer on commits (repo rule).

## Review Focus

1. **A block chain that ends with a data-access error** (the meter refuses mid-transfer) must surface as the meter's result code, not as an unreadable answer. Test in Task 1 (`Last_block_error_becomes_data_access_error`) and Task 5.
2. **An operator holding only `cosem-read` and `cosem-write`** must never see Set/Run on a non-curated row, and the server must refuse a forged uncurated write. Tests in Task 9 (`Write_only_operator_gets_curated_buttons_only`) and Task 7 (`Write_refuses_entry_not_in_catalog` already exists; keep it green).
3. **A latest value stored by a free-form request with a dotted OBIS** (`0.0.1.0.0.255`) must still show on the row. Task 8 normalizes OBIS in the query (`Dotted_obis_rows_are_found`).
4. **A result too big for the cell or a malformed result XML** must not break the row or the dialog: the row shows the raw text, the dialog shows Raw XML only. Task 9 (`Malformed_xml_falls_back_to_raw`).
5. **The person leaves the page or switches object while a request runs:** the spinner belongs to the run, not to the row instance; switching back shows it again, and disposal stops polling. Task 11 page test `Spinner_follows_the_run_across_object_switch`.

---

## Step 0 — Dlms submodule

### Task 1: Join a GET block chain into one normal response

**Files:**
- Create: `src/Libraries/Dlms/Sergin.Dlms.Cosem/Apdu/Responses/GetResponseBlocks.cs`
- Test: `src/Libraries/Dlms/Sergin.Dlms.Tests/Parsing/GetResponseBlocksTests.cs` (uses existing fixtures `get-block-1`, `get-block-2`, `get-normal-array`, `get-normal-access-error` via `ResponseSamples`)

**Interfaces:**
- Produces: `public static class GetResponseBlocks { public static string ToNormal(IReadOnlyList<string> responses); }` in namespace `Sergin.Dlms.Cosem.Apdu.Responses`.
  - One response: returned unchanged.
  - Several `GetResponseWithDataBlock` responses: concatenates every block's `RawData` bytes in order, decodes them with `GXDLMSTranslator(TranslatorOutputType.SimpleXml) { Hex = true }.DataToXml`, and returns
    `<GetResponse><GetResponseNormal><InvokeIdAndPriority Value="{last block's}" /><Result><Data>{decoded}</Data></Result></GetResponseNormal></GetResponse>`.
  - A block whose `Result` holds `DataAccessError` (any position): returns `<GetResponse><GetResponseNormal><InvokeIdAndPriority …/><Result><DataAccessError Value="{name}" /></Result></GetResponseNormal></GetResponse>`.
  - The last response's `LastBlock` is `00` (chain not finished): throws `ArgumentException("The block answer is incomplete.")`.

- [ ] **Step 1: Write the failing tests** — `GetResponseBlocksTests`:
  - `Two_blocks_join_into_the_normal_array`: `ToNormal([block1, block2])` parsed; its `Data` element equals (`XNode.DeepEquals` after whitespace-insensitive parse) the `Data` element of `get-normal-array`.
  - `Single_response_is_returned_unchanged`: `ToNormal([normalArray]) == normalArray`.
  - `Last_block_error_becomes_data_access_error`: block1 + a hand-written block 2 whose `Result` is `<DataAccessError Value="ReadWriteDenied" />` with `LastBlock 01` → result contains `DataAccessError Value="ReadWriteDenied"` and no `Data`.
  - `Unfinished_chain_throws`: `ToNormal([block1])` throws `ArgumentException`.
- [ ] **Step 2: Run** `dotnet test src/Libraries/Dlms/Sergin.Dlms.Tests/Sergin.Dlms.Tests.csproj --filter GetResponseBlocksTests` — expect FAIL (type missing).
- [ ] **Step 3: Implement `GetResponseBlocks.ToNormal`.** Reuse `GetResponseWithDataBlock`/`GetDataBlock` for reading `LastBlock`, `RawData`, `DataAccessError`.
- [ ] **Step 4: Run** the same filter, then the whole Dlms test project — expect PASS.
- [ ] **Step 5: Commit inside the submodule** on branch `feature/get-block-join`:
  `git -C src/Libraries/Dlms add -A && git -C src/Libraries/Dlms commit -m "Join a GET block chain into one normal response"`.
  Ask the user before pushing and opening the PR in the Dlms repo. After it merges, Task 5 bumps the pointer.

---

## Step 1 — Connector, this repo

### Task 2: Interface class table

**Files:**
- Create: `CN.Domain/DeviceStandards/Cosem/Classes/CosemInterfaceClass.cs` (the three records), `CN.Domain/DeviceStandards/Cosem/Classes/CosemInterfaceClasses.cs`
- Test: `IT/Connector/CosemClassTableTests.cs` (plain xUnit class, no collection, like `CosemCatalogTests`)

**Interfaces:**
- Produces:
  - `public sealed record CosemInterfaceClass(ushort ClassId, string Key, IReadOnlyList<CosemAttributeDefinition> Attributes, IReadOnlyList<CosemMethodDefinition> Methods)` — no version (keyed by class id).
  - `public sealed record CosemAttributeDefinition(byte Index, string Name, string DataType, bool Static, bool NeedsSelectiveAccess = false)`
  - `public sealed record CosemMethodDefinition(byte Index, string Name)`
  - `public static class CosemInterfaceClasses { public static CosemInterfaceClass? Find(ushort classId); public static IReadOnlyList<CosemInterfaceClass> All { get; } public static bool NeedsSelectiveAccess(ushort classId, byte index); }`
- Content (Blue Book identifiers and data-type texts exactly as below; `s` = static, `d` = dynamic):
  - 1 `data`: 1 logical_name octet-string s; 2 value CHOICE d.
  - 3 `register`: 1 logical_name; 2 value CHOICE d; 3 scaler_unit scal_unit_type s. Methods: 1 reset.
  - 7 `profile-generic`: 1 logical_name; 2 buffer array d **NeedsSelectiveAccess**; 3 capture_objects array s; 4 capture_period double-long-unsigned s; 5 sort_method enum s; 6 sort_object structure s; 7 entries_in_use double-long-unsigned d; 8 profile_entries double-long-unsigned s. Methods: 1 reset, 2 capture.
  - 8 `clock`: 1 logical_name; 2 time octet-string d; 3 time_zone long s; 4 status unsigned d; 5 daylight_savings_begin octet-string s; 6 daylight_savings_end octet-string s; 7 daylight_savings_deviation integer s; 8 daylight_savings_enabled boolean s; 9 clock_base enum s. Methods: 1 adjust_to_quarter, 2 adjust_to_measuring_period, 3 adjust_to_minute, 4 adjust_to_preset_time, 5 preset_adjusting_time, 6 shift_time.
  - 15 `association-ln`: 1 logical_name; 2 object_list array s; 3 associated_partners_id structure s; 4 application_context_name octet-string s; 5 xDLMS_context_info structure s; 6 authentication_mechanism_name octet-string s; 7 secret octet-string s; 8 association_status enum d; 9 security_setup_reference octet-string s; 10 user_list array s; 11 current_user structure d. Methods: 1 reply_to_HLS_authentication, 2 change_HLS_secret, 3 add_object, 4 remove_object, 5 add_user, 6 remove_user.
  - 70 `disconnect-control`: 1 logical_name; 2 output_state boolean d; 3 control_state enum d; 4 control_mode enum s. Methods: 1 remote_disconnect, 2 remote_reconnect.
  - logical_name is octet-string, static, in every class.

- [ ] **Step 1: Write the failing tests:** `Every_class_starts_with_logical_name`, `Indexes_are_unique_and_ascending` (attributes and methods, per class), `Clock_has_nine_attributes_and_six_methods`, `Only_profile_buffer_needs_selective_access` (`NeedsSelectiveAccess(7,2)` true; `(7,3)`, `(3,2)`, `(99,2)` false), `Unknown_class_is_null` (`Find(9999)` null).
- [ ] **Step 2: Run** `dotnet test IT/Sergin.MeterMinder.IntegrationTests.All.csproj --filter CosemClassTableTests` — FAIL.
- [ ] **Step 3: Implement** the records and the static table.
- [ ] **Step 4: Run** — PASS.
- [ ] **Step 5: Commit** `Add the COSEM interface class table`.

### Task 3: Standard object list and curated write entries

**Files:**
- Create: `CN.Domain/DeviceStandards/Cosem/CosemObjectDefinition.cs`, `CN.Domain/DeviceStandards/Cosem/CosemObjectList.cs`, `CN.Domain/DeviceStandards/Cosem/Fid2CosemObjects.cs`
- Modify: `CN.Domain/DeviceStandards/IDeviceStandard.cs` (add `CosemObjectList Objects { get; }`), `Fid2Standard.cs`, `GenericStandard.cs` (`CosemObjectList.Empty`), `CN.Domain/DeviceStandards/Cosem/CosemValueKind.cs` (add `TypedValue`), `Fid2CosemCatalog.cs`
- Test: `IT/Connector/CosemCatalogTests.cs` (extend)

**Interfaces:**
- Produces:
  - `public sealed record CosemObjectDefinition(string Key, ushort ClassId, byte Version, string Obis) : IValueObject`
  - `public sealed class CosemObjectList { ctor(IEnumerable<CosemObjectDefinition>); static Empty; IReadOnlyList<CosemObjectDefinition> Objects; CosemObjectDefinition? Find(string obis); }` — duplicate OBIS throws `ArgumentException`; `Find` normalizes `A.B.C.D.E.F` to `A-B:C.D.E.F` via the existing `Obis` parser.
  - `CosemValueKind.TypedValue` — "A value of the attribute's data type, entered by the operator."
  - FID2 objects, keys/class/version/OBIS exactly: `association.current` 15 v3 `0-0:40.0.0.255`; `data.demand-integration-period` 1 v0 `1-0:0.8.0.255`; `data.load-profile-interval` 1 v0 `1-0:0.8.4.255`; `register.active-energy-import` 3 v0 `1-0:1.8.0.255`; `register.active-energy-export` 3 v0 `1-0:2.8.0.255`; `register.active-power-import` 3 v0 `1-0:1.7.0.255`; `register.voltage-l1` 3 v0 `1-0:32.7.0.255`; `profile.load-profile-1` 7 v1 `1-0:99.1.0.255`; `profile.standard-event-log` 7 v1 `0-0:99.98.0.255`; `clock` 8 v0 `0-0:1.0.0.255`; `disconnector` 70 v1 `0-0:96.3.10.255`.
  - New FID2 catalog entries: `new("clock.time-zone.set", 8, "0-0:1.0.0.255", CosemOperation.Set, 3, CosemValueKind.TypedValue, true)` and `new("profile.load-profile-1.capture", 7, "1-0:99.1.0.255", CosemOperation.Action, 2, CosemValueKind.ActionZero, true)`.

- [ ] **Step 1: Write the failing tests:** `Fid2_lists_eleven_objects` (count and the two versions 15→3, 70→1), `Every_fid2_catalog_entry_targets_a_listed_object` (entry OBIS found in `Objects` with the same class id), `Find_accepts_dotted_obis`, `Duplicate_obis_throws`, `Generic_has_no_objects`, `Time_zone_set_is_typed_value`.
- [ ] **Step 2: Run** `--filter CosemCatalogTests` — FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** — PASS; also `--filter "DeviceStandardTests|CosemPageTests"` stays green (catalog labels test will need the two new labels: add `CosemUiTexts` entries `clock.time-zone.set` "Clock — set time zone" with confirm "Set the meter's time zone to {Value}?" and `profile.load-profile-1.capture` "Load profile 1 — capture now" with confirm "Add one row to load profile 1 now?").
- [ ] **Step 5: Commit** `Add the FID2 COSEM object list and curated writes`.

### Task 4: Simulator answers the FID2 list

**Files:**
- Modify: `tools/Sergin.MeterMinder.DeviceSimulator/Meters/SimulatedMeterServer.cs`
- Test: `CIT/EndToEnd/CosemRequestTests.cs`

**Interfaces:**
- Consumes: `Fid2CosemObjects` (Task 3), `CosemInterfaceClasses` (Task 2).
- Produces: the simulator holds `GXDLMSData` ×2 (`1.0.0.8.0.255` value 900 UInt16; `1.0.0.8.4.255` value 900 UInt16), `GXDLMSRegister` ×4 (scaler 0 unit 30 Wh for 1.8.0 and 2.8.0, unit 27 W for 1.7.0, scaler −1 unit 35 V for 32.7.0), `GXDLMSProfileGeneric` ×2 (`1.0.99.1.0.255` capture objects clock + 1.8.0 + 2.8.0, period 900, 96 rows of the previous day; `0.0.99.98.0.255` capture objects clock + an event code Data, 10 rows), all added to `Items` and to `management.ObjectList`. Clock and disconnector exist already. Rows are generated at start from the meter's clock offset; nothing is saved in the state file.

- [ ] **Step 1: Write the failing test** `Every_fid2_object_answers_get_of_each_readable_attribute`: for each `Fid2CosemObjects` object and each attribute of `CosemInterfaceClasses.Find(classId)` except `NeedsSelectiveAccess`, `secret` and `user_list`/`current_user` (Gurux v3 may refuse), queue a Get and assert `Status.Succeeded` and `ResultXml` not null. Collect failures into one assertion message listing `obis/index: error`.
- [ ] **Step 2: Run** `dotnet test CIT/Sergin.MeterMinder.Connector.IntegrationTests.csproj --filter Every_fid2_object` — FAIL (unknown objects; object_list also fails on blocks until Task 5).
- [ ] **Step 3: Implement** the simulator objects.
- [ ] **Step 4: Run** — every object passes except `0-0:40.0.0.255/2` and `capture_objects` if they exceed one block; those are expected to pass after Task 5. Note the failing list in the commit message.
- [ ] **Step 5: Commit** `Add the FID2 COSEM objects to the device simulator`.

### Task 5: Connector reads block answers

**Files:**
- Modify: `src/Libraries/Dlms` (submodule pointer, after Task 1's PR merged), `CN.Infrastructure/Dlms/Cosem/CosemRequestSender.cs`
- Test: `CIT/EndToEnd/CosemRequestTests.cs`, `CIT/Connector/CosemRequestSenderTests.cs`

**Interfaces:**
- Consumes: `GetResponseBlocks.ToNormal(IReadOnlyList<string>)` (Task 1).
- Produces: `CosemRequestSender.SendAsync` reads `responses.Length > 1` as one answer via `ToNormal` for a Get; for Set/Action several responses stay an error. The "block answers are not read" text goes. `ArgumentException` from `ToNormal` becomes `CosemSendResult(false, null, null, "The meter's block answer was incomplete.")`.

- [ ] **Step 1: Bump the submodule:** `git -C src/Libraries/Dlms fetch && git -C src/Libraries/Dlms checkout <merged main>`; `git add src/Libraries/Dlms`.
- [ ] **Step 2: Write the failing test** `Object_list_answered_in_blocks_returns_one_array` (EndToEnd): Get 15 / `0-0:40.0.0.255` / 2 → Succeeded, `ResultXml` root `Array` with `Qty` ≥ 11.
- [ ] **Step 3: Run** — FAIL with "block answers are not read".
- [ ] **Step 4: Implement** in `SendAsync`.
- [ ] **Step 5: Run** `--filter "CosemRequestTests|CosemRequestSenderTests"` — PASS, including Task 4's `Every_fid2_object…`.
- [ ] **Step 6: Commit** `Read COSEM answers that come in several blocks`.

### Task 6: `ReadCosemAttributeCommand` (open Get)

**Files:**
- Create: `CN.Application.Contracts/DeviceProfiles/Commands/Cosem/ReadCosemAttributeCommand.cs`, `CN.Application.Configurations/DeviceProfiles/Commands/Cosem/ReadCosemAttributeCommandConfiguration.cs`, `CN.Application/DeviceProfiles/Commands/Cosem/ReadCosemAttributeCommandHandler.cs`, `…/ReadCosemAttributeCommandValidator.cs`
- Modify: `CN.Application.Contracts/DeviceProfiles/Commands/Cosem/CosemErrorCodes.cs` (add `NeedsSelectiveAccess = "Cosem.NeedsSelectiveAccess"`), `CN.Application.Configurations/DeviceProfiles/DeviceProfileTexts.cs` (error text "This attribute is read by date or by entry, which comes later."), `CN.Presentation.Blazor/DeviceProfiles/DeviceProfileViewConfiguration.cs` (`view.Command<ReadCosemAttributeCommand>().Hidden().Label(CosemUiTexts.ReadAttributeTask)`), `CosemUiTexts.cs` (`ReadAttributeTask` "Read COSEM attribute"), `IT/Tasks/task-names.txt` (add `cn.device-profile.read-cosem-attribute`)
- Test: `IT/Connector/CosemTaskTests.cs`, `IT/Connector/CosemCommandValidationTests.cs`

**Interfaces:**
- Produces: `public sealed record ReadCosemAttributeCommand(DeviceProfileId Id, ushort ClassId, string Obis, byte Index) : ITaskCommand<DeviceProfile, DeviceProfileId>;`
  - Configuration: `RequirePermissions(DeviceProfilePermissions.CosemRead).Task(t => t.OnePerRecord().InactivityTimeout(TimeSpan.FromMinutes(5)))` (same as `ReadCosemObjectCommandConfiguration`).
  - Validator: `check.Apply(this, DeviceProfilePermissions.CosemRead, shape: …, catalog: () => { })`; shape = class id > 0, OBIS parses (`DeviceProfileTexts.CosemObisFormat`), index > 0, and `!CosemInterfaceClasses.NeedsSelectiveAccess(ClassId, Index)` with property `CosemErrorCodes.NeedsSelectiveAccess`.
  - Handler: `runner.RunAsync(request.Id, _ => new CosemTarget(CosemOperation.Get, request.ClassId, request.Obis, request.Index, CatalogEntry: null, ValueXml: null), ct)`.

- [ ] **Step 1: Write the failing tests:**
  - `CosemTaskTests.Read_attribute_queues_a_get_without_catalog_entry`: run with `(8, "0-0:1.0.0.255", 3)` → row `operation = get`, `class_id = 8`, `index = 3`, `catalog_entry` null, Succeeded.
  - `CosemCommandValidationTests.Read_attribute_of_unlisted_object_is_accepted` (`(1, "0-0:96.1.0.255", 2)` validates).
  - `…Read_attribute_refuses_profile_buffer` (`(7, "1-0:99.1.0.255", 2)` → error code `Cosem.NeedsSelectiveAccess`).
  - `…Read_attribute_refused_without_cosem_read` (caller with only `cosem-write` → forbidden), following the existing permission tests there.
  - Task-name pin test goes red until `task-names.txt` is updated.
- [ ] **Step 2: Run** `--filter "CosemTaskTests|CosemCommandValidationTests|TaskName"` — FAIL.
- [ ] **Step 3: Implement** the four files and the registrations.
- [ ] **Step 4: Run** — PASS.
- [ ] **Step 5: Commit** `Add the open COSEM attribute read`.

### Task 7: `TypedValue` writes

**Files:**
- Modify: `CN.Application.Contracts/DeviceProfiles/Commands/Cosem/WriteCosemObjectCommand.cs` (add trailing `string? Value = null`), `CN.Application/DeviceProfiles/Commands/Cosem/WriteCosemObjectCommandHandler.cs`, `…/WriteCosemObjectCommandValidator.cs`, `DeviceProfileTexts.cs` (texts `CosemValueRequired` "Enter a value.", `CosemValueRefused` "This command takes no typed value.", `CosemValueFormat` "Enter a {DataType} value.")
- Create: `CN.Application.Contracts/Cosem/CosemTypedValue.cs`
- Test: `tests/Sergin.MeterMinder.Connector.IntegrationTests/Cosem/CosemTypedValueTests.cs`, `IT/Connector/CosemTaskTests.cs`, `IT/Connector/CosemCommandValidationTests.cs`

**Interfaces:**
- Produces: `public static class CosemTypedValue { public static ErrorOr<string> ToXml(string dataType, string text); }` — invariant culture; maps `boolean`→`Boolean` (`true/false` → `01/00`), `integer`→`Int8`, `long`→`Int16`, `double-long`→`Int32`, `unsigned`→`UInt8`, `long-unsigned`→`UInt16`, `double-long-unsigned`→`UInt32`, `enum`→`Enum`; values as upper-case two's-complement hex of the type's width (as `CosemData.Integer` does). Out of range or unparsable → `Error.Validation("Cosem.Value.Format", …)`; any other data type → `Error.Validation("Cosem.Value.Unsupported", …)`.
- Handler: for `CosemValueKind.TypedValue`, finds the attribute's data type via `CosemInterfaceClasses.Find(entry.ClassId)` and `entry.Index`, then `CosemTypedValue.ToXml`.
- Validator: `Value` required when the entry is `TypedValue`, empty otherwise; `ToXml` must succeed.

- [ ] **Step 1: Write the failing tests:** `CosemTypedValueTests`: `Long_minus_210_is_Int16_FF2E` (`<Int16 Value="FF2E" />`), `Long_unsigned_900_is_UInt16_0384`, `Boolean_true_is_01`, `Out_of_range_is_format_error` (`integer`, "200"), `Octet_string_is_unsupported`. `CosemTaskTests.Time_zone_set_stores_int16`: write `clock.time-zone.set` with `Value "-210"` → row `value_xml` = `<Int16 Value="FF2E" />`. Validation: `Typed_value_required_for_time_zone`, `Value_refused_for_clock_set_now`.
- [ ] **Step 2: Run** both projects' filters — FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** — PASS; existing `Write_*` tests stay green.
- [ ] **Step 5: Commit** `Write typed values to curated COSEM attributes`.

### Task 8: Latest values per attribute

**Files:**
- Create: `CN.Application.Contracts/DeviceProfiles/Commands/Cosem/GetCosemObjectValuesQueryCommand.cs` (with `CosemObjectValuesResponse`, `CosemAttributeValue`), `CN.Application.Configurations/DeviceProfiles/Commands/Cosem/GetCosemObjectValuesQueryCommandConfiguration.cs`, `CN.Application/DeviceProfiles/Commands/Cosem/GetCosemObjectValuesQueryCommandHandler.cs`, `…/GetCosemObjectValuesQueryCommandValidator.cs`
- Modify: `ICosemRequestQueryRepository.cs`, `CN.Infrastructure/DeviceProfiles/Repositories/Queries/CosemRequestQueryRepository.cs`
- Test: `IT/Connector/CosemObjectValuesTests.cs`

**Interfaces:**
- Produces:
  - `public sealed record GetCosemObjectValuesQueryCommand(DeviceProfileId Id, string Obis) : IQuery<CosemObjectValuesResponse>, IEntityViewQuery<DeviceProfile, DeviceProfileId>;`
  - `public sealed record CosemObjectValuesResponse(IReadOnlyList<CosemAttributeValue> Values);`
  - `public sealed record CosemAttributeValue(byte Index, string ResultXml, DateTime CompletedAtUtc);`
  - `Task<IReadOnlyList<CosemAttributeValue>> GetLatestValuesAsync(DeviceProfileId id, string obis, CancellationToken ct = default);`
- Configuration and validator copy `GetCosemRequestsQueryCommand`'s (permission `CosemRead`, OBIS parses). Handler checks reach with `CosemDeviceReach.CheckAsync` like `GetCosemRequestsQueryCommandHandler`.
- SQL (one query; both OBIS spellings accepted — the handler passes the `A-B:C.D.E.F` form and its dotted form):

```sql
SELECT DISTINCT ON (r."index") r."index" AS index, r.result_xml AS resultXml, r.completed_at_utc AS completedAtUtc
FROM cn.cosem_request r
JOIN cn.device_profile p ON p.id = r.device_profile_id AND p.deleted_at_utc IS NULL
WHERE r.device_profile_id = @Id AND r.obis = ANY(@Obis) AND r.operation = 'get'
  AND r.status = 'succeeded' AND r.result_xml IS NOT NULL
ORDER BY r."index", r.completed_at_utc DESC
```

- [ ] **Step 1: Write the failing tests** (insert rows with Dapper as `CosemRequestStoreTests` does): `Latest_values_return_newest_succeeded_get_per_index` (two Gets of index 2 → newer wins; index 3 present), `Failed_and_set_rows_are_ignored`, `Dotted_obis_rows_are_found`, `Out_of_reach_device_is_not_found`.
- [ ] **Step 2: Run** `--filter CosemObjectValuesTests` — FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** — PASS.
- [ ] **Step 5: Commit** `Add the latest COSEM values per attribute`.

### Task 9: Data-type formatting and row commands

**Files:**
- Create: `CN.Presentation.Blazor/DeviceProfiles/Cosem/CosemValueFormatter.cs`, `CosemUnits.cs`, `CosemRowCommands.cs`
- Modify: `CosemResultFormatter.cs` (keep its clock and disconnect formatting; `CosemValueFormatter` calls it for those attributes)
- Test: `IT/Connector/CosemResultFormatterTests.cs` (extend), `IT/Connector/CosemRowCommandsTests.cs`

**Interfaces:**
- Produces:
  - `public sealed record CosemValueTable(IReadOnlyList<string> Headers, IReadOnlyList<IReadOnlyList<string>> Rows);`
  - `public sealed record CosemValueView(string Text, CosemValueTable? Table, string RawXml) { public bool Large => Table is not null || Text.Length > 40; }`
  - `internal static class CosemValueFormatter { public static CosemValueView Format(ushort classId, byte index, string resultXml, IStringLocalizer localizer); public static string? Scaled(string valueXml, string scalerUnitXml, IStringLocalizer localizer); }`
    - Scalars: integer types in decimal; `Boolean` as true/false; `OctetString` of 12 bytes on Clock attribute 2/5/6 via the existing clock text; other octet strings as printable ASCII when all bytes are 0x20–0x7E, else hex; logical names (6 bytes) as `A-B:C.D.E.F`.
    - `scal_unit_type` → `{scaler, unit}` with `CosemUnits.Name(code)` (Blue Book unit codes 1–56 and 255; unknown → the number).
    - `Array` of `Structure` → table. Headers: Association attr 2 → class_id, version, logical_name, access_rights; Profile generic attr 3 → class_id, logical_name, attribute_index, data_index; otherwise "1", "2", …. Access rights cell shows the count of attributes and methods.
    - Malformed XML → `new CosemValueView(resultXml, null, resultXml)`.
  - `public sealed record CosemRights(bool Read, bool Write, bool FreeForm);`
  - `public enum CosemSendKind { Read, Write, FreeForm }`
  - `public sealed record CosemRowCommand(string Key, CosemOperation Operation, byte Index, CosemSendKind Sends, string? CatalogEntry, CosemValueKind ValueKind, bool Confirm, bool Extra, TextDefinition Label);`
  - `internal static class CosemRowCommands { public static IReadOnlyList<CosemRowCommand> ForAttribute(CosemObjectDefinition obj, CosemAttributeDefinition attribute, CosemCatalog catalog, CosemRights rights); public static IReadOnlyList<CosemRowCommand> ForMethod(CosemObjectDefinition obj, CosemMethodDefinition method, CosemCatalog catalog, CosemRights rights); }`
    - Get (`Sends.Read`) when `rights.Read` and not `NeedsSelectiveAccess`.
    - Set/Action: the curated catalog entry for (class, OBIS, operation, index) when `rights.Write` → `Sends.Write`; else, when `rights.FreeForm` → `Sends.FreeForm` (`ValueKind.TypedValue` if the data type is one `CosemTypedValue` supports, else free XML); else none.
    - Extras (`Extra = true`): `clock.time.set-now` on clock attr 2 (with `Write`), "Get scaled" on Register attr 2 (with `Read`, `Key = "{obis}:a2:scaled"`), "Refresh tree" is step 2 — not built now.
    - `Key` format: `"{obis}:a{index}:{get|set|x-<entry>}"` / `"{obis}:m{index}:run"`; the page uses it to mark the sending button.

- [ ] **Step 1: Write the failing tests:**
  - Formatter: `Long_shows_decimal`, `Scal_unit_shows_scaler_and_unit_name` (`{0, Wh}`), `Register_value_is_scaled` (`12483902` + `{-3, Wh}` → `12483.902 Wh`), `Object_list_becomes_table_with_headers`, `Capture_objects_become_table`, `Logical_name_shows_obis`, `Malformed_xml_falls_back_to_raw`.
  - Row commands: `Read_only_operator_gets_get_only`, `Write_only_operator_gets_curated_buttons_only` (rights Read=false, Write=true, FreeForm=false: clock attr 2 gives exactly the curated Set `clock.time.set` and the extra `clock.time.set-now`; clock attr 7 gives no command), `Write_operator_gets_time_zone_set` (`clock.time-zone.set`), `Free_form_gets_set_on_every_attribute_but_logical_name`, `Curated_entry_wins_over_free_form` (clock attr 3 with Write+FreeForm → `Sends.Write`), `Buffer_has_no_get`, `Register_value_has_get_scaled_extra`, `Disconnector_methods_are_curated_runs`.
- [ ] **Step 2: Run** `--filter "CosemResultFormatterTests|CosemRowCommandsTests"` — FAIL.
- [ ] **Step 3: Implement** (texts: `CosemUiTexts.GetScaled` "Get scaled", `SyncToHes` "Sync to HES").
- [ ] **Step 4: Run** — PASS.
- [ ] **Step 5: Commit** `Format COSEM values by data type and build row commands`.

### Task 10: Object tree, object panel and rows

**Files:**
- Create in `CN.Presentation.Blazor/DeviceProfiles/Cosem/`: `CosemObjectTree.razor/.razor.cs`, `CosemObjectPanel.razor/.razor.cs`, `CosemAttributeRow.razor/.razor.cs`, `CosemMethodRow.razor/.razor.cs`, `CosemRowEditor.razor/.razor.cs`, `CosemFreeFormDialog.razor/.razor.cs` (hosts the existing `CosemFreeFormForm`)
- Modify: `CosemUiTexts.cs` (class names keyed by class id via `ClassName(ushort)`, FID2 object names via `ObjectName(string key)`, method descriptions via `MethodHelp(ushort classId, byte index)`, labels: Attribute, Value, Commands, Method, WhatItDoes, GetAll, View, Filter, AnyObject, AnyObjectHelp, NotRead, ReadAt "read {Time}", BufferLater "Comes with date and entry reads", NoMethods "{Class} has no methods.")
- Test: `IT/Connector/CosemPageTests.cs`

**Interfaces:**
- Consumes: `CosemRowCommands`, `CosemValueFormatter`, `CosemObjectList`, `CosemInterfaceClasses`, `GetCosemObjectValuesQueryCommand`.
- Produces component parameters:
  - `CosemObjectTree`: `[Parameter] IReadOnlyList<CosemObjectDefinition> Objects`, `string? SelectedObis`, `bool CanFreeForm`, `EventCallback<CosemObjectDefinition> OnSelect`, `EventCallback OnAnyObject`.
  - `CosemObjectPanel`: `CosemObjectDefinition Object`, `CosemCatalog Catalog`, `CosemRights Rights`, `IReadOnlyList<CosemAttributeValue> Values`, `string? SendingKey`, `bool Busy`, `TimeZoneInfo TimeZone`, `EventCallback<CosemRowSend> OnSend`, `EventCallback<CosemValueView> OnView`.
  - `public sealed record CosemRowSend(CosemRowCommand Command, CosemObjectDefinition Object, string? Value, CosemClockValue? Clock);`
  - Rows: Get/Set/Run as `MudButton` `Size.Small`, `Variant.Filled` (extras `Variant.Outlined`), colours per Global Constraints; the button whose `Key == SendingKey` shows `<MudProgressCircular Size="Size.Small" Indeterminate="true" />` and is not disabled; all others `Disabled="Busy"`. Commands needing a value or a confirm open `CosemRowEditor` under the row (clock editor moved from `CosemGuidedForm`; typed value field; confirm text from `CosemUiTexts.EntryConfirm`).

- [ ] **Step 1: Write the failing page tests:** `Page_renders_tree_grouped_by_class` (FID2 device: "Clock", "Register", class ids, counts, "Any object…" absent without free-form), `Clock_rows_show_get_and_curated_set` (operator with read+write: `time_zone` row has Get and Set; `status` row has Get only), `Buffer_row_says_comes_later` (select load profile via query string `?obis=1-0:99.1.0.255`), `Latest_value_shows_on_row` (seed a succeeded Get of clock attr 3 → "−210"), `Read_only_operator_sees_no_set`.
- [ ] **Step 2: Run** `--filter CosemPageTests` — FAIL.
- [ ] **Step 3: Implement** the components. The page reads the selected object from the `obis` query parameter (`[SupplyParameterFromQuery]`), defaulting to the first listed object.
- [ ] **Step 4: Run** — PASS.
- [ ] **Step 5: Commit** `Show COSEM objects as a tree with attribute and method rows`.

### Task 11: Page wiring, history and result dialog

**Files:**
- Create: `CosemResultDialog.razor/.razor.cs`
- Modify: `CosemPage.razor`, `CosemPage.razor.cs`, `CosemHistory.razor/.razor.cs`
- Delete: `CosemGuidedForm.razor/.razor.cs`, `CosemRequestCard.razor/.razor.cs` (and their texts no longer used: `Guided`, `CurrentRequest`, `NoRequest`, `NoGuided`)
- Test: `IT/Connector/CosemPageTests.cs`, `IT/Connector/CosemPageFollowUpTests.cs`

**Interfaces:**
- Consumes: Task 10 components, `ReadCosemAttributeCommand`, `WriteCosemObjectCommand(Id, CatalogEntry, Clock, Value)`, `SendCosemRequestCommand`.
- Produces:
  - `CosemPage` keeps one run at a time: `sendingKey` = the `CosemRowCommand.Key` of the run; cleared when the run's request is final. "Get scaled" sends attr 3, waits for its end, then attr 2 under the same key. "Get all" sends readable attributes one after another under key `"{obis}:all"`, stopping at the first failure.
  - After each final request, re-query `GetCosemObjectValuesQueryCommand` for the selected object.
  - `CosemResultDialog` (`MudDialog`): parameters `string Title`, `string Subtitle`, `CosemValueView View`; `MudTabs` "Table"/"Raw XML" when `View.Table` is set, else text; a Close button. No Copy button in step 1: the repo has no clipboard helper, and the Raw XML tab is selectable text.
  - `CosemHistory` moves below the tree-and-panel row, full width; each row has a "Result" button (disabled while the row is Pending/Claimed, which shows a spinner chip) opening `CosemResultDialog` with `CosemValueFormatter.Format(item.ClassId, item.Index, item.ResultXml, …)`, or the error text when there is no result XML.

- [ ] **Step 1: Write the failing tests:** `Current_request_card_is_gone` ("Current request" absent), `History_rows_have_result_button`, `Running_request_shows_spinner_in_history` (seed a claimed row), and in `CosemPageFollowUpTests` `Spinner_follows_the_run_across_object_switch` (start a read on clock attr 2, switch object, switch back: the clock attr 2 Get button still carries the progress element until the fake connector answers).
- [ ] **Step 2: Run** `--filter "CosemPageTests|CosemPageFollowUpTests"` — FAIL.
- [ ] **Step 3: Implement**; delete the two old components; fix tests that asserted the old guided list (replace with row assertions, do not delete coverage of not-found, no-profile and Generic messages).
- [ ] **Step 4: Run** the full Connector and All suites:
  `dotnet build Sergin.MeterMinder.slnx` (0 warnings), `dotnet test IT/Sergin.MeterMinder.IntegrationTests.All.csproj` (Docker up), `dotnet test CIT/Sergin.MeterMinder.Connector.IntegrationTests.csproj` — all PASS.
- [ ] **Step 5: Commit** `Wire the COSEM page to rows, history and the result dialog`.

### Task 12: Walkthrough and docs

**Files:**
- Modify: `src/Modules/Connector/.claude/CLAUDE.md` (COSEM page section: tree, rows, permissions rule, class table keyed by class id, buffer rule), `docs/architecture/blazor-ui.md` only if it lists COSEM components.

- [ ] **Step 1: Headless browser walkthrough** on the real host (memory: Playwright-Python + chromium on :5555): open a FID2 device's COSEM page, pick each class, Get `time_zone`, Set it to −210 with confirm, see the spinner then the value, open `object_list` View (table), open a history Result. Save screenshots to the scratchpad.
- [ ] **Step 2: Update** the module CLAUDE.md.
- [ ] **Step 3: Commit** `Document the COSEM page redesign`.
