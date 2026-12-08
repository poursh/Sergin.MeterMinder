# Connector module — design

Date: 2026-12-03. Builds on `2026-12-02-device-simulator-and-connector-design.md` (branch `device-simulator`).

## Intent

The Connector today is a host with its logic inside it: one set of keys from options, frame counters in memory,
no database. That is enough for the simulator and not for real meters, which each carry their own keys.

The Connector becomes a **module** like the others (schema `cn`), and `Sergin.MeterMinder.Hosts.Connector` becomes
a thin host that composes it. The module holds **what it takes to talk to a meter**: keys, connection settings and
frame counters. It **never stores meter data**: readings leave as integration events for another module to keep.

## Goals

- A `Connector` module with the usual layering, composed by two hosts over one database:
  - `Hosts.All` composes it for its pages (settings, profiles, key entry);
  - `Hosts.Connector` composes it for the listener (identify, read, save counters).
- **DeviceManagement owns which devices exist.** Creating a device opens a meter profile in `cn`; deleting it
  retires the profile. The Connector never reads `dm` tables.
- **Connection settings are shared** (option 2): a named `ConnectionSettings` record serves many meter profiles,
  and a device model may name a default.
- **Keys are per meter**, typed in on the profile page (import from a manufacturer's key file is a later slice).
- Push counters survive a restart, so a replayed push is refused after a Connector restart too.
- A worker bootstrap in SharedKernel so a host without UI or HTTP can compose modules.

## Non-goals (this design)

- Storing readings or any other meter data in `cn`.
- Key import (designed here, built later).
- The gRPC Remote module that lets `Hosts.All` ask the Connector host for a read now.
- Online/offline status in the UI (the in-memory gauge stays).
- Scope on meter profiles (they are global, like manufacturers).
- An external secret store (Vault, Key Vault).

## Anti-goals

- A key is never shown after it is saved, never logged, never in an event, never in a response record.
- The Connector never queries another module's schema; it learns about devices only through events.
- A meter with no ready profile is never read.

## Approaches considered

1. **Everything on the meter profile.** Least to build; every setting repeats on every meter, and a fleet-wide
   change touches every row.
2. **Shared connection settings plus a per-meter profile.** Chosen: one edit changes a fleet, a profile stays small
   (name, keys, counters), a meter that needs other settings gets its own record. Costs a second aggregate and its
   pages.
3. **Settings in configuration files, keys in the database.** Least UI; settings are not editable on screen and
   both hosts must carry identical files, with silent drift when they do not.

Also rejected earlier: putting the communication slices inside DeviceManagement and composing that module in the
Connector host (two processes running one UI module's outbox and tasks; unclear ownership).

## Design

### Projects

`src/Modules/Connector/`, the standard set (copy UserAccess as the template, `/add-module`):
`Sergin.MeterMinder.Connector.Domain`, `.Application.Contracts`, `.Application.Configurations`, `.Application`,
`.Infrastructure`, `.Infrastructure.Data`, `.Presentation.WebApi`, `.Presentation.Blazor`, and the composition root
`Sergin.MeterMinder.Connector` with `ConnectorModule : ISerginWebApiModule, ISerginWebUiModule`.
Schema `cn`, routes `/cn/`, texts `connector.*`, permissions `permission.cn.*`.

The DLMS-facing code now in the host (`ConnectivityPushIdentifierProvider`, `PushAuthenticator`,
`ConnectorDeviceConfigurationProvider`, `FirstContactReader`, `OnlineMeters`, `ConnectorFrames`) moves into
`.Infrastructure` (folder `Dlms/`), the only project that references Sergin.Dlms. The module exposes one
extension, `AddConnectorListener(...)`, that the Connector host calls to add the listener; `Hosts.All` does not
call it, so the UI host opens no port.

### Domain

**`ConnectionSettings`** (aggregate root; `Audited().SoftDeletable().Versioned()`):
- `Name` (unique among live rows), `ClientSap` (default 1), `ClientSystemTitle` (8 bytes), `SecuritySuite` (0),
  `SecurityPolicy` (3), `MaxPduSize`, `ResponseTimeout`. (No `IdentificationTimeout`: until the push names the
  meter there are no settings to read it from, so it is the listener option `Sergin:Connector:IdentificationTimeoutSeconds`.)
- Delete is refused while a live profile uses it (validator rule, as `DeleteManufacturer`).

**`MeterProfile`** (aggregate root; `Audited().SoftDeletable().Versioned()`):
- `DeviceId` — DeviceManagement's internal device id (Guid), unique among live rows.
- `LogicalDeviceName` (16 characters, FID2 §4.2) and `SystemTitle` (8 bytes, derived from the name, FID2 §4.1),
  both nullable until entered, each unique among live rows. The system title is the lookup key: a ciphered push
  carries it in clear before the tag is checked.
- `ConnectionSettingsId` (reference to another aggregate).
- `Keys`: encryption, authentication and master key, stored encrypted (see Key protection), each nullable.
- `HighestPushCounter` (`uint?`): null until a push is accepted (a new meter's first push carries 0, which is then
  accepted), and null again after the encryption or authentication key changes, since the meter's counter restarts with
  its keys. A push is accepted when the stored value is null or below its counter.
- `Status`, derived: **Pending** (name or a key missing), **Ready**, **Retired** (soft-deleted).

The outgoing counter (HES to meter) is not stored: Sergin.Dlms reads it from the meter at every association
through the public client (`0-0:43.1.0`), which is how the reads already work.

### Events in, events out

- **DeviceManagement** raises `DeviceCreated` from `Device.Create` and `DeviceDeleted` from a delete behaviour, and
  translates them to `dm.device.created.v1` (`DeviceId`, `DeviceModelId`, the device's `DeviceId` text) and
  `dm.device.deleted.v1` (`DeviceId`). These are DeviceManagement's first integration events.
- **The Connector** consumes them with `InboxIntegrationEventHandler`s:
  - created: open a Pending profile with the settings mapped to the device model, or the default settings record;
    if the device's `DeviceId` text is a valid FID2 logical device name, pre-fill the name;
  - deleted: retire the profile.
- **Out:** `cn.meter.read.v1` (logical device name, device id, meter clock, serial, active energy import, read at)
  replaces the in-memory `OnlineMeters.Read` as the way a reading leaves. No consumer is built yet; the gauge and
  log lines stay.

### Model defaults

`cn.connection_settings_model` maps a DeviceManagement device model id to a `ConnectionSettings` id. It is a value
list on `ConnectionSettings` ("default for these models"), edited on the settings page. With no mapping, the
settings record marked `IsDefault` is used; at most one live record is the default (a deferrable exclusion
constraint, `ex_connection_settings_one_default`).

### Listener flow (Hosts.Connector)

1. A meter connects; the identifier provider waits for a push as today.
2. From the 0xDB header it reads the system title, loads the **Ready** profile with that title and its settings.
   No such profile: the connection is refused and logged (`connector.identification.unknown-title`).
3. It verifies the tag with that profile's keys (`PushAuthenticator.Open`), checks title against name, and
   accepts the counter only if `HighestPushCounter` is null or below it, saving the new value before identifying.
4. `IDeviceConfigurationProvider` builds the `DeviceConfiguration` from the profile and its settings.
5. `FirstContactReader` reads as today and publishes `cn.meter.read.v1` through the outbox.

Settings and keys are read per connection, so an edit applies on the meter's next dial-in. No cache in the first
slice.

### Key protection

ASP.NET Core Data Protection, purpose `Sergin.Connector.MeterKeys`, application name shared by both hosts. The key
ring is persisted in the database (`cn.data_protection_keys`) so `Hosts.All` encrypts and `Hosts.Connector`
decrypts with the same ring. A value converter on `Keys` protects on write and unprotects on read; raw SQL reads
never select key columns. Pages show "set" / "not set" only.

### Worker bootstrap

`Sergin.SharedKernel.Hosts.Worker` (new, in the SharedKernel submodule): `AddSerginWorker(modules)` registers an
`IUserContextFactory` that yields a fixed `ISystemUserContext` (the Connector identity), then `AddSerginCore`.
`EmptyTranslationStore` already covers a host without Settings. A worker host does **not** migrate: `Hosts.All`
applies migrations in Development, and the Connector host fails its start check with a clear message when the `cn`
schema is missing.

### Pages (Hosts.All)

Nav group "Connector" (own group, Order 110), permission-gated:
- **Connection settings**: list, detail, create, edit, delete; model defaults on the detail page.
- **Meter profiles**: list (status filter, search by name or title), detail (name, settings, key status, highest
  push counter, device link), edit name and settings, **Set keys** (a dialog with three write-only fields; any
  field left blank keeps the stored key).
- Generated views where they fit; the Set keys dialog is a custom component if the generated form cannot render a
  write-only field.

### Permissions

`permission.cn.settings.read`, `permission.cn.settings.manage`, `permission.cn.meters.read`,
`permission.cn.meters.update`, `permission.cn.meters.keys` (Set keys only).

### Tests

- Domain: status rules; title derived from name; counter only rises.
- Integration (Testcontainers): device created in `dm` opens a Pending profile; delete retires it; default and
  model-mapped settings; keys round-trip encrypted (column bytes are not the key); a settings record in use cannot
  be deleted; Set keys needs its own permission.
- Connector (loopback, with the simulator): a Ready profile is read; a Pending or unknown title is refused; a push
  replayed after a Connector restart is refused; `cn.meter.read.v1` is written.

## Build order

1. Worker bootstrap (SharedKernel PR) and the `cn` module skeleton with `ConnectionSettings`.
2. DeviceManagement's two events.
3. `MeterProfile`, its consumers, Set keys, Data Protection.
4. Listener moved into the module, reading profiles; counters persisted; `cn.meter.read.v1`.
5. Later: key import (manufacturer key file matched by logical device name; unmatched rows and profiles that
   already have keys reported, not applied).

### Existing devices and the simulator

- **Devices created before the events exist** get no profile from an event. The profiles list carries an
  "Open missing profiles" action (`permission.cn.meters.update`) that pages through DeviceManagement's device list
  through its Contracts query (MediatR, in process in `Hosts.All`) and opens a Pending profile for each device
  without one. Idempotent.
- **Development seeding for the simulator:** in Development, the Connector module seeds one default settings
  record and a Ready profile for each simulator meter (the simulator's generated name range, FID2 test keys) when
  `Sergin:Connector:DevSeed` is set, mirroring `IDevUserSeeder`. SQL seeding cannot encrypt the keys, so it is done
  in code. Seeded profiles link to a device only if one with that `DeviceId` text exists; otherwise to a fresh
  Guid, and the dev seed SQL can create the devices.
- The device model picker on the settings page reads DeviceManagement's models through its Contracts query; the
  Connector stores only the model id.
- A device whose model changes keeps its profile's settings: DeviceManagement publishes no update event in this
  design.

## Calls made by the designer (check these)

- Profile name lives in `cn`, not on DeviceManagement's `Device`; pre-filled from `DeviceId` when that is a valid
  FID2 name.
- Profiles are not scoped.
- The system title is the lookup key; it is derived from the name and stored for the index.
- Outgoing counters are not stored (read from the meter per association).
- Data Protection with the key ring in `cn`; no secret store yet.
- The worker host does not migrate.
- Own nav group "Connector".

## Left to the builder

Exact column types and index names; page layout within the generated views; how the identifier provider gets a
scoped `DbContext` per connection (a scope per connection is expected); log message wording.

## Changed during implementation

- The model-defaults table is `cn.connection_settings_model`, not `cn.device_model_settings`.
- `HighestPushCounter` is `uint?`: null means no push accepted yet, so a new meter's first push (counter 0) is accepted;
  it is reset to null when the encryption or authentication key changes.
- `ConnectionSettings` has no `IdentificationTimeout`; it is the listener option `IdentificationTimeoutSeconds`.
- One default is guaranteed by a deferrable exclusion constraint (`ex_connection_settings_one_default`, hand-written in
  the migration, pinned by a test) rather than a partial unique index, so the handler of `ConnectionSettingsMadeDefault`
  can clear the previous default in the same save.
- A deleted device leaves a tombstone (`cn.retired_device`), so a `dm.device.deleted.v1` that overtakes its
  `dm.device.created.v1` (delivery is unordered) opens no profile, and "Open missing profiles" skips it.
- Development seeding (`Sergin:Connector:DevSeed`) links every seeded profile to a fresh Guid; it does not look for a
  device with that `DeviceId` text, since the worker host never reads `dm`.
