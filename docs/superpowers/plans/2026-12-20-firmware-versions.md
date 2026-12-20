# Firmware Versions Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A device model records its firmware versions, a device has an expected firmware that picks its connection profile, the Connector reads the firmware the meter reports, and DeviceManagement shows a firmware state with a mismatch filter.

**Architecture:** DeviceManagement (`dm`) owns firmware versions (an entity in the `Manufacturer` aggregate) and each device's expected firmware, and keeps a copy of the reported firmware in a plain table. The Connector (`cn`) copies the firmware facts, stores a connection profile per firmware on the model profile, reads `1-0:0.2.0.255` on every accepted connection and on Read now, and publishes a change back to DM. The firmware state is one SQL expression in DM's device query repository.

**Tech Stack:** .NET 10, Blazor Server + MudBlazor 9, EF Core + Dapper on PostgreSQL, MediatR via `ISerginDispatcher`, FluentValidation, xUnit integration tests (`SerginWebApiFactory<Program>`, Docker), Gurux-based device simulator.

**Spec:** `docs/superpowers/specs/2026-12-20-firmware-versions-design.md`

## Global Constraints

- Every warning is an error (`AnalysisMode=All`, SonarAnalyzer, nullable). Write code that passes analysis first time.
- `.razor` holds markup only; C# in `.razor.cs`. Blazor injects `ISerginDispatcher`, never `ISender`/`IMediator`.
- Every visible text is a `TextDefinition` or `FieldText`, and its key goes in `tests/Sergin.MeterMinder.IntegrationTests.All/Commands/Types/catalog-keys.txt`. Panels are `MudPaper Outlined="true" Elevation="0"`.
- New ids use `Guid.CreateVersion7()`. Every write command has a FluentValidation validator next to its handler.
- Raw SQL on a soft-deletable table adds `deleted_at_utc IS NULL`; on a scoped table adds `ScopeColumns.ReachSql`.
- A new alternate key or aggregate feature ships its migration and unique index in the same task. A new migration file gets a file-scoped namespace before building (IDE0161).
- **DM code references no Connector type, text or permission.** The Connector may reference DM's `Application.Contracts`.
- Keys never appear in events, logs, HTML or DM tables.
- Version text: required, at most 100 characters, trimmed on save, unique within its model among live versions. Note: at most 500 characters. Release date: optional date.
- Firmware OBIS: `1-0:0.2.0.255`, class 1, attribute 2, for FID2 and Generic.
- Firmware state order: `NotReported`, `NoVersionsDefined`, `Matches`, `Unknown`, `Differs`, `NotExpected`. **Mismatch = `Differs` or `Unknown`.** `NoVersionsDefined` is never a mismatch.
- Effective connection profile: own › expected firmware's override › model › default. Source labels: Own, From firmware {version}, From model, Default.
- Event names: `dm.firmware-version.added.v1`, `dm.firmware-version.updated.v1`, `dm.firmware-version.removed.v1`, `cn.device.firmware-reported.v1`.
- Build: `dotnet build Sergin.MeterMinder.slnx`. Tests: `dotnet test tests/Sergin.MeterMinder.IntegrationTests.All/Sergin.MeterMinder.IntegrationTests.All.csproj --filter "FullyQualifiedName~<Class>"` (Docker Desktop must run) and `dotnet test tests/Sergin.MeterMinder.Connector.IntegrationTests/Sergin.MeterMinder.Connector.IntegrationTests.csproj` (no Docker).
- Commits under the user's git identity, no `Co-Authored-By` trailer. SharedKernel changes are committed inside `src/SharedKernel` on branch `feature/text-list-filter`, then the pointer bump in this repo.

## Decisions this plan adds to the spec

