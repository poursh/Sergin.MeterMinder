# COSEM Object Commands Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A person sends one COSEM GET, SET or ACTION to one meter from a page linked from the DM device detail page. The request runs as a task, and the page shows its result live.

**Architecture:** Three Connector task commands write a `cn.cosem_request` row and `pg_notify` in one transaction. `Hosts.Connector` claims the row for a meter it holds, sends the request through `DeviceContext`, writes the result and notifies back. The task in `Hosts.All` waits on that notification, with a poll as fallback. Every status change is a conditional update.

**Tech Stack:** .NET 10, EF Core + Npgsql (LISTEN/NOTIFY on a dedicated `NpgsqlConnection`), Dapper for raw SQL (as the module's query repositories do), `Sergin.Dlms` (`GetRequestNormal`, `SetRequestNormal`, `ActionRequestNormal`, `DeviceContext`), Gurux server classes in the simulator, Blazor Server + MudBlazor, xUnit + Testcontainers.

**Spec:** `docs/superpowers/specs/2026-12-13-cosem-object-commands-design.md`

## Global Constraints

- Work in this worktree (`Sergin.MeterMinder.cosem`, branch `feature/cosem-commands`). Run `git submodule update --init --recursive` once before the first build.
- Every warning is an error (`AnalysisMode=All`, SonarAnalyzer, nullable). Build with `dotnet build Sergin.MeterMinder.slnx` after every task.
- Central Package Management: no `Version` on a `PackageReference`.
- New ids: `Guid.CreateVersion7()`.
- Every write command has a FluentValidation validator next to its handler.
- Every visible text is a `TextDefinition` or `FieldText`. `.razor` holds markup only; C# goes in `.razor.cs`. Blazor injects `ISerginDispatcher`, never `ISender`/`IMediator`.
- Page routes start with `/cn/`.
- A new migration: convert the generated `<Timestamp>_<Name>.cs` to a file-scoped namespace. Leave `.Designer.cs` and the snapshot alone.
- Commits: under the user's git identity, **no `Co-Authored-By` trailer**.
- Permission names (exact): `permission.cn.devices.cosem-read`, `permission.cn.devices.cosem-write`, `permission.cn.devices.cosem-free-form`.
- Task names (exact): `cn.device-profile.read-cosem-object`, `cn.device-profile.write-cosem-object`, `cn.device-profile.send-cosem-request`.
- Channels (exact): `cn_cosem_request`, `cn_cosem_result`. Payload: the request id as text.
- Timings: unclaimed expiry 30 s; claimed limit = connection profile response timeout + 30 s; handler and worker poll 5 s; page re-read 2 s.
- Clock writes: COSEM `date-time`, clock status `0x00`, day of week from the date. HES time: UTC, deviation 0. Operator value: as entered; deviation −720…+840 or `0x8000` (not specified); Blue Book sign (UTC = local + deviation).
- Disconnect control methods send `integer 0` as the parameter.

## Review Focus

1. **A meter drops between claim and send.** Expected: the worker sees `IsConnected == false`, releases the row `claimed → pending`, and the task expires it as "not connected" after 30 s. Test in Task 9.
2. **A notification is lost** (listener connection killed). Expected: the task still finishes within one poll (5 s), and the listener reconnects. Test in Task 5.
3. **Two sends to one meter at the same moment** (two tabs). Expected: one starts and the other is refused with `Cosem.RequestInProgress`. No 500 error and no stuck run. Test in Task 6.
4. **A meter answers with an error result** (for example `read-write-denied`, or an action result other than success). Expected: the row is `failed`, `result_code` holds the result name, and the run item fails with that text. Nothing throws, and nothing retries. Test in Task 9.
5. **Clock edge values**: deviation `0x8000`, deviation −210, and the dates 2026-12-31 23:59:59 and 2028-02-29. Expected: the bytes round-trip exactly, the day of week is correct, and the formatter omits the UTC time when the deviation is not specified. Test in Task 2.

---

### Task 1: COSEM catalog in the domain

**Files:**
- Create: `src/Modules/Connector/Sergin.MeterMinder.Connector.Domain/DeviceStandards/Cosem/CosemOperation.cs`, `CosemValueKind.cs`, `CosemCatalogEntry.cs`, `CosemCatalog.cs`, `Fid2CosemCatalog.cs`
- Modify: `.../Domain/DeviceStandards/IDeviceStandard.cs`, `Fid2Standard.cs`, `GenericStandard.cs`
- Test: `tests/Sergin.MeterMinder.IntegrationTests.All/Connector/CosemCatalogTests.cs`

**Interfaces:**
- Produces:
  - `public enum CosemOperation { Get, Set, Action }`
  - `public enum CosemValueKind { None, HesTimeNow, ClockValue, ActionZero }`
  - `public sealed record CosemCatalogEntry(string Key, ushort ClassId, string Obis, CosemOperation Operation, byte Index, CosemValueKind ValueKind, bool Confirm)`. `Obis` is in the `A-B:C.D.E.F` form.
  - `public sealed class CosemCatalog { IReadOnlyList<CosemCatalogEntry> Entries; CosemCatalogEntry? Find(string key); static CosemCatalog Empty }`
  - `IDeviceStandard.Catalog { get; }` (type `CosemCatalog`)
  - `Fid2CosemCatalog.Instance`: the seven entries from the spec table, keys exactly `clock.time.get`, `clock.time.set-now`, `clock.time.set`, `disconnect.output-state.get`, `disconnect.control-state.get`, `disconnect.remote-disconnect`, `disconnect.remote-reconnect`.

- [ ] **Step 1: Write the failing tests** `Fid2_catalog_has_the_seven_entries` (keys in order; `clock.time.set` has `ClassId 8, Obis "0-0:1.0.0.255", Set, 2, ClockValue, Confirm true`; `disconnect.remote-disconnect` has `70, "0-0:96.3.10.255", Action, 1, ActionZero, true`), `Generic_catalog_is_empty`, `Find_unknown_key_returns_null`. No database: use `DeviceStandards` to resolve `fid2` and `generic`.
- [ ] **Step 2: Run** `dotnet test tests/Sergin.MeterMinder.IntegrationTests.All --filter FullyQualifiedName~CosemCatalogTests`. Expected: the build fails because `Catalog` is not defined.
- [ ] **Step 3: Implement** the types and the `Catalog` property. Keys are unique; the `CosemCatalog` constructor throws on a duplicate.
- [ ] **Step 4: Run the tests.** Expected: PASS.
- [ ] **Step 5: Commit** `Add the FID2 COSEM catalog`.

### Task 2: COSEM values (date-time, XML data elements, OBIS)

**Files:**
- Create: `src/Modules/Connector/Sergin.MeterMinder.Connector.Application/Cosem/CosemDateTime.cs`, `CosemData.cs`, `Obis.cs`
- Test: `tests/Sergin.MeterMinder.Connector.IntegrationTests/Cosem/CosemDateTimeTests.cs`, `CosemDataTests.cs`, `ObisTests.cs`. The Connector test project already references Application through the module; add a project reference if the build says otherwise.

**Interfaces:**
- Produces:
  - `public readonly record struct CosemDateTime(DateTime DateTime, short? DeviationMinutes, byte ClockStatus)`. `DateTime` is the clock's own local time as written on the wire. `DeviationMinutes = null` means `0x8000`.
    - `byte[] ToBytes()` returns the 12-byte COSEM date-time. Hundredths are `0x00`. The day of week is 1 (Monday) to 7.
    - `static ErrorOr<CosemDateTime> FromBytes(ReadOnlySpan<byte>)`
    - `DateTime? ToUtc()`: `DateTime + DeviationMinutes`, or null when the deviation is not specified.
    - `static CosemDateTime UtcNow(DateTime utc)` gives deviation 0 and status `0x00`.
  - `public static class CosemData`
    - `string OctetString(byte[])` returns `<OctetString Value="HEX" />`.
    - `string Integer(sbyte)` returns `<Int8 Value="00" />` (GXDLMS and Sergin.Dlms name a COSEM integer `Int8`).
    - `ErrorOr<XElement> ParseSingle(string xml)` refuses empty input, more than one root and unknown element names.
    - `ErrorOr<CosemValue> Read(string responseXml)` reads the GXDLMS response's data element, or its `data-access-result` / `action-result`.
  - `public sealed record CosemValue(string? ResultCode, XElement? Data)`. `ResultCode` is null on success.
  - `public static class Obis`
    - `ErrorOr<byte[]> Parse(string text)` accepts `A-B:C.D.E.F` and `A.B.C.D.E.F`, six groups each 0..255.
    - `string Format(byte[])` returns `A-B:C.D.E.F`.

- [ ] **Step 1: Write the failing tests:**
  - `Hes_time_now_encodes_utc_deviation_zero`: 2026-12-13 10:42:03 UTC gives hex `07EA0C0D07 0A2A0300 0000 00` (year 2026 = `07EA`, Sunday = 7, deviation `0000`, status `00`).
  - `Deviation_minus_210_round_trips`: bytes `FF2E` (−210), and `ToUtc()` = local − 3h30.
  - `Not_specified_deviation_is_8000_and_has_no_utc`
  - `Day_of_week_on_2028_02_29_is_tuesday`
  - `Year_end_round_trips`: 2026-12-31 23:59:59.
  - `FromBytes_refuses_wrong_length`
  - `Obis_parses_both_forms`, `Obis_refuses_group_256_and_five_groups`
  - `ParseSingle_refuses_two_roots_and_garbage`
  - `Read_returns_result_code_for_data_access_error`: input `<GetResponse><GetResponseNormal><InvokeIdAndPriority Value="C1" /><Result><DataAccessError Value="ReadWriteDenied" /></Result></GetResponseNormal></GetResponse>`; `ResultCode == "ReadWriteDenied"`.
  - `Read_returns_data_on_success`: a `<Data><OctetString .../></Data>` response.

  Capture the exact GXDLMS XML shapes by printing `ResponseResult.Responses[0]` once from the simulator in `FirstContactReaderTests`, and use those strings as fixtures.
- [ ] **Step 2: Run** `dotnet test tests/Sergin.MeterMinder.Connector.IntegrationTests --filter FullyQualifiedName~Cosem`. Expected: FAIL (types missing).
- [ ] **Step 3: Implement** the three types with `System.Xml.Linq` only. No `Sergin.Dlms` reference in Application.
- [ ] **Step 4: Run the tests.** Expected: PASS.
- [ ] **Step 5: Commit** `Add COSEM date-time, data and OBIS helpers`.

### Task 3: The request table

**Files:**
- Create: `.../Connector.Domain/CosemRequests/CosemRequest.cs`, `CosemRequestStatus.cs`; `.../Connector.Infrastructure.Data/CosemRequests/CosemRequestEntityTypeConfiguration.cs`; migration `.../Infrastructure.Data/Migrations/<ts>_AddCosemRequests.cs`
- Modify: `.../Infrastructure.Data/ConnectorDbContext.cs` (add `DbSet<CosemRequest> CosemRequests`)
- Test: `tests/Sergin.MeterMinder.IntegrationTests.All/Connector/CosemRequestSchemaTests.cs`

**Interfaces:**
- Produces:
  - `public enum CosemRequestStatus { Pending, Claimed, Succeeded, Failed, Expired, Cancelled }`. Stored as lower-case text: `pending`, `claimed`, `succeeded`, `failed`, `expired`, `cancelled`.
  - `public sealed class CosemRequest`, a plain entity (not an `AggregateRoot`), with the spec's columns:
    - `Id`, `DeviceProfileId` (`DeviceProfileId`), `DmDeviceId` (Guid), `LogicalDeviceName` (string), `TaskRunId`, `TaskRunItemId`
    - `Operation`, `ClassId`, `Obis`, `Index`, `CatalogEntry?`, `ValueXml?`
    - `Status`, `ResultCode?`, `ResultXml?`, `Error?`
    - `RequestedByUserId`, `RequestedAtUtc`, `ClaimedAtUtc?`, `ClaimedBy?`, `CompletedAtUtc?`
    - Factory: `static CosemRequest Queue(...)`, status `Pending`, id `Guid.CreateVersion7()`.
  - Table `cn.cosem_request`, with the indexes:
    - `ix_cosem_request_task_run_item_id`: unique.
    - `ix_cosem_request_device_profile_id_requested_at_utc`: `requested_at_utc` descending.
    - `ix_cosem_request_one_unfinished`: unique on `device_profile_id`, filter `status IN ('pending','claimed')`.
    - `ix_cosem_request_pending`: on `requested_at_utc`, filter `status = 'pending'`.

- [ ] **Step 1: Write the failing tests** (copy the shape of `DeviceProfileSchemaTests`). Cases:
  - `Model_has_cosem_request_with_columns`
  - `Partial_unique_index_refuses_second_unfinished_row`: inserting two pending rows for one profile throws `PostgresException` 23505.
  - `Finished_rows_do_not_block`: a succeeded row plus a pending row is fine.
  - `Run_item_is_unique`
- [ ] **Step 2: Run** `dotnet test tests/Sergin.MeterMinder.IntegrationTests.All --filter FullyQualifiedName~CosemRequestSchemaTests` (Docker). Expected: FAIL.
- [ ] **Step 3: Implement** the entity and the configuration. Then `dotnet ef migrations add AddCosemRequests` from the Infrastructure.Data project, and switch the new file to a file-scoped namespace.
- [ ] **Step 4: Run the tests.** Expected: PASS. Also run `MigrationPinTests`. Expected: PASS, or update the pin on purpose.
- [ ] **Step 5: Commit** `Add the cn.cosem_request table`.

### Task 4: Request store (task side)

**Files:**
- Create: `.../Connector.Application/CosemRequests/ICosemRequestStore.cs`; `.../Connector.Infrastructure/CosemRequests/CosemRequestStore.cs`
- Modify: `.../Connector/DeviceProfiles/DeviceProfileInstallationExtensions.cs` (register it)
- Test: `tests/Sergin.MeterMinder.IntegrationTests.All/Connector/CosemRequestStoreTests.cs`

**Interfaces:**
- Consumes: `CosemRequest`, `CosemRequestStatus` (Task 3).
- Produces (`ICosemRequestStore`):
  - `Task<ErrorOr<CosemRequest>> QueueAsync(CosemRequest request, CancellationToken ct)` inserts the row, unless one already exists for `TaskRunItemId`, and runs `pg_notify('cn_cosem_request', id)` in the same transaction.
    - `TaskRunId` is taken from `cn.task_run_items` by item id.
    - A row already present for the item is returned unchanged.
    - 23505 on `ix_cosem_request_one_unfinished` returns `Error.Conflict("Cosem.RequestInProgress")`.
  - `Task<CosemRequest?> FindByRunItemAsync(Guid runItemId, CancellationToken ct)`
  - `Task<CosemRequest?> GetAsync(Guid id, CancellationToken ct)`
  - `Task<bool> TryTransitionAsync(Guid id, CosemRequestStatus from, CosemRequestStatus to, string? error, CancellationToken ct)` is one conditional `UPDATE`. It sets `completed_at_utc` for a final status and runs `pg_notify('cn_cosem_result', id)` when the update changed a row.
  - `Task<bool> AnyUnfinishedAsync(DeviceProfileId profile, CancellationToken ct)`

- [ ] **Step 1: Write the failing tests:**
  - `Queue_twice_for_one_run_item_keeps_one_row`
  - `Queue_second_unfinished_for_profile_is_RequestInProgress`
  - `Transition_from_wrong_status_changes_nothing`
  - `Queue_notifies_cn_cosem_request`: a raw `NpgsqlConnection` runs `LISTEN` and receives the id within 2 s.
  - `Transition_notifies_cn_cosem_result`

  For run item ids, insert `cn.task_run_items` rows through the same helper `ConnectorSync` uses, or start a real task run (Task 6 adds one). Until then, insert a run and an item with raw SQL in a test helper `CosemTestRuns.CreateItemAsync`.
- [ ] **Step 2: Run** `--filter FullyQualifiedName~CosemRequestStoreTests`. Expected: FAIL.
- [ ] **Step 3: Implement** with `IDbConnectionFactory` and Dapper SQL in one transaction per method. Call `pg_notify` inside it (delivered on commit).
- [ ] **Step 4: Run the tests.** Expected: PASS.
- [ ] **Step 5: Commit** `Add the COSEM request store`.

### Task 5: LISTEN/NOTIFY listener and the result signal

**Files:**
- Create:
  - `.../Connector.Infrastructure/Notifications/PgChannelListener.cs`: a dedicated connection, `LISTEN`, `WaitAsync` loop, reconnect with backoff.
  - `.../Connector.Application/CosemRequests/ICosemResultSignal.cs`
  - `.../Connector.Infrastructure/CosemRequests/CosemResultSignal.cs`
  - `.../Connector.Infrastructure/CosemRequests/CosemResultListener.cs` (hosted service)
- Modify: `DeviceProfileInstallationExtensions.cs` (register the signal as a singleton and the listener as a hosted service)
- Test: `tests/Sergin.MeterMinder.IntegrationTests.All/Connector/CosemResultListenerTests.cs`

**Interfaces:**
- Produces:
  - `public sealed class PgChannelListener(string connectionString, string channel, Func<string, ValueTask> onPayload, ILogger logger)`. Its `Task RunAsync(CancellationToken ct)` builds the connection with `NpgsqlConnectionStringBuilder { KeepAlive = 30, Pooling = false }`. After a failure it reconnects after 1 s, 2 s, 5 s, then every 5 s, and logs each reconnect. The connection string is the module's own: the same configuration value `AddModuleDbContext` reads.
  - `ICosemResultSignal`:
    - `Task WaitAsync(Guid id, TimeSpan max, CancellationToken ct)` returns on a signal for `id` or after `max`, whichever comes first, and never throws on timeout.
    - `IDisposable Subscribe(Action<Guid> onResult)` is for pages.
  - `CosemResultSignal.Raise(Guid id)` is called by the listener.

- [ ] **Step 1: Write the failing tests:**
  - `Result_notification_wakes_waiter`: `TryTransitionAsync` → `WaitAsync` returns in under 1 s.
  - `Subscriber_sees_result`
  - `Listener_reconnects_after_backend_terminated`: `SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE query LIKE 'LISTEN cn_cosem_result%'`, then a new transition is seen within 10 s.
  - `Waiter_times_out_without_throwing`
- [ ] **Step 2: Run** `--filter FullyQualifiedName~CosemResultListenerTests`. Expected: FAIL.
- [ ] **Step 3: Implement.** Npgsql delivers notifications only during `WaitAsync` or a command. Loop on `await connection.WaitAsync(ct)`; the `Notification` event calls `onPayload`.
- [ ] **Step 4: Run the tests.** Expected: PASS.
- [ ] **Step 5: Commit** `Add the LISTEN/NOTIFY result listener`.

### Task 6: Permissions, texts and the three commands with validators

**Files:**
- Modify: `.../Application.Configurations/DeviceProfiles/DeviceProfilePermissions.cs` (add `CosemRead`, `CosemWrite`, `CosemFreeForm`), `DeviceProfileAggregateFeatureConfiguration.cs` (add them to `.Permissions(...)`), `DeviceProfileTexts.cs` (labels and error texts)
- Create (Contracts, `DeviceProfiles/Commands/Cosem/`): `ReadCosemObjectCommand.cs`, `WriteCosemObjectCommand.cs`, `SendCosemRequestCommand.cs`, `CosemClockValue.cs`
- Create (Configurations, same folder): one `…CommandConfiguration.cs` per command
- Create (Application, same folder): `CosemRequestCheck.cs` (the shared Ready, scope, in-progress and retry checks), `ReadCosemObjectCommandValidator.cs`, `WriteCosemObjectCommandValidator.cs`, `SendCosemRequestCommandValidator.cs`
- Modify: `tests/Sergin.MeterMinder.IntegrationTests.All/Tasks/task-names.txt`, `Commands/Types/catalog-keys.txt`, the dev seed that grants `permission.cn.devices.update` (find it with `graphify query "dev seed grants permission.cn.devices.update"`)
- Test: `tests/Sergin.MeterMinder.IntegrationTests.All/Connector/CosemCommandValidationTests.cs`

**Interfaces:**
- Consumes: `CosemCatalog` (Task 1), `Obis`, `CosemData` (Task 2), `ICosemRequestStore` (Task 4), DM `GetDeviceByIdQueryCommand(DeviceIntenralId)`, `IRunItemContext.RunItemId`.
- Produces:
  - `public sealed record ReadCosemObjectCommand(DeviceProfileId Id, string CatalogEntry) : ITaskCommand<DeviceProfile, DeviceProfileId>`
  - `public sealed record WriteCosemObjectCommand(DeviceProfileId Id, string CatalogEntry, CosemClockValue? Clock) : ITaskCommand<DeviceProfile, DeviceProfileId>`
  - `public sealed record CosemClockValue(DateTime DateTime, short? DeviationMinutes)`
  - `public sealed record SendCosemRequestCommand(DeviceProfileId Id, CosemOperation Operation, ushort ClassId, string Obis, byte Index, string? ValueXml) : ITaskCommand<DeviceProfile, DeviceProfileId>`
  - Each configuration: `RequirePermissions(<its permission>).Task(t => t.OnePerRecord().InactivityTimeout(TimeSpan.FromMinutes(5)))`. Not `Schedulable()`.
  - Error codes: `Cosem.RequestInProgress`, `Cosem.UnknownEntry`, `Cosem.WrongOperation`, `Cosem.ProfileNotReady`, `Cosem.NotConnected`, `Cosem.ConnectorSilent`, `Cosem.DeviceAnswered` (the description carries `result_code`). Each has an `ErrorTexts` pair in `DeviceProfileTexts`.

- [ ] **Step 1: Write the failing tests** (start through `dispatcher.StartTaskAsync(template, [new TaskTarget(profileId)])`, as `ConnectorSync` does):
  - `Read_with_write_entry_is_WrongOperation`
  - `Unknown_entry_is_UnknownEntry`
  - `Write_clock_set_without_value_is_invalid`
  - `Write_clock_deviation_841_is_invalid`
  - `Free_form_get_with_value_is_invalid`
  - `Free_form_set_without_value_is_invalid`
  - `Free_form_bad_obis_is_invalid`
  - `Free_form_two_root_xml_is_invalid`
  - `Pending_profile_is_ProfileNotReady`
  - `Device_out_of_scope_is_NotFound`: use `RbacScenario`, with the device in a sibling scope.
  - `Without_cosem_read_permission_is_forbidden`
  - `Read_permission_cannot_start_write`
  - `Second_start_while_one_unfinished_is_RequestInProgress`: one pending row is inserted directly; covers Review Focus 3.
  - `Task_names_pinned`: the existing pin test, after updating `task-names.txt` with the three names.
- [ ] **Step 2: Run** `--filter FullyQualifiedName~CosemCommandValidationTests`. Expected: FAIL.
- [ ] **Step 3: Implement.** Use one shared rule set in `CosemRequestCheck`, reused by the three validators. When `IRunItemContext.RunItemId` has a row in the store, the check passes without the other rules (spec: "A retried item skips these checks"). Task 7 adds the handlers. These tests only need refusals before a run starts. If the host refuses a command without a handler, add a stub that returns `Error.Failure("Cosem.NotImplemented")` (never `Unexpected`, which retries); Task 7 replaces it.
- [ ] **Step 4: Run the tests and the pin tests** (`TaskNamePinTests`, catalog keys, `PermissionModuleLabelTests`). Expected: PASS.
- [ ] **Step 5: Commit** `Add the COSEM task commands, permissions and validation`.

### Task 7: The task handlers (queue and wait)

**Files:**
- Create: `.../Connector.Application/DeviceProfiles/Commands/Cosem/CosemRequestRunner.cs`, `ReadCosemObjectCommandHandler.cs`, `WriteCosemObjectCommandHandler.cs`, `SendCosemRequestCommandHandler.cs`
- Test: `tests/Sergin.MeterMinder.IntegrationTests.All/Connector/CosemTaskTests.cs`, `Connector/FakeConnectorWorker.cs` (a test hosted service that claims rows by SQL and answers with a scripted outcome)

**Interfaces:**
- Consumes: `ICosemRequestStore`, `ICosemResultSignal`, `ITaskProgress`, `IRunItemContext`, `IUserContext` (for `RequestedByUserId`), `IDateTimeProvider`, `IDeviceProfileRepository`, the connection profile's response timeout (effective, as `DeviceProfile.EffectiveConnectionProfileId` resolves it).
- Produces: `CosemRequestRunner.RunAsync(CosemRequest draft, CancellationToken ct) : Task<ErrorOr<Success>>`, which implements spec steps 1–6:
  - `QueueAsync`, then loop. Each turn: `WaitAsync(id, 5 s)`, `KeepAliveAsync`, re-read the row.
  - Pending for over 30 s since `requested_at_utc`: `pending → expired` with the `Cosem.NotConnected` text.
  - Claimed for over response timeout + 30 s since `claimed_at_utc`: `claimed → failed` with `Cosem.ConnectorSilent`.
  - Cancellation: `pending → cancelled`, then rethrow `OperationCanceledException`.
  - Final mapping: `succeeded` returns `Result.Success`; `failed` with a `result_code` returns `Error.Failure("Cosem.DeviceAnswered", result_code)`; any other `failed` or `expired` returns `Error.Failure(code, error)`. Never `Unexpected`.
- The three handlers map their command to a draft:
  - Catalog Set `ClockValue`: `CosemData.OctetString(new CosemDateTime(v.DateTime, v.DeviationMinutes, 0).ToBytes())`.
  - `HesTimeNow`: `ValueXml = "hes-time-now"`, a marker that the worker resolves.
  - `ActionZero`: `CosemData.Integer(0)`.

- [ ] **Step 1: Write the failing tests** (time-sensitive ones use `FakeTimeProvider` if the host exposes `IDateTimeProvider`; otherwise shorten the timings through options `Sergin:Connector:Cosem:{UnclaimedSeconds,PollSeconds,ClaimedGraceSeconds}`, defaults 30, 5, 30). Cases:
  - `Read_succeeds_when_connector_answers`: run item Succeeded; row `succeeded`.
  - `Device_error_fails_with_result_code` (Review Focus 4): the fake answers `ReadWriteDenied`; item Failed with `Cosem.DeviceAnswered`, attempts = 1.
  - `No_connector_expires_as_not_connected`
  - `Silent_connector_fails_as_ConnectorSilent`: the fake claims and never answers.
  - `Cancel_while_pending_marks_cancelled`
  - `Retry_does_not_queue_again`: the handler's first attempt throws after queueing (test seam: a decorator on `ICosemRequestStore` that throws once after `QueueAsync`). Expected: one row and one claim.
  - `Clock_value_is_stored_as_octet_string`: `2026-12-13 14:12:03`, deviation −210 gives `ValueXml` `<OctetString Value="07EA0C0D070E0C0300FF2E00" />`.
  - `Lost_notification_is_caught_by_poll` (Review Focus 2): the fake updates the row with raw SQL without `pg_notify`; the item still succeeds within 2 poll intervals.
- [ ] **Step 2: Run** `--filter FullyQualifiedName~CosemTaskTests`. Expected: FAIL.
- [ ] **Step 3: Implement** the runner and the handlers. Add options `CosemOptions` (`SectionName = "Sergin:Connector:Cosem"`), validated on start.
- [ ] **Step 4: Run the tests.** Expected: PASS.
- [ ] **Step 5: Commit** `Run COSEM requests as tasks that wait for the Connector`.

### Task 8: Connected meters and the per-meter lock (Connector host)

**Files:**
- Modify: `.../Connector.Infrastructure/Dlms/Reading/OnlineDevices.cs`, `.../Dlms/Reading/FirstContactReader.cs`, `ConnectorListenerExtensions.cs`
- Create: `.../Connector.Infrastructure/Dlms/MeterSessions.cs`
- Test: `tests/Sergin.MeterMinder.Connector.IntegrationTests/Connector/MeterSessionsTests.cs`, `OnlineDevicesTests.cs`

**Interfaces:**
- Produces:
  - `OnlineDevices.ConnectedNames : IReadOnlyCollection<string>`: names whose connection `IsConnected`.
  - `OnlineDevices.TryGetConnected(string name, out DeviceConnection? connection) : bool`, which is false when the connection is closed.
  - `MeterSessions` (singleton): `Task<IAsyncDisposable> EnterAsync(string logicalDeviceName, CancellationToken ct)`, one `SemaphoreSlim(1,1)` per name.
  - `FirstContactReader` wraps its `DeviceContext` use in `EnterAsync`.

- [ ] **Step 1: Write the failing tests:**
  - `Closed_connection_is_not_in_ConnectedNames`: from the simulator fleet, stop one meter.
  - `Second_session_waits_for_first`
  - `Different_meters_run_in_parallel`
  - `First_contact_read_takes_the_lock`: hold the lock, connect a meter, and its read does not happen until release.
- [ ] **Step 2: Run** `dotnet test tests/Sergin.MeterMinder.Connector.IntegrationTests --filter FullyQualifiedName~MeterSessions|FullyQualifiedName~OnlineDevices`. Expected: FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run the whole Connector test project.** Expected: PASS (`FirstContactTests` still green).
- [ ] **Step 5: Commit** `Serialize meter sessions and expose connected meters`.

### Task 9: The Connector worker

**Files:**
- Create:
  - `.../Connector.Infrastructure/CosemRequests/ICosemRequestQueue.cs` and `CosemRequestQueue.cs` (SQL)
  - `.../Connector.Infrastructure/Dlms/Cosem/CosemRequestSender.cs`
  - `.../Connector.Infrastructure/Dlms/Cosem/CosemRequestWorker.cs` (hosted service)
- Modify: `ConnectorListenerExtensions.cs` (register queue, sender, worker; Connector host only)
- Test:
  - `tests/Sergin.MeterMinder.IntegrationTests.All/Connector/CosemRequestQueueTests.cs` (SQL, Docker)
  - `tests/Sergin.MeterMinder.Connector.IntegrationTests/Support/InMemoryCosemRequestQueue.cs`
  - `tests/Sergin.MeterMinder.Connector.IntegrationTests/EndToEnd/CosemRequestTests.cs`

**Interfaces:**
- Consumes: `OnlineDevices.ConnectedNames`/`TryGetConnected`, `MeterSessions`, `IDeviceConfigurationProvider.GetConfig(name)`, `CosemData`, `CosemDateTime`, `Obis` (Task 2), `PgChannelListener` (Task 5).
- Produces:
  - `ICosemRequestQueue`:
    - `Task<IReadOnlyList<CosemWork>> ClaimAsync(IReadOnlyCollection<string> names, string claimedBy, int max, CancellationToken ct)` runs the spec's `UPDATE … FOR UPDATE SKIP LOCKED` in `requested_at_utc` order.
    - `Task<bool> CompleteAsync(Guid id, bool succeeded, string? resultCode, string? resultXml, string? error, CancellationToken ct)` is conditional on `claimed` and runs `pg_notify('cn_cosem_result', id)`.
    - `Task<bool> ReleaseAsync(Guid id, CancellationToken ct)` does `claimed → pending`.
    - `Task WaitForWorkAsync(TimeSpan max, CancellationToken ct)`: the `cn_cosem_request` listener or the poll.
  - `public sealed record CosemWork(Guid Id, string LogicalDeviceName, CosemOperation Operation, ushort ClassId, string Obis, byte Index, string? ValueXml)`
  - `CosemRequestSender.SendAsync(DeviceConnection connection, CosemWork work, CancellationToken ct) : Task<CosemSendResult>`:
    - resolves `hes-time-now` to `CosemDateTime.UtcNow(clock.UtcNow)`;
    - builds `GetRequestNormal`, `SetRequestNormal` or `ActionRequestNormal` (invoke id `C1`, as `FirstContactReader.Get` does);
    - calls `DeviceContext.SendRequestAsync`, then `CosemData.Read`.
  - `public sealed record CosemSendResult(bool Succeeded, string? ResultCode, string? ResultXml, string? Error)`
  - The worker's loop, per claimed item (different meters in parallel, `max` = 32 per claim):
    1. `MeterSessions.EnterAsync`.
    2. If `TryGetConnected` is false, `ReleaseAsync` the row.
    3. Otherwise `SendAsync`, then `CompleteAsync`.

    An exception becomes `CompleteAsync(failed, error: ex.Message)`. `claimedBy` = `Environment.MachineName` + the process id.

- [ ] **Step 1: Write the failing tests:**
  - SQL (`CosemRequestQueueTests`):
    - `Claims_only_listed_names`
    - `Two_claimers_never_share_a_row`: two parallel `ClaimAsync` calls.
    - `Release_returns_to_pending`
    - `Complete_after_expiry_changes_nothing`
  - End to end (`CosemRequestTests`, simulator + in-memory queue):
    - `Clock_get_returns_date_time`
    - `Free_form_get_serial_number`: class 1, `0-0:96.1.0.255`, attr 2, gives the simulator's serial as an octet string.
    - `Two_requests_to_one_meter_run_in_order_without_second_association`
    - `Disconnected_meter_row_is_released` (Review Focus 1)
    - `Unknown_object_returns_result_code_not_exception` (Review Focus 4): GET class 1 `0-0:99.99.99.255` gives a `ResultCode` that is not null and no `Error`.
- [ ] **Step 2: Run both filters.** Expected: FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run the tests and the whole Connector test project.** Expected: PASS.
- [ ] **Step 5: Commit** `Add the Connector worker that sends COSEM requests`.

### Task 10: Simulator: disconnect control and a writable clock

**Files:**
- Modify: `tools/Sergin.MeterMinder.DeviceSimulator/Meters/SimulatedMeterServer.cs`, `MeterState.cs`
- Test: `tests/Sergin.MeterMinder.Connector.IntegrationTests/Simulator/SimulatedMeterTests.cs`, `MeterStateTests.cs`; extend `EndToEnd/CosemRequestTests.cs`

**Interfaces:**
- Produces:
  - `MeterState`: new properties `bool OutputState` (default `true`), `byte ControlState` (default `1`, connected) and `short? ClockDeviationMinutes` (default `0`). All three are saved in the state file.
  - Old state files without these fields still load, with the defaults.
  - The server adds `GXDLMSDisconnectControl("0.0.96.3.10.255")` to `everything`, with method access for methods 1 and 2 on the management association.
    - `remote_disconnect` sets output `false` and control 0.
    - `remote_reconnect` sets output `true` and control 1.
  - The clock attribute 2 becomes ReadWrite. `PreWrite` on the clock sets `ClockOffset = written UTC − now` and `ClockDeviationMinutes`. `PreRead` reports the clock with the stored deviation.

- [ ] **Step 1: Write the failing tests:**
  - `Old_state_file_loads_with_defaults`
  - `Disconnect_then_get_output_state_false`
  - `Reconnect_restores_connected`
  - `Set_clock_now_then_get_is_within_2_seconds`
  - `Set_clock_value_with_deviation_minus_210_reads_back_same_bytes`
- [ ] **Step 2: Run** the Connector test project with `--filter FullyQualifiedName~Simulator|FullyQualifiedName~CosemRequestTests`. Expected: FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run the whole Connector test project.** Expected: PASS.
- [ ] **Step 5: Commit** `Simulate disconnect control and clock writes`.

### Task 11: Queries, the page and the DM link

**Files:**
- Create (Contracts, `DeviceProfiles/Commands/Cosem/`): `GetCosemRequestsQueryCommand.cs`, `CosemRequestItem.cs`, `GetCosemPageQueryCommand.cs`, `CosemPageResponse.cs`
- Create (Application): their handlers, the query repository interface, and a list validator
- Create (Infrastructure): `.../DeviceProfiles/Repositories/Queries/CosemRequestQueryRepository.cs` (Dapper; `cosem_request` is not soft-deletable or scoped, but its join to `device_profile` adds `deleted_at_utc IS NULL`)
- Create (Presentation.Blazor, `DeviceProfiles/Cosem/`): `CosemPage.razor` + `.razor.cs`, `CosemGuidedForm.razor` + `.cs`, `CosemFreeFormForm.razor` + `.cs`, `CosemRequestCard.razor` + `.cs`, `CosemHistory.razor` + `.cs`, `CosemUiTexts.cs`, `CosemResultFormatter.cs`
- Modify: `src/Modules/DeviceManagement/Sergin.MeterMinder.DeviceManagement.Presentation.Blazor/Devices/DeviceViewConfiguration.cs`, `DeviceUiTexts.cs`
- Test: `tests/Sergin.MeterMinder.IntegrationTests.All/Connector/CosemPageTests.cs`, `CosemResultFormatterTests.cs`

**Interfaces:**
- Consumes: the three commands (Task 6), `ICosemResultSignal.Subscribe` (Task 5), `CosemDateTime`, `CosemData` (Task 2), `CosemCatalog` (Task 1).
- Produces:
  - `GetCosemPageQueryCommand(Guid DmDeviceId)` returns `CosemPageResponse(DeviceProfileId? ProfileId, string DeviceIdText, DeviceStandardCode? Standard, DeviceProfileStatus? Status, DeviceProfilePendingReason? PendingReason, DateTime? LastReadAtUtc, IReadOnlyList<string> CatalogKeys)`.
    - Permission `CosemRead`.
    - Scope check through DM `GetDeviceByIdQueryCommand`. NotFound when the device is out of reach.
    - `ProfileId` is null when the device has no live profile.
  - `GetCosemRequestsQueryCommand(DeviceProfileId Id, Guid? RunId, int Page, int PageSize = 50)` returns a list of `CosemRequestItem`, newest first, plus `Current`. `Current` is the row whose item belongs to `RunId` (joined through `cn.task_run_items.run_id`) when given, else the newest row.
  - `CosemRequestItem(Guid Id, string? CatalogEntry, CosemOperation Operation, ushort ClassId, string Obis, byte Index, CosemRequestStatus Status, string? ResultCode, string? ResultXml, string? Error, string RequestedBy, DateTime RequestedAtUtc, DateTime? CompletedAtUtc)`. `RequestedBy` is the user's display name.
  - Route `@page "/cn/devices/{DeviceId:guid}/cosem"`, with a breadcrumb back to `/dm/devices/{DeviceId}`.
  - `CosemResultFormatter.Format(string? catalogEntry, string resultXml) : string`, which follows the spec's formatter rules:
    - clock: `yyyy-MM-dd HH:mm:ss`, deviation and status, plus ` (UTC yyyy-MM-dd HH:mm:ss)` when the deviation is set;
    - output state: Connected / Disconnected;
    - control state: Disconnected / Connected / Ready for reconnection.
  - DM: `view.Link(DeviceUiTexts.CosemCommands, Icons.Material.Outlined.SettingsRemote, id => $"/cn/devices/{id}/cosem")`. The text is "COSEM commands".
- Page behaviour (spec, "The page"):
  - Guided and Free-form tabs. Free-form is shown only with `CosemFreeForm`.
  - Confirm before every entry with `Confirm`, and before free-form Set and Action.
  - The deviation field shows "deviation −210 = UTC+03:30" live.
  - Send calls `StartTaskAsync` and keeps `RunId`. The card shows "Queued" until a row appears.
  - The page subscribes to the signal and re-reads every 2 s while the current request is unfinished. It disposes the subscription and the timer.

- [ ] **Step 1: Write the failing tests:**
  - `CosemResultFormatterTests`:
    - `Clock_with_deviation_shows_utc`
    - `Clock_without_deviation_has_no_utc` (Review Focus 5)
    - `Output_state_false_is_Disconnected`
    - `Control_state_2_is_Ready_for_reconnection`
  - `CosemPageTests` (follow `DeviceProfilePageTests`):
    - `Page_renders_guided_for_fid2`
    - `Free_form_tab_hidden_without_permission`
    - `Generic_device_without_free_form_shows_no_guided_message`
    - `Device_without_profile_shows_no_profile_message`
    - `Out_of_scope_device_is_not_found`
    - `History_lists_newest_first`
    - `Dm_device_detail_has_cosem_link`
    - `PseudoLocaleSweepTests` includes the new page
- [ ] **Step 2: Run** `--filter FullyQualifiedName~Cosem`. Expected: FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run the tests, the catalog-keys pin and `AggregateViewGuardTests`.** Expected: PASS.
- [ ] **Step 5: Commit** `Add the COSEM commands page and link it from the device`.

### Task 12: Full check, docs and the browser click-through

**Files:**
- Modify: `src/Modules/Connector/CLAUDE.md` (a "COSEM requests" section: table, statuses, channels, worker, lock, permissions), `docs/architecture/tasks.md` (Connector opted in: add the three tasks), `src/Hosts/Sergin.MeterMinder.Hosts.Connector/README.md` (how to try a request with the simulator)

- [ ] **Step 1: Run every suite** (start Docker Desktop first if `docker info` fails):
  ```bash
  dotnet build Sergin.MeterMinder.slnx
  dotnet test tests/Sergin.MeterMinder.IntegrationTests.All/Sergin.MeterMinder.IntegrationTests.All.csproj
  dotnet test tests/Sergin.MeterMinder.Connector.IntegrationTests/Sergin.MeterMinder.Connector.IntegrationTests.csproj
  dotnet test src/Libraries/Dlms/Sergin.Dlms.Tests/Sergin.Dlms.Tests.csproj
  ```
  Expected: all pass, 0 warnings.
- [ ] **Step 2: Headless browser check.** Use Playwright-Python against Hosts.All, with Hosts.Connector and the simulator running. Steps:
  1. Open a seeded device in DM, then the "COSEM commands" link.
  2. Read the clock. Expected: Succeeded with a date.
  3. Remote disconnect (confirm). Expected: Succeeded.
  4. Read the output state. Expected: Disconnected.
  5. Reconnect.
  6. Set the clock to a value with deviation −210. Expected: a read shows the same value.
  7. Stop the simulator and read again. Expected: Failed, "meter not connected", after about 30 s.

  Save screenshots in the scratchpad.
- [ ] **Step 3: Update the docs.** Then run `graphify update .` and `python .claude/skills/graphify/scripts/graphify_repair.py`.
- [ ] **Step 4: Commit** `Document COSEM requests`.
