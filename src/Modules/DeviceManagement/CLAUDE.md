# DeviceManagement module

Schema `dm`, routes `/dm/`, texts `device-management.*`, permissions `permission.dm.*`.
Devices, manufacturers and device models of the Head-End System.

Cross-module rules are in the root `.claude/CLAUDE.md` and `docs/architecture/`. This file covers only what is specific to this module.

## Aggregates

| Root | Children | Features | Scope of permission checks |
|---|---|---|---|
| `Device` | none | `Audited().SoftDeletable().Versioned().Scoped()` | current scope |
| `Manufacturer` | `DeviceModel`, and its `FirmwareVersion` | `Audited().SoftDeletable().Versioned()` | any scope (the catalog is global) |

`Device` is the only scoped aggregate in the platform.

### Device

- `Domain/Devices/Device.cs`. Id type `DeviceIntenralId` (misspelled on purpose). `DeviceId` is the business string key.
- A device holds `DeviceModelId`. It does not store its manufacturer; the manufacturer is reached through the model.
- The foreign key `dm.device.device_model_id` is `ON DELETE RESTRICT`. A reference across aggregates never cascades.
- `DeviceId` is an alternate key: `IUniqueKeyRepository<DeviceId>`, backed by the unique index `ix_device_device_id` (partial, live rows).

- A device holds `ExpectedFirmwareId` (`dm.device.expected_firmware_id`, nullable, FK `ON DELETE RESTRICT`). `SetDeviceExpectedFirmwareCommand` (a `ITransitionCommand` with the version `NotShown`, hidden in the views for now) sets or clears it; its validator needs a live version of the device's model (`FirmwareBelongsToModelAsync`). `Device.Update` clears it when the model changes.
- `RemoveFirmwareVersionCommandValidator` refuses while a live device in any scope expects the version (`AnyDeviceExpectingFirmwareAsync`). A soft delete fires no foreign key.
- `DeviceQueryResponse` carries the expected version's id, text and release date; they ride the gRPC `DeviceData` as optional fields.

### Manufacturer and DeviceModel

- `Manufacturer`: `Name` required, `Address` optional. `ManufacturerAddressConverter` is the reference for a nullable converter.
- Manufacturer names are not unique. There is no alternate key.
- `DeviceModel` is an entity inside `Manufacturer`, in `Domain/Manufacturers/DeviceModels/`. Created only by `Manufacturer.AddModel`.
- `AddModel` and `RenameModel` refuse a duplicate name themselves. The guarantee is the unique index `ix_device_model_manufacturer_id_name`.
- Mapped with `HasMany(...).WithOne()` from the manufacturer, not `OwnsMany`. Reason: `Device` holds a foreign key to the model, and EF refuses an owned type there.
- No `IDeviceModelRepository`. Writes go through the manufacturer.
- **`AddModel` needs the models loaded.** Use `IManufacturerRepository.GetWithModelsAsync`, never `GetAsync`. `GetAsync` loads no models, so the duplicate check would see nothing.
- `ModelExistsAsync` is the only lookup of a model from outside the aggregate.
- Model commands use the manufacturer's permission (`ManufacturerPermissions.Update`) and the manufacturer's version.
- `GetDeviceModelByIdQueryCommand` is keyed by both ids. A model under the wrong manufacturer is `NotFound`.
- `GetDeviceModelListQueryCommand` takes `ManufacturerId` as a constructor argument, not as a filter.

### Firmware versions

- `FirmwareVersion` is an entity inside `DeviceModel` (`Domain/Manufacturers/DeviceModels/`), written only through `Manufacturer.AddFirmware`, `UpdateFirmware` and `RemoveFirmware`. Version text (at most 100) is trimmed and unique per model among live rows (`ix_firmware_version_device_model_id_version`); note at most 500.
- `GetWithModelsAsync` also loads each model's firmware: a model or manufacturer removal raises one `FirmwareVersionRemovedDomainEvent` per version.
- Commands carry `RootId` and `DeviceModelId` and use the manufacturer's permission and version. The list query is unpaged; `DevicesExpecting` counts live devices of every scope.
- Generated manufacturer views need `FirmwareVersion` declared: `FirmwareVersionsSection` draws nothing. The model page's panel is added by key.
- The model-to-firmware foreign key is `DeleteBehavior.ClientCascade` (database `ON DELETE RESTRICT`). `Restrict` would null a dropped version's key and the row-version interceptor could not find its manufacturer.

### Reported firmware and firmware state