- **Expected firmware is set by its own command, not the device form.** The generated form cannot offer a picker whose choices depend on another field (the chosen model). `SetDeviceExpectedFirmwareCommand(Guid Id, Guid? FirmwareVersionId)` is a versioned transition with `DevicePermissions.Update`, sent from a DM **Firmware** panel on the device page. Create and Update device keep their fields; Update clears the expected firmware when the model changes.
- **The firmware-reported event record lives in DM's `Application.Contracts`.** DM consumes it and must not reference Connector types; the Connector already references DM's Contracts and publishes it. Name stays `cn.device.firmware-reported.v1`.
- **Device integration events gain a trailing `Guid? ExpectedFirmwareId = null`** on the existing `.v1` records (additive; an old payload reads as null). A new `dm.device.expected-firmware-set.v1` carries a change made by the new command.
- **The mismatch filter is a Text list field.** SharedKernel's `ListViewBuilder.Filter(fieldId, component)` is extended to accept a `Text` field with `FilteringType.equals` (today it accepts only `Identifier`).

## Review Focus

1. **A model with no versions yet**: its reporting devices show `NoVersionsDefined` and the mismatch filter returns none of them. Test in Task 4.
2. **A meter that refuses the firmware read** (older firmware, no such object): clock, serial and energy are still recorded and the read is not marked failed. Test in Task 7.
3. **A meter connecting every few minutes with the same version**: one event total, and the operator can still save the device without a 412. Tests in Tasks 3 and 7.
4. **Expected firmware whose copy has not reached the Connector yet**: the device resolves to the model's connection profile; the panel says "not copied yet"; nothing throws. Test in Task 6.
5. **Removing a version a device in another scope expects**: refused, with the count shown on the panel matching the refusal. Test in Task 1.

---

### Task 1: Firmware versions in the Manufacturer aggregate

**Files:**
- Create: `src/Modules/DeviceManagement/Sergin.MeterMinder.DeviceManagement.Domain/Manufacturers/DeviceModels/FirmwareVersion.cs`
- Modify: `.../Domain/Manufacturers/Manufacturer.cs` (methods, events), `.../Domain/Manufacturers/ManufacturerErrorKeys.cs`
- Create: Contracts `Manufacturers/DeviceModels/Firmware/Commands/{Add,Update,Remove,GetList}/…` and `Manufacturers/DeviceModels/Firmware/Events/FirmwareVersion{Added,Updated,Removed}IntegrationEvent.cs`
- Create: Application handlers, validators, translators beside them (pattern: `Manufacturers/DeviceModels/Commands/Add`, `Events/DeviceModelAddedTranslator.cs`)
- Modify: Infrastructure.Data EF mapping for the manufacturer; new migration `AddFirmwareVersions`
- Note: the "in use by a device" rule on Remove arrives in Task 2 with the column it needs.
- Test: `tests/Sergin.MeterMinder.IntegrationTests.All/DeviceManagement/FirmwareVersionCommandTests.cs`

**Interfaces:**
- Produces: `FirmwareVersion : Entity<FirmwareVersionId>` with `DeviceModelId`, `Version` (`FirmwareVersionText`, MaxLength 100), `ReleaseDate` (`DateOnly?`), `Note` (`FirmwareVersionNote?`, MaxLength 500). `DeviceModel.Firmware` collection.
- Produces: `Manufacturer.AddFirmware(DeviceModelInternalId, FirmwareVersionText, DateOnly?, FirmwareVersionNote?, DateTime) : ErrorOr<FirmwareVersion>`, `UpdateFirmware(DeviceModelInternalId, FirmwareVersionId, …)`, `RemoveFirmware(DeviceModelInternalId, FirmwareVersionId, DateTime) : ErrorOr<Deleted>`. Removing a model or the manufacturer raises a removal per version.
- Produces: commands `AddFirmwareVersionCommand(Guid ManufacturerId, Guid DeviceModelId, string Version, DateOnly? ReleaseDate, string? Note)` → `AddFirmwareVersionCommandResponse(Guid Id)`; `UpdateFirmwareVersionCommand(Guid ManufacturerId, Guid DeviceModelId, Guid Id, string Version, DateOnly? ReleaseDate, string? Note)`; `RemoveFirmwareVersionCommand(Guid ManufacturerId, Guid DeviceModelId, Guid Id)`; all `ManufacturerPermissions.Update` at the manufacturer's version. Query `GetFirmwareVersionListQueryCommand(Guid ManufacturerId, Guid DeviceModelId)` → `IReadOnlyList<FirmwareVersionListItem(Guid Id, string Version, DateOnly? ReleaseDate, string? Note, int DevicesExpecting)>` ordered release date desc nulls last, then version; `ManufacturerPermissions.Read`. `DevicesExpecting` is 0 until Task 2.
- Produces: integration events `FirmwareVersionAddedIntegrationEvent(Guid Id, DateTime OccurredOnUtc, Guid FirmwareVersionId, Guid DeviceModelId, string Version)`, `…Updated…` (same fields), `FirmwareVersionRemovedIntegrationEvent(Guid Id, DateTime OccurredOnUtc, Guid FirmwareVersionId, Guid DeviceModelId)`.

