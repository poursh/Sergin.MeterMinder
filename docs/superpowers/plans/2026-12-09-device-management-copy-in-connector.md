# Device Management events and the copy in `cn` — Implementation Plan (PR 2)

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Device Management publishes its device, device model and manufacturer changes, and the Connector keeps a slim copy of the names it shows. "Open missing" becomes "Sync from Device Management", and the device profile list and detail show the device's id text and its model.

**Architecture:**
- **DM side.** Aggregates raise new domain events. Translators turn them into five integration events, written through the outbox.
- **`cn` side.** Consumers write three copy tables:
  - `cn.device`;
  - `cn.device_model`, which keeps a tombstone when a model is removed;
  - `cn.manufacturer`.

  Each row keeps the source time of the event that last wrote it, and an older event never overwrites a newer row.
- **Sync.** It pages DM's device list and a new "all device models" list in process. It writes the copy stamped with the time the sync started, then opens missing profiles as before.

**Tech Stack:** .NET 10, EF Core + Npgsql (snake_case), MediatR, the SharedKernel outbox/inbox, Dapper raw-SQL reads, xUnit + Testcontainers.

**Spec:** `docs/superpowers/specs/2026-12-09-device-standards-and-model-profiles-design.md`, section "PR 2".

**Branch:** `dm-copy` in worktree `.claude/worktrees/dm-copy`, stacked on `device-standards` (PR #83). Once #83 merges, rebase it onto `main`.

## Global Constraints

- Integration events are at-least-once and unordered. Every consumer derives from `InboxIntegrationEventHandler<TEvent, IConnectorUnitOfWork>`.
- **Last writer by source time wins.** An event applies only if its `OccurredOnUtc` is strictly newer than the row's `source_occurred_at_utc`. An older event, or one with an equal time, is acknowledged and dropped. Compare times truncated to whole microseconds, Postgres `timestamptz` precision (see Task 3).
- A removed model keeps its row, with `removed_at_utc` set. Any later `added` or `renamed` event for it is dropped, whatever its time. Model ids are Guid v7 and never reused.
- A deleted device: `DeviceDeletedConsumer` deletes the `cn.device` row (builder's choice in the spec: delete, not mark). The `cn.retired_device` tombstone already exists, so a later `created` or `updated` event for it is dropped.
- The Connector never reads `dm` tables. A module's migration writes only its own schema.
- Wire names, exactly:
  - `dm.device.updated.v1`
  - `dm.device-model.added.v1`
  - `dm.device-model.renamed.v1`
  - `dm.device-model.removed.v1`
  - `dm.manufacturer.updated.v1`
- `dm.device.created.v1` is unchanged.
- Sync keeps the permission `permission.cn.devices.update` (`DeviceProfilePermissions.Update`).
- The build treats warnings as errors.
- A scaffolded migration needs a file-scoped namespace.
- `catalog-keys.txt` is sorted with `LC_ALL=C` and has CRLF line endings.
- Never add a `Co-Authored-By` trailer (CLAUDE.md).

## Calls made in this plan (differ from the spec's letter; flag at review)

1. **The manufacturer name is its own copy, `cn.manufacturer`.** The spec has no such table: it keeps `manufacturer_name` on every model row and fans a rename out to them. That loses data under reordering.
   - **Case 1.** A model is renamed at t1, then its manufacturer at t2. If the manufacturer event arrives first, it stamps the model row t2, and the model rename is then dropped.
   - **Case 2.** A rename arrives before any model row exists. It updates nothing, and a later `added` event writes the old manufacturer name for good.

   With its own row, each name keeps its own source time. The fan-out disappears, and what a person sees is the same.
2. **The new DM query is `GetAllDeviceModelsQueryCommand`, not `GetDeviceModelListQueryCommand`.** That name is taken by the per-manufacturer child list.
   - It is untyped (no `IListOf<Manufacturer>`): the generated views require exactly one `IListOf<Manufacturer>` (`AggregateViewModelJoin.Single`), and the manufacturer list is that one.
   - Its configuration calls `.Texts(DeviceModelTexts.Category)`.
   - An untyped request is checked on the caller's current scope, which `Hosts.All` defaults to Root.
3. **The device profile list shows Manufacturer and Model as two columns, not one combined column.**
4. **The copy uses plain names (user decision):** classes `Device`, `DeviceModel`, `Manufacturer` in `Sergin.MeterMinder.Connector.Domain.Devices`, tables `cn.device`, `cn.device_model`, `cn.manufacturer`, `IDeviceRepository`, `DeviceCopyWriter`. They are not aggregates (no `AggregateRoot`, no commands); each class says in its doc comment that it is a read-only copy written only by the consumers and the sync. A file that imports both DM's and the Connector's domain namespaces uses a `using` alias.

## Review Focus

1. **The manufacturer is renamed, then an older `added` event arrives for one of its models.** The newer manufacturer name stays. Test: `ManufacturerUpdated_ThenAnOlderModelAdded_KeepsTheNewerManufacturerName` (Task 3).
2. **Sync runs while an event newer than the sync's start was already applied.** The row keeps the event's values. Test: `Sync_NeverOverwritesARowNewerThanTheSync` (Task 4).
3. **Sync never deletes or tombstones copy rows for devices or models it did not list.** That covers devices out of the caller's reach and models removed before the sync. Test: `Sync_LeavesCopiesItDidNotListAlone` (Task 4).
4. **Two events within one microsecond.** An older event must not win because the stored time was truncated. Test: `Apply_OlderWithinTheSameMicrosecond_IsDropped` (Task 3).
5. **A profile whose device or model is not in the copy yet** is still listed. It shows its DM id and a blank model, not a missing row. Tests: `ProfileWithoutACopy_ShowsTheDeviceManagementId` and `ProfileWhoseModelIsNotCopied_IsStillListed` (Task 5).

---

### Task 1: Device Management publishes device, model and manufacturer changes

**Files:**
- Modify: `src/Modules/DeviceManagement/Sergin.MeterMinder.DeviceManagement.Domain/Devices/Device.cs`
- Modify: `src/Modules/DeviceManagement/Sergin.MeterMinder.DeviceManagement.Domain/Manufacturers/Manufacturer.cs`
- Modify these handlers to inject `IDateTimeProvider clock` and pass `clock.UtcNow`:
  - `.Application/Devices/Commands/Update/UpdateDeviceCommandHandler.cs`
  - `.Application/Manufacturers/Commands/Update/UpdateManufacturerCommandHandler.cs`
  - `.Application/Manufacturers/Commands/Delete/DeleteManufacturerCommandHandler.cs`
  - `.Application/Manufacturers/DeviceModels/Commands/{Add,Rename,Remove}/*CommandHandler.cs`
- Create integration events, each a `sealed record … : IIntegrationEvent` with `[IntegrationEventName]`:
  - `.Application.Contracts/Devices/Events/DeviceUpdatedIntegrationEvent.cs`
  - `.Application.Contracts/Manufacturers/Events/ManufacturerUpdatedIntegrationEvent.cs`
  - `.Application.Contracts/Manufacturers/DeviceModels/Events/DeviceModel{Added,Renamed,Removed}IntegrationEvent.cs`
- Create translators, each `internal sealed … : IIntegrationEventTranslator<TDomainEvent>`, shaped like `DeviceCreatedTranslator`:
  - `.Application/Devices/Events/DeviceUpdatedTranslator.cs`
  - `.Application/Manufacturers/Events/ManufacturerUpdatedTranslator.cs`
  - `.Application/Manufacturers/DeviceModels/Events/DeviceModel{Added,Renamed,Removed}Translator.cs`
- Modify the tests that call the changed domain methods:
  - `tests/Sergin.MeterMinder.IntegrationTests.All/Manufacturers/DeviceModels/DeviceModelTests.cs` (lines 157-158);
  - `tests/Sergin.MeterMinder.IntegrationTests.All/Scoping/RecordScopeTests.cs:153`.
- Test: `tests/Sergin.MeterMinder.IntegrationTests.All/Events/DeviceManagementChangeEventTests.cs`

**Interfaces:**
- Produces (domain, new parameters last):
  - `Device.Update(DeviceId deviceId, DeviceModelInternalId deviceModelId, DateTime updatedAtUtc)` always raises `DeviceUpdatedDomainEvent(Guid Id, DateTime OccurredOnUtc, DeviceIntenralId DeviceId, DeviceId DeviceIdText, DeviceModelInternalId DeviceModelId)`.
  - `Manufacturer.Update(ManufacturerName name, ManufacturerAddress? address, DateTime updatedAtUtc)` raises `ManufacturerUpdatedDomainEvent(Guid Id, DateTime OccurredOnUtc, ManufacturerId ManufacturerId, ManufacturerName Name)`.
  - `Manufacturer.AddModel(DeviceModelName name, DateTime addedAtUtc)` raises `DeviceModelAddedDomainEvent(Guid Id, DateTime OccurredOnUtc, ManufacturerId ManufacturerId, ManufacturerName ManufacturerName, DeviceModelInternalId DeviceModelId, DeviceModelName Name)`, only on success.
  - `Manufacturer.RenameModel(DeviceModelInternalId id, DeviceModelName name, DateTime renamedAtUtc)` raises `DeviceModelRenamedDomainEvent`, with the same shape as Added, only on success.
  - `Manufacturer.RemoveModel(DeviceModelInternalId id, DateTime removedAtUtc)` raises `DeviceModelRemovedDomainEvent(Guid Id, DateTime OccurredOnUtc, ManufacturerId ManufacturerId, DeviceModelInternalId DeviceModelId, DeviceModelName Name)`, only on success.
  - `Manufacturer.MarkDeleted(DateTime deletedAtUtc)` raises one `DeviceModelRemovedDomainEvent` per model in `Models`.
    - The caller must have loaded the manufacturer with `GetWithModelsAsync`; the delete handler already does.
    - Call it before `Remove`, as `Device.MarkDeleted` is called.
    - This settles the spec's "Builder: confirm the cascade" question: no `dm.manufacturer.deleted.v1`.
  - Domain event ids use `Guid.CreateVersion7()`. The records are trailing records in `Device.cs` and `Manufacturer.cs`.
- Produces (contracts, primitive types, wire names from Global Constraints):
  - `DeviceUpdatedIntegrationEvent(Guid Id, DateTime OccurredOnUtc, Guid DeviceId, string DeviceIdText, Guid DeviceModelId)`
  - `DeviceModelAddedIntegrationEvent(Guid Id, DateTime OccurredOnUtc, Guid DeviceModelId, Guid ManufacturerId, string Name, string ManufacturerName)`
  - `DeviceModelRenamedIntegrationEvent(...)`: the same parameters as Added.
  - `DeviceModelRemovedIntegrationEvent(Guid Id, DateTime OccurredOnUtc, Guid DeviceModelId, Guid ManufacturerId, string Name)`
  - `ManufacturerUpdatedIntegrationEvent(Guid Id, DateTime OccurredOnUtc, Guid ManufacturerId, string Name)`

- [ ] **Step 1: Write the failing tests.** In `DeviceManagementChangeEventTests`, reuse `DeviceIntegrationEventTests`' helpers: dispatch through `ISerginDispatcher`, and send guarded commands with the `VersionedDispatch.SendAt…VersionAsync` helpers.
  - `UpdateDevice_WritesADeviceUpdatedRow`: exactly one `dm.device.updated.v1` row whose content holds the device id, the new id text and the model id.
  - `AddDeviceModel_WritesAnAddedRow_WithTheManufacturerName`: one `dm.device-model.added.v1` row holding the model id and the manufacturer's name.
  - `RenameDeviceModel_WritesARenamedRow`: one `dm.device-model.renamed.v1` row holding the new name.
  - `RemoveDeviceModel_WritesARemovedRow`: one `dm.device-model.removed.v1` row holding the model id.
  - `DeleteManufacturer_WritesARemovedRowPerModel`: add two models with no devices, delete the manufacturer, then find exactly two `dm.device-model.removed.v1` rows, one per model id.
  - `UpdateManufacturer_WritesAnUpdatedRow`: one `dm.manufacturer.updated.v1` row holding the new name.
  - `AddDeviceModel_Refused_WritesNoRow`: a duplicate name is refused, and no `added` row holds that name a second time.
- [ ] **Step 2: Run them to see them fail.** Run: `dotnet test tests/Sergin.MeterMinder.IntegrationTests.All --filter FullyQualifiedName~DeviceManagementChangeEventTests`. Expected: build error, then 7 failures once stubs compile.
- [ ] **Step 3: Implement.** Add the domain events, the method parameters, `MarkDeleted`, the handler clock injection, the contracts and the translators. Fix the two test call sites by passing `DateTime.UtcNow`.
- [ ] **Step 4: Run them to see them pass.** Run the same command. Expected: 7 passed. Then run `dotnet test … --filter "FullyQualifiedName~Events|FullyQualifiedName~Manufacturers|FullyQualifiedName~Updates"`. Expected: all pass. The `IntegrationEventTypeRegistry` start guard passes with the five new names.
- [ ] **Step 5: Commit.** `git commit -m "Publish Device Management's device, model and manufacturer changes"`

### Task 2: DM list of every live device model

**Files:**
- Create contracts in `src/Modules/DeviceManagement/Sergin.MeterMinder.DeviceManagement.Application.Contracts/Manufacturers/DeviceModels/Commands/GetAll/`:
  - `GetAllDeviceModelsQueryCommand.cs`
  - `GetAllDeviceModelsListItem.cs`
  - `AllDeviceModelListFields.cs`
- Create in `.Application/Manufacturers/DeviceModels/Commands/GetAll/`:
  - `GetAllDeviceModelsQueryCommandHandler.cs`
  - `GetAllDeviceModelsQueryCommandValidator.cs`
  - `IGetAllDeviceModelsQueryRepository.cs`
- Create: `.Application.Configurations/Manufacturers/DeviceModels/Commands/GetAll/GetAllDeviceModelsQueryCommandConfiguration.cs`
- Modify: `.Application/Manufacturers/DeviceModels/IDeviceModelAllQueryRepository.cs` to extend the new interface.
- Modify: `.Infrastructure/Manufacturers/DeviceModels/Repositories/Queries/DeviceModelQueryRepository.cs`
- Create: `.Presentation.WebApi/Manufacturers/DeviceModels/Endpoints/GetAll/GetAllDeviceModelsEndpoint.cs`, `GET /device-models`, with `.Produces<…>()` as the other list endpoints have.
- Modify the composition root's installation extensions:
  - register `IGetAllDeviceModelsQueryRepository`, `AddTransient` against the existing implementation;
  - map the endpoint.
- Test: `tests/Sergin.MeterMinder.IntegrationTests.All/Manufacturers/DeviceModels/AllDeviceModelsQueryTests.cs`

**Interfaces:**
- Produces:
  - `public sealed record GetAllDeviceModelsQueryCommand : ListQuery<GetAllDeviceModelsListItem>`: untyped (see Call 2), with an explicit constructor `(Paggination paggination, Term? term = default, Filtering? filtering = default, Sorting? sorting = default)`.
  - `public sealed record GetAllDeviceModelsListItem(Guid Id, string Name, Guid ManufacturerId, string ManufacturerName)`
  - `AllDeviceModelListFields`:
    - `Name = "name"`, `ManufacturerName = "manufacturerName"`;
    - `Set = ListFieldSet.Create(ListField.SortOnly(Name), ListField.SortOnly(ManufacturerName))`;
    - both ids have `FieldText`s in `DeviceModelTexts.Category` already.
  - Configuration: `builder.RequirePermissions(ManufacturerPermissions.Read).Texts(DeviceModelTexts.Category);`
  - Handler: `IListQueryHandler<GetAllDeviceModelsQueryCommand, GetAllDeviceModelsListItem>`.
  - SQL:
    - reads `dm.device_model m JOIN dm.manufacturer f`, with `m.deleted_at_utc IS NULL AND f.deleted_at_utc IS NULL`;
    - columns map `name` to `m.name` and `manufacturerName` to `f.name`;
    - search covers `m.name` and `f.name`, with tie-breaker `m.id`;
    - uses the two-statement `QueryMultipleAsync` shape, as `DeviceModelQueryRepository.GetListAsync` does.

- [ ] **Step 1: Write the failing tests.**
  - `GetAllDeviceModels_ListsLiveModelsAcrossManufacturers`:
    - Setup: two manufacturers, one model each, with unique names, found by `Term`.
    - Assert: both items, each with its own `ManufacturerId` and `ManufacturerName`.
  - `GetAllDeviceModels_LeavesOutRemovedModelsAndDeletedManufacturers`:
    - Setup: remove one model, and delete a second manufacturer that has one model.
    - Assert: neither appears.
  - `GetAllDeviceModels_RefusesAnUnknownSort`:
    - Setup: sort by `"deviceCount"`.
    - Assert: `ErrorType.Validation` with code `Sorting`.
  - `GetAllDeviceModels_WithoutManufacturerRead_IsForbidden`:
    - Setup: a caller with no grant, set up as in `DispatcherUserContextTests`.
    - Assert: `ErrorType.Forbidden`.
- [ ] **Step 2: Run them to see them fail.** Run: `dotnet test … --filter FullyQualifiedName~AllDeviceModelsQueryTests`. Expected: compile failure.
- [ ] **Step 3: Implement the slice.**
  - If `CommandTypeGuard` or `FieldTextGuard` refuses the untyped list query at host start, stop.
  - Ledger a ruling naming the refusal.
  - Make the smallest change that satisfies it. Do not add `IListOf<Manufacturer>`: it breaks the manufacturer views.
- [ ] **Step 4: Run them to see them pass.** Expected: 4 passed. Run `--filter "FullyQualifiedName~Commands|FullyQualifiedName~FieldTextGuard|FullyQualifiedName~Aggregates"`. Expected: all pass, with the new configuration accepted.
- [ ] **Step 5: Commit.** `git commit -m "Add Device Management's list of every live device model"`

### Task 3: The Connector keeps the copy

**Files:**
- Create in `src/Modules/Connector/Sergin.MeterMinder.Connector.Domain/Devices/`:
  - `Device.cs`
  - `DeviceModel.cs`
  - `Manufacturer.cs` (with `public sealed record ManufacturerReference(Guid Value) : IValueObject<Guid>;` trailing)
  - `IDeviceRepository.cs`
  - `SourceTime.cs`
- Create in `.Infrastructure.Data/Devices/`:
  - `DeviceEntityTypeConfiguration.cs`
  - `DeviceModelEntityTypeConfiguration.cs`
  - `ManufacturerEntityTypeConfiguration.cs`
  - `Converters/ManufacturerReferenceConverter.cs`
- Create: `.Infrastructure.Data/Migrations/<timestamp>_AddDeviceManagementCopy.cs` (scaffolded, then converted to a file-scoped namespace).
- Create: `.Infrastructure/Devices/Repositories/DeviceRepository.cs`, registered transient in `Sergin.MeterMinder.Connector/DeviceProfiles/DeviceProfileInstallationExtensions.cs`.
- Create in `.Application/Devices/`:
  - `DeviceCopyWriter.cs` (registered scoped)
  - `Events/DeviceUpdatedConsumer.cs`
  - `Events/DeviceModelAddedConsumer.cs`
  - `Events/DeviceModelRenamedConsumer.cs`
  - `Events/DeviceModelRemovedConsumer.cs`
  - `Events/ManufacturerUpdatedConsumer.cs`
- Modify `.Application/DeviceProfiles/Events/DeviceCreatedConsumer.cs` and `DeviceDeletedConsumer.cs` to write the copy as well.
- Test: `tests/Sergin.MeterMinder.IntegrationTests.All/Connector/DeviceCopyRuleTests.cs` (no database).
- Test: `tests/Sergin.MeterMinder.IntegrationTests.All/Connector/DeviceManagementCopyTests.cs`.

**Interfaces:**
- Produces (Domain; plain `sealed class`es like `RetiredDevice`, private constructor, private setters):
  - `static class SourceTime`, with `DateTime Of(DateTime utc)`: it truncates to whole microseconds (`utc.AddTicks(-(utc.Ticks % 10))`) and specifies `DateTimeKind.Utc`. Every stored and every compared time goes through it.
  - `Device`: `DeviceReference DeviceId`, `string DeviceIdText`, `DeviceModelReference DeviceModelId`, `DateTime SourceOccurredAtUtc`.
    - `static Device Record(DeviceReference id, string deviceIdText, DeviceModelReference modelId, DateTime occurredOnUtc)`
    - `bool Apply(string deviceIdText, DeviceModelReference modelId, DateTime occurredOnUtc)`: true and applied only when `SourceTime.Of(occurredOnUtc) > SourceOccurredAtUtc`.
  - `DeviceModel`: `DeviceModelReference DeviceModelId`, `string Name`, `ManufacturerReference ManufacturerId`, `DateTime? RemovedAtUtc`, `DateTime SourceOccurredAtUtc`.
    - `static Record(id, name, manufacturerId, occurredOnUtc)` and `static RecordRemoved(id, name, manufacturerId, occurredOnUtc)`.
    - `bool Apply(string name, ManufacturerReference manufacturerId, DateTime occurredOnUtc)`: false when removed or not newer.
    - `bool MarkRemoved(DateTime occurredOnUtc)`: applies whenever not yet removed, whatever the time, and sets `RemovedAtUtc` and `SourceOccurredAtUtc` to the event's time.
  - `Manufacturer`: `ManufacturerReference ManufacturerId`, `string Name`, `DateTime SourceOccurredAtUtc`.
    - `static Record(id, name, occurredOnUtc)`
    - `bool Apply(string name, DateTime occurredOnUtc)`
  - `IDeviceRepository`:
    - `GetDeviceAsync(DeviceReference, ct)`, `GetModelAsync(DeviceModelReference, ct)`, `GetManufacturerAsync(ManufacturerReference, ct)`: each returns the tracked row or null.
    - `GetDevicesAsync(IReadOnlyCollection<DeviceReference>, ct)`, `GetModelsAsync(…)`, `GetManufacturersAsync(…)`: each returns an `IReadOnlyDictionary` keyed by id, for the sync's batches.
    - `void Insert(Device)`, `void Insert(DeviceModel)`, `void Insert(Manufacturer)`, `void Remove(Device)`.
- Produces (Application) `internal sealed class DeviceCopyWriter(IDeviceRepository copy)`. Each method returns whether it wrote:
  - `bool WriteDevice(Device? existing, DeviceReference id, string deviceIdText, DeviceModelReference modelId, DateTime occurredOnUtc)`: inserts when `existing` is null, else `Apply`.
  - `bool WriteModel(DeviceModel? existing, DeviceModelReference id, string name, ManufacturerReference manufacturerId, DateTime occurredOnUtc)`
  - `bool WriteRemovedModel(DeviceModel? existing, DeviceModelReference id, string name, ManufacturerReference manufacturerId, DateTime occurredOnUtc)`
  - `bool WriteManufacturer(Manufacturer? existing, ManufacturerReference id, string name, DateTime occurredOnUtc)`
- Tables, all in `cn`:
  - `device`: `device_id uuid` PK, `device_id_text text NOT NULL`, `device_model_id uuid NOT NULL`, `source_occurred_at_utc timestamptz NOT NULL`.
  - `device_model`: `device_model_id uuid` PK, `name text NOT NULL`, `manufacturer_id uuid NOT NULL`, `removed_at_utc timestamptz NULL`, `source_occurred_at_utc timestamptz NOT NULL`.
  - `manufacturer`: `manufacturer_id uuid` PK, `name text NOT NULL`, `source_occurred_at_utc timestamptz NOT NULL`.
  - PK names: `pk_device`, `pk_device_model`, `pk_manufacturer`.
- Consumer rules. Each consumer loads, calls the writer and lets the base save.
  - `DeviceCreatedConsumer`: writes the device unless `profiles.IsRetiredAsync`. Keep its profile logic as it is: when it throws for lack of a default connection profile, the copy rolls back and is retried with it.
  - `DeviceUpdatedConsumer`: drops the event if the device is retired, else writes the device.
  - `DeviceDeletedConsumer`: also removes the `device` row when present.
  - `DeviceModelAdded` and `DeviceModelRenamed` consumers: write the model, and also write the manufacturer from the event's `ManufacturerName` at the event's time.
  - `DeviceModelRemovedConsumer`: writes the removed model.
  - `ManufacturerUpdatedConsumer`: writes the manufacturer, inserting the row when none exists.

- [ ] **Step 1: Write the failing rule tests** (`DeviceCopyRuleTests`, no fixture, construct the domain types directly).
  - `Apply_Newer_Applies` and `Apply_Older_IsDropped`
  - `Apply_EqualTime_IsDropped`
  - `Apply_OlderWithinTheSameMicrosecond_IsDropped`:
    - Setup: record at `t + 9 ticks`, then apply at `t + 5 ticks`, where `t` is a whole microsecond.
    - Assert: `false`, and the name is unchanged.
  - `RemovedModel_IgnoresALaterApply`:
    - Setup: `MarkRemoved` at t1, then `Apply` at t2 > t1.
    - Assert: `false`.
  - `MarkRemoved_AppliesEvenWhenOlder`:
    - Setup: record at t2, then `MarkRemoved` at t1 < t2.
    - Assert: `true`, and `RemovedAtUtc` is set.
- [ ] **Step 2: Write the failing copy tests** (`DeviceManagementCopyTests`).
  - Deliver hand-built envelopes through `InProcessIntegrationEventDispatcher`, as `DeviceProfileLifecycleTests.DeviceDeleted_BeforeCreated_OpensNoProfile` does, for ids that `dm` never saw.
  - Read the rows through `IConnectorDbContext.Set<…>().AsNoTracking()`.
  - Tests:
    - `DeviceCreated_CopiesTheDevice`
    - `DeviceUpdated_Newer_ReplacesTheCopy`
    - `DeviceUpdated_Older_IsDropped`
    - `DeviceDeleted_DropsTheCopy_AndALaterUpdateIsDropped`
    - `ModelAdded_CopiesTheModelAndItsManufacturer`
    - `ModelRenamed_Older_IsDropped`
    - `ModelRemoved_BeforeAdded_LeavesTheTombstone`: the row has `RemovedAtUtc` set, and the name comes from the removed event.
    - `ManufacturerUpdated_RenamesTheManufacturer`
    - `ManufacturerUpdated_Older_IsDropped`
    - `ManufacturerUpdated_ThenAnOlderModelAdded_KeepsTheNewerManufacturerName`
    - `ManufacturerUpdated_ForAnUnknownManufacturer_RecordsIt`
    - `SameMessageDeliveredTwice_AppliesOnce`: deliver an `updated` envelope twice by the same message id, then a third, older envelope.
- [ ] **Step 3: Run them to see them fail.** Run: `dotnet test … --filter "FullyQualifiedName~DeviceCopyRuleTests|FullyQualifiedName~DeviceManagementCopyTests"`. Expected: compile failure.
- [ ] **Step 4: Implement the domain, EF configurations and repository.** Then scaffold the migration:

  ```bash
  dotnet ef migrations add AddDeviceManagementCopy \
    --project src/Modules/Connector/Sergin.MeterMinder.Connector.Infrastructure.Data \
    --startup-project src/Hosts/Sergin.MeterMinder.Hosts.All
  ```

  - Convert the migration to a file-scoped namespace.
  - Check it creates only the three tables and touches nothing else.
- [ ] **Step 5: Implement the writer and the consumers.** The consumers are found by the `AddSerginCore` scan. Check `DeviceProfileSchemaTests.Indexes_CarryTheDeviceProfilePrefix` still holds: the new tables have no `ix_device_profile_` index.
- [ ] **Step 6: Run them to see them pass.** Expected: all pass. Then run `--filter FullyQualifiedName~Connector`. Expected: all pass, except the known flake `OpenMissing_WhenAProfileIsOpenedMeanwhile_ReturnsARetryableError`, which passes alone.
- [ ] **Step 7: Commit.** `git commit -m "Keep a copy of Device Management's devices, models and manufacturers in cn"`

### Task 4: "Open missing" becomes "Sync from Device Management"

**Files:** rename the folder `OpenMissing/` to `Sync/` in each project, and every type `OpenMissingDeviceProfiles*` to `SyncFromDeviceManagement*`:
- `.Application.Contracts/DeviceProfiles/Commands/Sync/SyncFromDeviceManagementCommand.cs` and `…CommandResponse.cs`
- `.Application/DeviceProfiles/Commands/Sync/SyncFromDeviceManagementCommandHandler.cs`
- `.Application.Configurations/DeviceProfiles/Commands/Sync/SyncFromDeviceManagementCommandConfiguration.cs`
- `.Presentation.WebApi/DeviceProfiles/Endpoints/Sync/SyncFromDeviceManagementEndpoint.cs`, route `/device-profiles/sync`
- `.Presentation.Blazor/DeviceProfiles/Pages/DeviceProfileSyncPage.razor{,.cs}`, route `/cn/device-profiles/sync`
- Modify:
  - `DeviceProfileViewConfiguration.cs`: the create route becomes `/cn/device-profiles/sync`, the command label `DeviceProfileUiTexts.Sync`, and the icon `Icons.Material.Filled.Sync`.
  - `DeviceProfileTexts.cs` and `DeviceProfileUiTexts.cs`
  - `IConnectorUnitOfWork.cs` and `ConnectorDbContext.TrySaveDeviceProfilesAsync`
  - both `GlobalUsings.cs` files that import the `OpenMissing` namespace
  - `DeviceProfileInstallationExtensions.cs`
  - `tests/…/Commands/Types/catalog-keys.txt`
  - `tests/…/Localization/PseudoLocaleSweepTests.cs:70`
  - `tests/…/Connector/DeviceProfilePageTests.cs`: `EditAndOpenMissing_Render` becomes `EditAndSync_Render`.
  - `tests/…/Connector/DeviceProfileCommandTests.cs`, its `OpenMissing_*` tests.

**Interfaces:**
- Consumes: `DeviceCopyWriter` and `IDeviceRepository` (Task 3); `GetAllDeviceModelsQueryCommand` and `GetAllDeviceModelsListItem` (Task 2); `GetDeviceListQueryCommand` and `GetDeviceListItem(Guid Id, string DeviceId, Guid DeviceModelId, string DeviceModelName, Guid ManufacturerId, string ManufacturerName)` (DM, unchanged).
- Produces:
  - `SyncFromDeviceManagementCommand : ICommand<SyncFromDeviceManagementCommandResponse>, ICreateCommand<DeviceProfile, DeviceProfileId>` (no fields)
  - `SyncFromDeviceManagementCommandResponse(int DevicesCopied, int ModelsCopied, int ProfilesOpened)`
- Handler order:
  1. Take `DateTime syncedAtUtc = clock.UtcNow` before the first read.
  2. Page every model through `GetAllDeviceModelsQueryCommand`, `PageSize` 500. Per page, batch-load the existing rows, then call `WriteModel` and `WriteManufacturer` at `syncedAtUtc`.
  3. Page devices as today. Per page, call `WriteDevice` at `syncedAtUtc`, and collect devices without a profile.
  4. Open the missing profiles exactly as today, with the same settings and name rules.
  5. Save once with the widened try-save.
  - Either query refused (Forbidden, validation): return its errors and save nothing.
  - Nothing is ever removed or tombstoned by the sync.
- `IConnectorUnitOfWork.TrySaveDeviceProfilesAsync` is renamed `TrySaveSyncAsync`. It also answers `false` on 23505 for `pk_device`, `pk_device_model` and `pk_manufacturer`, since a consumer inserted the row first. Compare constraint names by equality, not prefix: `pk_device` is a prefix of `pk_device_model` and `pk_device_profile`.
- Texts:
  - Remove `OpenMissing`, `OpenMissingExplained`, `OpenMissingDone` and `OpenedMeanwhile`.
  - Add in `DeviceProfileUiTexts`:
    - `Sync` = "Sync from Device Management"
    - `SyncExplained` = "Copies the device and model names the Connector shows from Device Management, and opens a Pending profile for every device that has none. It reads the devices in the current scope only: run it at the root to sync the whole fleet. Retired devices are left alone."
    - `SyncDone` = "Copied {Devices} devices and {Models} models; opened {Opened} device profiles."
  - Add in `DeviceProfileTexts`: `ChangedMeanwhile` = "Device profiles or names were written meanwhile, so this run saved nothing. Run it again.", with error code `DeviceProfiles.ChangedMeanwhile`.
  - Keep `NoSettings`.

- [ ] **Step 1: Rename the tests and write the new failing ones** in `DeviceProfileCommandTests`:
  - `Sync_OpensOneProfilePerDeviceWithout_AndIsIdempotent`: the old test renamed. The second run answers `ProfilesOpened == 0`.
  - `Sync_CopiesDevicesAndModels`:
    - Setup: create a manufacturer, a model and a device through DM, then delete the copy rows (`cn.device`, `cn.device_model`, `cn.manufacturer`) the consumers wrote.
    - Assert: after sync, the rows are back with DM's names.
  - `Sync_NeverOverwritesARowNewerThanTheSync`:
    - Setup: deliver a `dm.device.updated.v1` envelope with `OccurredOnUtc = DateTime.UtcNow.AddHours(1)` and text `"from-the-future"` for a real DM device, then run sync.
    - Assert: the row's text is still `"from-the-future"`.
  - `Sync_LeavesCopiesItDidNotListAlone`:
    - Setup: deliver `created` and `added` envelopes for ids DM never saw, then run sync.
    - Assert: both rows are unchanged, and none is tombstoned.
  - `Sync_WhenAProfileIsOpenedMeanwhile_ReturnsARetryableError`: the old race test renamed. It expects code `DeviceProfiles.ChangedMeanwhile`.
- [ ] **Step 2: Run them to see them fail.** Run: `--filter FullyQualifiedName~DeviceProfileCommandTests`. Expected: compile failure.
- [ ] **Step 3: Implement the rename and the handler.**
  - Update `catalog-keys.txt`: drop the four old keys, add `connector.device-profiles.sync`, `…sync-done`, `…sync-explained` and `connector.device-profiles.errors.changed-meanwhile`.
  - Sort with `LC_ALL=C sort`, then keep CRLF.
- [ ] **Step 4: Check no old name is left.** Run `grep -rn "OpenMissing\|open-missing\|Open missing\|OpenedMeanwhile" src tests docker-compose --include=*.cs --include=*.razor --include=*.txt --include=*.md --include=*.sql`. Expected: nothing.
- [ ] **Step 5: Run them to see them pass.** Expected: all pass. Then run `--filter "FullyQualifiedName~Connector|FullyQualifiedName~PseudoLocaleSweep|FullyQualifiedName~MigrationPin|FullyQualifiedName~FieldTextGuard"`. Expected: all pass.
- [ ] **Step 6: Commit.** `git commit -m "Turn Open missing into Sync from Device Management, which also fills the copy"`

### Task 5: The device profile list and detail show the device and its model

**Files:**
- Modify: `.Application.Contracts/DeviceProfiles/Commands/GetList/GetDeviceProfileListItem.cs`, `DeviceProfileListFields.cs`
- Modify: `.Application.Contracts/DeviceProfiles/Commands/GetOne/DeviceProfileQueryResponse.cs`
- Modify: `.Application.Configurations/DeviceProfiles/DeviceProfileTexts.cs`
- Modify: `.Presentation.Blazor/DeviceProfiles/DeviceProfileUiTexts.cs` (`SearchPlaceholder`)
- Modify: `.Infrastructure/DeviceProfiles/Repositories/Queries/DeviceProfileQueryRepository.cs`
- Modify: `.Presentation.Blazor/DeviceProfiles/DeviceProfileViewConfiguration.cs`
- Modify: `tests/…/Commands/Types/catalog-keys.txt`
- Test: `tests/Sergin.MeterMinder.IntegrationTests.All/Connector/DeviceProfileListTests.cs`; extend `DeviceProfilePageTests.cs`.

**Interfaces:**
- `GetDeviceProfileListItem` gains, after `Id`: `string DeviceIdText, string? ModelName, string? ManufacturerName`.
- `DeviceProfileQueryResponse` gains, after `DeviceId`: `string DeviceIdText, string? ModelName, string? ManufacturerName`.
- `DeviceProfileListFields`:
  - add `DeviceIdText = "deviceIdText"` and `ModelName = "modelName"`, both `SortOnly`;
  - keep `LogicalDeviceName` (sort) and `Status` (filter).
- `DeviceProfileTexts`:
  - add `DeviceIdText = Category.Field("DeviceIdText", "Device")`, `ModelName = Category.Field("ModelName", "Model")` and `ManufacturerName = Category.Field("ManufacturerName", "Manufacturer")`;
  - change `SearchPlaceholder` to "Search device, name, model or system title…".
- SQL, in both reads:
  - `LEFT JOIN cn.device d ON d.device_id = p.device_id`
  - `LEFT JOIN cn.device_model m ON m.device_model_id = d.device_model_id`
  - `LEFT JOIN cn.manufacturer f ON f.manufacturer_id = m.manufacturer_id`
  - `coalesce(d.device_id_text, p.device_id::text) AS deviceIdText`, `m.name AS modelName`, `f.name AS manufacturerName`
  - A removed model still shows its name.
  - Columns: `deviceIdText` maps to `coalesce(d.device_id_text, p.device_id::text)`, `modelName` to `m.name`.
  - Search columns: that coalesce, `p.logical_device_name`, `m.name`, and the system title hex.
- View configuration:
  - The list's title becomes `x => x.DeviceIdText`; that is the link column, and it is never null.
  - The detail's title becomes `x => x.DeviceIdText`, so the trail's tail is the id text.
  - The detail's link to `/dm/devices/{DeviceId}` moves to the `DeviceIdText` field.
  - `DeviceId` loses `.Shown()`.

- [ ] **Step 1: Write the failing tests** (`DeviceProfileListTests`). Open profiles through the real DM-to-`cn` path (create a device, wait for its profile), then send `GetDeviceProfileListQueryCommand` with a unique `Term`.
  - `List_ShowsTheDeviceIdTextAndModel`
  - `List_SearchesByModelName`
  - `List_SortsByDeviceIdText`: two devices, ascending.
  - `ProfileWithoutACopy_ShowsTheDeviceManagementId`: delete the `device` row, then expect `DeviceIdText == deviceId.ToString()`.
  - `ProfileWhoseModelIsNotCopied_IsStillListed`: delete the `device_model` row, then expect `ModelName` null and the item still present.
  - `Detail_TitleIsTheDeviceIdText`: in `DeviceProfilePageTests`, the prerendered detail page contains the id text inside the page title.
- [ ] **Step 2: Run them to see them fail.** Expected: compile failure.
- [ ] **Step 3: Implement.** Update `catalog-keys.txt` with the three new field keys: `…fields.device-id-text.label`, `…fields.model-name.label` and `…fields.manufacturer-name.label`, with the suffixes the existing fields use. Sort and keep CRLF.
- [ ] **Step 4: Run them to see them pass.** Expected: all pass. Then run `--filter "FullyQualifiedName~Connector|FullyQualifiedName~PseudoLocaleSweep|FullyQualifiedName~FieldTextGuard|FullyQualifiedName~Aggregates"`. Expected: all pass.
- [ ] **Step 5: Commit.** `git commit -m "Show the device id and model on the device profile pages"`

### Task 6: Documentation and the full suite

**Files:**
- `src/Modules/Connector/CLAUDE.md`:
  - a section on the copy (three tables, the source-time rule, the tombstones, the `manufacturer` call);
  - the Sync command replacing the Open missing bullet;
  - the list's join.
- `src/Modules/DeviceManagement/CLAUDE.md`: the five new events and `Manufacturer.MarkDeleted`.
- `.claude/CLAUDE.md`:
  - the "Domain events" bullet (aggregates that raise, the event names);
  - the "Outbox" bullet (DM now publishes seven events, which the Connector consumes);
  - the `Connector/` test list (`DeviceManagementCopyTests`, `DeviceCopyRuleTests`, `DeviceProfileListTests`);
  - the `Manufacturers/` mention of `AllDeviceModelsQueryTests`.
- `src/Hosts/Sergin.MeterMinder.Hosts.Connector/README.md`: any mention of Open missing.

- [ ] **Step 1: Update the docs.** Check: the grep from Task 4 Step 4, over `*.md`, returns only `docs/superpowers/` history.
- [ ] **Step 2: Build.** Run: `dotnet build Sergin.MeterMinder.slnx`. Expected: 0 warnings, 0 errors.
- [ ] **Step 3: Run the full suites.**
  - `dotnet test tests/Sergin.MeterMinder.Connector.IntegrationTests/Sergin.MeterMinder.Connector.IntegrationTests.csproj`: expect all to pass.
  - `dotnet test tests/Sergin.MeterMinder.IntegrationTests.All/Sergin.MeterMinder.IntegrationTests.All.csproj`: expect all to pass, except the 3 TickerQ skips. The known flake (the renamed `Sync_WhenAProfileIsOpenedMeanwhile_…`) must pass when run alone.
- [ ] **Step 4: Commit.** `git commit -m "Document the Device Management copy in cn"`