- The Connector's `cn.device.firmware-reported.v1` is consumed by `DeviceFirmwareReportedConsumer`, which keeps one row per device in `dm.device_firmware_report` (`DeviceFirmwareReport`: the text, the read time, the event's own time). The newest **read** wins; a late older report changes nothing, and a report for an unknown or deleted device is dropped. The event record, `DeviceFirmwareReportedIntegrationEvent`, is declared here in `Application.Contracts/Devices/Events` because DM consumes it and references no Connector type. The Connector's worker names it to its event registry; `Hosts.All` does not.
- `DeviceQueryResponse` and the list item carry the report (text, read time) and `FirmwareState`, computed in SQL by `DeviceQueryRepository` from the device's expected version, its model's live versions and the report: `NotReported`, `NoVersionsDefined`, `Matches`, `Unknown`, `Differs`, `NotExpected`, decided in that order. A mismatch is `Differs` or `Unknown`; a model with no live version is never one. The enum's names travel as text: do not reorder or rename.
- The device list has the firmware state column and `DeviceFirmwareMismatchFilter`. The report lags the Connector by the outbox delay, and only while `Hosts.All` relays the `cn` outbox. An unchanged Read now publishes nothing, so the report's read time is the time of the last **change**.
- Pages: `FirmwareVersionsPanel` on the model page (order 10, panel key `dm.device-model`: add, edit, remove a version; versions are model facts; `FirmwareVersionsSection` is only the empty stand-in that keeps the generated views from drawing the child), `DeviceFirmwarePanel` on the device page (expected, reported, state, and `SetExpectedFirmwareDialog`). The Connector's own Firmware strip and per-firmware connection profile section are added to the same pages by panel key from its module.

## Slices

Routes are WebApi routes. Permission names: `DevicePermissions` and `ManufacturerPermissions` (Read, Update, Delete), plus `DevicePermissions.ReadProfile`.