- [ ] **Step 1: Write failing tests** in `FirmwareVersionCommandTests`: `Add_trims_and_stores_version` (`"  1.2.0 "` → `"1.2.0"`), `Add_duplicate_version_in_model_is_refused` (Validation/Conflict on `Version`), `Same_version_in_two_models_is_allowed`, `Version_over_100_or_note_over_500_is_refused`, `Update_changes_text_date_and_note`, `Remove_soft_deletes_and_version_text_can_be_reused`, `Removing_model_raises_removal_per_version` (outbox holds one `dm.firmware-version.removed.v1` per version), `List_orders_by_release_date_desc_then_version`, `Commands_publish_events` (`added`, `updated`, `removed` in the outbox with the trimmed text).
- [ ] **Step 2: Run** `--filter "FullyQualifiedName~FirmwareVersionCommandTests"`. Expected: FAIL (types missing).
- [ ] **Step 3: Implement** domain, EF mapping (`dm.firmware_version`, FK to `dm.device_model`, `ON DELETE RESTRICT`, partial unique index `ix_firmware_version_device_model_id_version` on live rows), migration, slices, translators, texts in `DeviceModelTexts`-style `FirmwareVersionTexts` (Application.Configurations).
- [ ] **Step 4: Run** the filter, then `dotnet build Sergin.MeterMinder.slnx`. Expected: PASS, 0 warnings.
- [ ] **Step 5: Commit** "Record firmware versions on device models".

### Task 2: Expected firmware on the device

**Files:**
- Modify: `.../Domain/Devices/Device.cs` (`ExpectedFirmwareId`, `SetExpectedFirmware`, `Update` clears on model change, events carry it)
- Create: Contracts `Devices/Commands/SetExpectedFirmware/SetDeviceExpectedFirmwareCommand.cs`, Application handler + validator, `Devices/Events/DeviceExpectedFirmwareSetIntegrationEvent.cs` + translator
- Modify: `DeviceCreatedIntegrationEvent`, `DeviceUpdatedIntegrationEvent` (+ trailing `Guid? ExpectedFirmwareId = null`), their translators
- Modify: `DeviceQueryResponse` (+ `Guid? ExpectedFirmwareId`, `string? ExpectedFirmwareVersion`, `DateOnly? ExpectedFirmwareReleaseDate`), `DeviceQueryRepository.GetByIdAsync` SQL, `devices.proto`, `DeviceGrpcService`, `GetDeviceByIdGrpcInvoker`, `DeviceGrpcRoundTripTests`
- Modify: `IManufacturerRepository` + implementation: `AnyDeviceExpectingFirmwareAsync(FirmwareVersionId)` (every scope, live devices); `RemoveFirmwareVersionCommandValidator` refuses while true; `FirmwareVersionListItem.DevicesExpecting` counts every scope
- Migration `AddDeviceExpectedFirmware` (`dm.device.expected_firmware_id` nullable, FK `ON DELETE RESTRICT`, index)
- Test: `tests/.../DeviceManagement/DeviceExpectedFirmwareTests.cs`

**Interfaces:**
- Consumes: Task 1 `FirmwareVersionId`.
- Produces: `IManufacturerRepository.FirmwareBelongsToModelAsync(FirmwareVersionId, DeviceModelInternalId) : Task<bool>` (live version of a live model).
- Produces: `SetDeviceExpectedFirmwareCommand(Guid Id, Guid? FirmwareVersionId)` — versioned, `DevicePermissions.Update`, current scope; null clears. Validator: device exists, firmware is a live version of the device's model.
- Produces: `DeviceExpectedFirmwareSetIntegrationEvent(Guid Id, DateTime OccurredOnUtc, Guid DeviceId, Guid? ExpectedFirmwareId)` named `dm.device.expected-firmware-set.v1`.

- [ ] **Step 1: Write failing tests**: `Set_expected_firmware_of_own_model_succeeds`, `Set_firmware_of_other_model_is_refused`, `Set_null_clears`, `Changing_model_clears_expected_firmware` (and the update event carries null), `Set_publishes_expected_firmware_set_event`, `Remove_version_expected_by_device_in_other_scope_is_refused` (Review Focus 5; also `DevicesExpecting == 1` on the list), `Detail_returns_expected_version_text_and_date`, `Grpc_round_trip_carries_expected_firmware`.
- [ ] **Step 2: Run** `--filter "FullyQualifiedName~DeviceExpectedFirmwareTests"`. Expected: FAIL.
- [ ] **Step 3: Implement.** Keep `Create`/`Update` command shapes; WebApi models stay compiling.
- [ ] **Step 4: Run** the filter plus `FirmwareVersionCommandTests` and `DeviceGrpcRoundTripTests`; build. Expected: PASS, 0 warnings.
- [ ] **Step 5: Commit** "Set the firmware a device is expected to run".

### Task 3: Reported firmware copy in DM

**Files:**
- Create: Contracts `Devices/Events/DeviceFirmwareReportedIntegrationEvent.cs` — `[IntegrationEventName("cn.device.firmware-reported.v1")] DeviceFirmwareReportedIntegrationEvent(Guid Id, DateTime OccurredOnUtc, Guid DeviceId, string Firmware, DateTime ReadAtUtc)`. A doc comment says the Connector publishes it and why it lives here.
- Create: `dm.device_firmware_report` (plain table, not an aggregate: `device_id` PK, `firmware` varchar(100), `read_at_utc`, `source_occurred_at_utc`), EF mapping, migration `AddDeviceFirmwareReport`
- Create: Application `Devices/Events/DeviceFirmwareReportedConsumer.cs` (`InboxIntegrationEventHandler<,>`), newest source time wins (`SourceTime`-style microsecond truncation), ignores an unknown or deleted device
- Test: `tests/.../DeviceManagement/DeviceFirmwareReportTests.cs`

**Interfaces:**
- Produces: the event record above (Task 7 publishes it); the table Task 4 reads.

- [ ] **Step 1: Write failing tests**: `Report_is_stored`, `Older_report_does_not_overwrite_newer`, `Redelivery_changes_nothing`, `Report_for_unknown_device_is_ignored`, `Report_does_not_bump_device_version` (Review Focus 3: save the device with the version read before the report → succeeds).
- [ ] **Step 2: Run** `--filter "FullyQualifiedName~DeviceFirmwareReportTests"`. Expected: FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** the filter; build. Expected: PASS.
- [ ] **Step 5: Commit** "Keep DeviceManagement's copy of the reported firmware".

### Task 4: Firmware state, list column and mismatch filter

**Files:**
- Modify (SharedKernel): `Sergin.SharedKernel.Presentation.Blazor/Aggregates/Configuration/ListViewBuilder.cs` (doc), `Aggregates/AggregateViewModelJoin.cs` `Filters` (accept a `Text` field with `equals` when a component is declared; contract `[Parameter] string? Value`, `EventCallback<string?> ValueChanged`), the filter panel/chip rendering that assumes `Guid?`, `AggregateViewGuard` message
- Create: Contracts `Devices/FirmwareState.cs` (enum, order as Global Constraints), `DeviceListFields.FirmwareState` (`"firmwareState"`, Text, sort + `equals`) and `DeviceListFields.FirmwareMismatch` (`"firmwareMismatch"`, Text, `equals`, value `"true"`)
- Modify: `DeviceQueryResponse` and `GetDeviceListItem` (+ `ReportedFirmware`, `ReportedFirmwareAtUtc`, `FirmwareState`), `DeviceQueryRepository` (one private `FirmwareStateSql` constant used by detail, list, filter)
- Create: Blazor `Devices/Components/DeviceFirmwareMismatchFilter.razor(.cs)` (a switch "Firmware mismatch"), `DeviceFirmwareStateValue.razor(.cs)` (chip: icon + word; warning style for mismatch); `DeviceViewConfiguration` wires the filter and the detail/list fields; texts in `DeviceUiTexts`
- Test: `tests/.../DeviceManagement/DeviceFirmwareStateTests.cs`, `tests/.../SharedKernel/…ListTextFilterTests.cs` (probe root)