| Feature | Route | Permission | Version |
|---|---|---|---|
| Create device | `POST /dm/devices` | Device Update (the device lands in the current scope) | |
| Update device | `PUT /dm/devices/{id}` | Device Update | yes |
| Delete device | `DELETE /dm/devices/{id}` | Device Delete | yes |
| Get device, list, overview, audit | `GET /dm/devices...` | Device Read | |
| Read profile (task) | page only | Device ReadProfile | no |
| Create manufacturer | `POST /dm/manufacturers` | Manufacturer Update | |
| Update manufacturer | `PUT /dm/manufacturers/{id}` | Manufacturer Update | yes |
| Delete manufacturer | `DELETE /dm/manufacturers/{id}` | Manufacturer Delete | yes |
| Get manufacturer, list, overview, audit | `GET /dm/manufacturers...` | Manufacturer Read | |
| Add, rename, remove model | `/dm/manufacturers/{id}/models...` | Manufacturer Update | yes (manufacturer's) |
| Get model, list | `GET /dm/manufacturers/{id}/models...` | Manufacturer Read | |
| All models (for Connector Sync) | in process | Manufacturer Read | |

## Validators

Every write command has one except `ReadDeviceProfileCommand`. List queries have one too.

- `CreateDeviceCommandValidator(IDeviceRepository devices, IManufacturerRepository manufacturers)`:
  - shape: `DeviceId` not empty, at most 100; `DeviceModelId` not empty.
  - `MustBeUniqueIn(devices)` on `DeviceId`.
  - `MustExistIn(manufacturers.ModelExistsAsync, DeviceModelTexts.Singular)` on `DeviceModelId`.
- `UpdateDeviceCommandValidator` checks uniqueness with `IsTakenByOtherAsync`, which leaves the device itself out.
- `AddDeviceModelCommandValidator` is shape only. The handler returns not-found for a missing manufacturer. `AddModel` refuses a duplicate name.
- `DeleteManufacturerCommandValidator` refuses while a live device uses one of its models (`AnyUsingManufacturerAsync`).
- `RemoveDeviceModelCommandValidator` refuses while a live device uses the model (`AnyUsingModelAsync`).

These two exist because a soft delete fires no foreign key.

## Things that are easy to break

- **Deleting a manufacturer** calls `Manufacturer.MarkDeleted(time)` before `Remove`. It raises a removal per model, so the Connector hears about each one.
- **Uniqueness and in-use checks look in every scope** (`DeviceRepository.InEveryScope`). A device id taken in another scope is still taken.
- **Counts that decide Remove ignore scope.** `ManufacturerOverview.Devices` and `GetDeviceModelListItem.DeviceCount` count live devices in every scope, the same as the Remove validator. A per-scope count would show 0 on a model that Remove then refuses.
- **Raw SQL filters only its own table** for soft delete. A device on a model deleted in a race still shows the model name.
- **`DeviceQueryResponse` is on the gRPC wire.** Adding a field means also changing `devices.proto`, `DeviceGrpcService`, `GetDeviceByIdGrpcInvoker` and `DeviceGrpcRoundTripTests`. The version is not on the record: the repository splits it off (`splitOn: "rowVersion"`).
- **Query repository interface names**: `IDeviceAllQueryRepositoriy` is misspelled. Match it. `IManufacturerAllQueryRepository` is spelled correctly. Do not copy the typo there.
- **Texts and permissions together.** A permission's label key follows the root's text category. Adding `Texts(...)` later moves every label key and orphans stored translations. Declare both in the same configuration.

## Read profile task

`ReadDeviceProfileCommand(DeviceIntenralId Id) : ITaskCommand<Device, DeviceIntenralId>, ISelectable` in `Devices/Commands/ReadProfile/`.

- Configuration: `RequirePermissions(DevicePermissions.ReadProfile)`, `InactivityTimeout(2 minutes)`, `Schedulable()`, `OnePerRecord()`.
- Task name `dm.device.read-device-profile`.
- The handler only simulates a read: three 1-second steps reporting 33, 66 and 100 percent. It reads no meter and writes nothing.
- `OnePerRecord()`: one unfinished read per device, because two reads would talk to one meter at once.
- Pages: a split button on the device detail (with Schedule… and View schedules), a row action and a bulk action on the list.

`DeviceManagementDbContext` opts into tasks (`ITasksDbContext`, `ApplyTasks()`).

## Outbox

`DeviceManagementDbContext` implements `IOutboxDbContext`.

Publishes, each from a domain event through a translator in `.Application`:

- `dm.device.created.v1`, `dm.device.updated.v1`, `dm.device.deleted.v1`
- `dm.manufacturer.updated.v1`
- `dm.device-model.added.v1`, `dm.device-model.renamed.v1` (both carry the manufacturer name), `dm.device-model.removed.v1`
- `dm.firmware-version.added.v1`, `dm.firmware-version.updated.v1`, `dm.firmware-version.removed.v1` (one removal per version when its model or manufacturer goes)

Each event carries the time from `IDateTimeProvider`. The Connector orders its copy by that time.

Consumes `sk.scopes.moved.v1` through SharedKernel's `ScopePathRewriteHandler`, which rewrites `dm.device.scope_path`.

## Pages

All pages are generated. Each page file is `@page`, `@layout SerginPageLayout` and one generated view.

- `Devices/DeviceViewConfiguration.cs` is the one place for Device UI facts: routes, titles, Read profile, delete confirms, links, the manufacturer-to-model picker, the scope filter (`DeviceScopeFilter`) and the overview slots.
- `Manufacturers/ManufacturerViewConfiguration.cs` holds the manufacturer and model pages, including the model section and `DisabledWhen` for Remove.
- The generated form turns a blank `Address` into `null`.
- Panel keys: `DeviceManagementPanelKeys.Device` (`dm.device`, on `DeviceViewConfiguration`) and `DeviceModel` (`dm.device-model`, on the model child view). Another module adds its panels to these pages by key (the Connector adds its Connection panel). A key names one view for good: do not rename it.
- Models have no nav entry. The manufacturer page is the entry point.
- Nav: Devices and Manufacturers, in `DeviceManagementNavigation`. Each requires its Read permission.

## Texts

- `.Application.Configurations`: `DeviceTexts`, `ManufacturerTexts`, `DeviceModelTexts` (fields, `Singular`, errors).
- RCL: `DeviceUiTexts`, `ManufacturerUiTexts`, `DeviceModelUiTexts`, and `DeviceManagementUiTexts.MenuTitle`.
- `DeviceTexts` has a `FieldText` for every `DeviceListFields` id too.
- The duplicate model name error key is in `Domain/Manufacturers/ManufacturerErrorKeys.cs`.

## Designs

- Device models: `docs/superpowers/specs/2026-09-16-device-models-design.md`
- Full CRUD: `docs/superpowers/specs/2026-10-01-dm-full-crud-design.md`
- Child folder layout: `docs/superpowers/specs/2026-09-17-child-entity-folder-layout-design.md`