**Interfaces:**
- Consumes: Tasks 1–3 tables.
- Produces: `FirmwareState { NotReported, NoVersionsDefined, Matches, Unknown, Differs, NotExpected }`; SQL CASE in that order over `r.firmware`, `d.expected_firmware_id`'s version text, and `EXISTS` of live versions of the device's model.

- [ ] **Step 1: Write failing tests**: `State_is_each_of_six` (one device per state, including a reported text the Connector would have trimmed), `No_versions_defined_is_not_a_mismatch` (Review Focus 1), `Mismatch_filter_returns_differs_and_unknown_in_current_scope_only`, `Editing_version_text_changes_state_without_recompute`, `Readded_version_matches_again`, `Detail_shows_reported_firmware_and_state`; SharedKernel: `Text_filter_with_component_is_offered_and_sent_as_equals`, `Text_filter_without_equals_is_refused_at_start`.
- [ ] **Step 2: Run** both filters. Expected: FAIL.
- [ ] **Step 3: Implement.** SharedKernel first (commit inside `src/SharedKernel` on `feature/text-list-filter`), then DM.
- [ ] **Step 4: Run** both filters, `GeneratedDeviceViewTests`, `AggregateViewGuardTests`; build. Expected: PASS.
- [ ] **Step 5: Commit** "Show the firmware state of each device and filter mismatches" (includes the submodule pointer).

### Task 5: DM panels — firmware versions on the model page, expected firmware on the device page

**Files:**
- Create: Blazor `Manufacturers/DeviceModels/Components/FirmwareVersionsPanel.razor(.cs)`, `FirmwareVersionDialog.razor(.cs)` (add and edit), `Devices/Components/DeviceFirmwarePanel.razor(.cs)`, `SetExpectedFirmwareDialog.razor(.cs)`
- Create: `DeviceManagementPanels.cs` (`IDetailPanelConfiguration`): `FirmwareVersionsPanel` on `DeviceManagementPanelKeys.DeviceModel` (order 10, before the Connector's), `DeviceFirmwarePanel` on `DeviceManagementPanelKeys.Device` (order 10)
- Texts in `FirmwareVersionUiTexts` / `DeviceUiTexts`
- Test: `tests/.../DeviceManagement/FirmwareVersionsPanelTests.cs`, `DeviceFirmwarePanelTests.cs`

**Interfaces:**
- Consumes: Task 1 commands/query, Task 2 `SetDeviceExpectedFirmwareCommand`, Task 4 detail fields.

- [ ] **Step 1: Write failing tests**: model page renders versions newest first with devices-expecting counts; Add/Edit dialogs keep typed input on a 412 (re-read the manufacturer version, show the "changed" text); Remove is disabled when `DevicesExpecting > 0`; device page shows expected, reported and state; Set expected firmware lists only the model's versions and saves; a user without `ManufacturerPermissions.Update` / `DevicePermissions.Update` sees no write actions.
- [ ] **Step 2: Run** the two classes. Expected: FAIL.
- [ ] **Step 3: Implement** (MudPaper panels, one primary action per panel at most, chips with icon + word).
- [ ] **Step 4: Run**; build. Expected: PASS.
- [ ] **Step 5: Commit** "Edit firmware versions and expected firmware on the DeviceManagement pages".

### Task 6: Connector copies and the connection profile per firmware

**Files:**
- Create: `src/Modules/Connector/Sergin.MeterMinder.Connector.Domain/Devices/FirmwareVersion.cs` (copy row: id, model id, version, `removed_at_utc`, `source_occurred_at_utc`), consumers for the three firmware events and `dm.device.expected-firmware-set.v1` in `Application/Devices/Events/`
- Modify: `DeviceProfile` (+ `ExpectedFirmwareId`; set from create/update/expected-firmware-set events), `DeviceCreatedConsumer`, `DeviceUpdatedConsumer`, `SyncFromDeviceManagementCommandHandler` (copy versions with models, expected firmware with devices) and DM's `GetAll…` query feeding it (add a firmware list for Sync, `ManufacturerPermissions.Read`)
- Modify: `DeviceModelProfile` (+ `FirmwareConnections` child: `(FirmwareVersionReference, ConnectionProfileId)`; `SetFirmwareConnection`, `ClearFirmwareConnection`, raises `DeviceModelProfileChanged`); `DeviceProfile.EffectiveConnectionProfileId(DeviceModelProfile? model)` uses the expected firmware's override when its copy is live
- Create: Contracts `DeviceModelProfiles/Commands/{SetFirmwareConnection,ClearFirmwareConnection}` + handlers, validators (model profile update permission and version)
- Modify: connection profile delete and default-inherited checks; effective-value SQL in device profile list/panel queries returns `ConnectionProfileSource` including `Firmware` and the version text; `GetDeviceProfileByDeviceIdQueryCommand` response gains `ExpectedFirmwareVersion` (null with `ExpectedFirmwareCopied=false` when not copied)
- Migration `AddFirmware` in `cn`
- Test: `tests/.../Connector/FirmwareConnectionTests.cs`

**Interfaces:**
- Consumes: Task 1/2 event records.
- Produces: `SetFirmwareConnectionCommand(Guid Id, Guid FirmwareVersionId, Guid ConnectionProfileId)`, `ClearFirmwareConnectionCommand(Guid Id, Guid FirmwareVersionId)` on `DeviceModelProfileId`; `ConnectionProfileSource { Own, Firmware, Model, Default }`.

- [ ] **Step 1: Write failing tests**: `Precedence_own_then_firmware_then_model_then_default`, `Reported_firmware_never_changes_effective_profile` (set a reported text; same result), `Expected_firmware_not_copied_falls_through_to_model` (Review Focus 4, panel query says not copied), `Override_for_removed_firmware_is_ignored_and_dropped`, `Out_of_order_events_newest_wins`, `Sync_copies_versions_and_expected_firmware`, `Connection_profile_used_by_override_cannot_be_deleted`, `Set_firmware_connection_for_other_models_firmware_is_refused`.
- [ ] **Step 2: Run** `--filter "FullyQualifiedName~FirmwareConnectionTests"`. Expected: FAIL.
- [ ] **Step 3: Implement.** The listener (`EfDeviceDirectory.FindReadyAsync`) uses the same C# resolution.
- [ ] **Step 4: Run** the filter, `DeviceProfileInheritanceTests`, `ConnectorLookupTests`; build. Expected: PASS.
- [ ] **Step 5: Commit** "Give a firmware version its own connection profile in the Connector".

### Task 7: Reading the firmware from the meter

**Files:**
- Modify: `Connector.Domain/DeviceStandards/IDeviceStandard.cs` (+ `string FirmwareObis`), `Fid2Standard`, `GenericStandard` (`"1-0:0.2.0.255"`)
- Modify: `DeviceProfile` (+ `ReportedFirmware`, `ReportedFirmwareAtUtc`; `ReportFirmware(string raw, DateTime readAtUtc)` trims spaces and trailing NULs, raises `DeviceFirmwareReportedDomainEvent` only when the text changes or is first), translator to DM's `DeviceFirmwareReportedIntegrationEvent`; migration `AddReportedFirmware`
- Modify: `Infrastructure/Dlms/Reading/FirstContactReader.cs` (a second request after the existing three, own step `read-firmware`, decode octet or visible string as ASCII), `IDeviceDirectory`/`EfDeviceDirectory` (`RecordFirmwareAsync(Guid profileId, string raw, DateTimeOffset readAtUtc, CancellationToken)`)
- Create: Contracts `DeviceProfiles/Commands/ReadFirmware/ReadDeviceFirmwareCommand.cs` (`ITaskCommand<DeviceProfile, DeviceProfileId>`, `devices.cosem`, device-scope check as in `DeviceProfileScopeCheck`), handler that queues the GET through the existing COSEM request path (as `ReadCosemAttributeCommand` does), waits for the final row, parses and calls `ReportFirmware`
- Modify: `src/Hosts/Sergin.MeterMinder.Hosts.Connector/ConnectorWorkerExtensions.cs` — remove the outbox relay hosted service(s) so the worker relays nothing; update `src/Modules/Connector/CLAUDE.md` warning
- Modify: simulator `SimulatedMeterServer.cs` (add `GXDLMSData("1.0.0.2.0.255")` with the version), `SimulatorOptions.cs` (`FirmwareVersion`, default `"1.0.0"`; `MismatchShare` 0–1, default 0, `MismatchVersion` default `"0.9.0"`), appsettings; `ConnectorDevSeeder` / `dev-seed.sql` add versions `1.0.0` and `1.1.0` to seeded models and expect `1.0.0`
- Test: `tests/Sergin.MeterMinder.Connector.IntegrationTests/…/FirmwareReadTests.cs` (loopback with simulator), `tests/Sergin.MeterMinder.IntegrationTests.All/Connector/ReadDeviceFirmwareTests.cs`

**Interfaces:**
- Consumes: Task 3 event record; Task 6 `DeviceProfile`.
- Produces: `DeviceProfile.ReportedFirmware`, `ReportedFirmwareAtUtc`; `ReadDeviceFirmwareCommand(DeviceProfileId Id)`.

- [ ] **Step 1: Write failing tests**: `First_contact_reads_firmware_and_records_it`, `Refused_firmware_read_still_records_clock_serial_energy` (Review Focus 2; simulator without the object), `Same_text_twice_publishes_one_event` (Review Focus 3), `Changed_text_publishes_again`, `Trailing_nul_and_spaces_are_trimmed`, `Read_now_updates_read_time_even_when_unchanged`, `Read_now_on_disconnected_meter_fails_with_not_connected`, `Worker_has_no_outbox_relay` (resolve hosted services from the worker builder).
- [ ] **Step 2: Run** both test classes. Expected: FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** both, plus all of `Sergin.MeterMinder.Connector.IntegrationTests`; build. Expected: PASS.
- [ ] **Step 5: Commit** "Read the meter's firmware on every connection and on Read now".

### Task 8: Connector panels and docs

**Files:**
- Modify: `DeviceModelConnectionPanel.razor(.cs)` — section "Connection profile per firmware": one row per live version copy: version, profile or "From model", Set / Change / Clear (dialog `SetFirmwareConnectionDialog.razor(.cs)`, keeps input on 412)
- Modify: `DeviceConnectionPanel.razor(.cs)` — source text "From firmware {version}"; Firmware strip: expected (or "Not copied yet"), reported text and read time, **Read now** (`devices.cosem` on the device's scope; starts `ReadDeviceFirmwareCommand`, reloads when the run ends)
- Texts in `DeviceProfileUiTexts`, `DeviceModelProfileUiTexts`; catalog keys
- Modify: `src/Modules/Connector/CLAUDE.md` (firmware copies, overrides, reading, Read now, no worker relay), `src/Modules/DeviceManagement/CLAUDE.md` (firmware versions, expected firmware, report copy, state, panels, the inbound event record)
- Test: extend `DeviceConnectionPanelTests`, `DeviceModelConnectionPanelTests`

- [ ] **Step 1: Write failing tests**: model panel lists versions with source; Set firmware connection saves and the device panel then shows "From firmware 1.2.0"; device panel shows "Not copied yet" for an uncopied expected firmware; Read now hidden without `devices.cosem` on the device's scope; no key hex in markup.
- [ ] **Step 2: Run** the two classes. Expected: FAIL.
- [ ] **Step 3: Implement**, then the two CLAUDE.md files.
- [ ] **Step 4: Run** the whole `Sergin.MeterMinder.IntegrationTests.All` suite and `Sergin.MeterMinder.Connector.IntegrationTests`; build. Expected: 0 warnings, all PASS.
- [ ] **Step 5: Commit** "Show firmware on the Connector's Connection panels".
