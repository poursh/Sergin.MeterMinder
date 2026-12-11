# Device standards, device model profiles and the Device Management copy

Date: 2026-12-09. Module: Connector (`cn`), with new integration events from DeviceManagement (`dm`).

## Why

The Connector was built against one standard, FAHAM FID2, and its domain hard-codes it: `LogicalDeviceName` only accepts
the FID2 shape (three upper-case letters, device type ≤ 255, function type ≤ 15, eight-digit serial), `SystemTitle.From`
derives the title by FID2 §4.1, and `DeviceCreatedConsumer` pre-fills the name from the device id whenever it parses as
FID2. FID2 is a manufacturer standard that tells us what a device of that kind carries; it is not DLMS. A device of
another manufacturer must not be validated or named by FID2 rules by default.

Four more things came out of the same review:

- In the field, the devices of one model (and especially test devices) usually share their keys. Typing the same three keys
  into every device profile is the common case today; it should be a default on the model, overridable per device.
- The Connector should hold only the minimum it needs about devices, and that minimum comes from Device Management.
- The device profile list shows no device name, so a person cannot tell which device a row is.
- The aggregate is called "meter" while the rest of the platform says "device".

## Goals

- A **device standard** is a communication concern, chosen per DM device model, held in the Connector. It decides how a
  device's logical device name and system title are validated or derived. FID2 is one standard; nothing applies FID2 to a
  model that did not choose it.
- A **device model profile** in the Connector: one record per DM device model holding its standard, its default keys and
  its default connection profile.
- A **device profile** (today's meter profile) inherits its connection profile and each key from its model profile unless
  it sets its own.
- The Connector keeps a **slim copy** of the DM names it shows, kept current by DM integration events.
- The device profile list shows, searches and sorts by the device's id text and model name.
- "Meter" becomes "Device" throughout the Connector.

## Non-goals

- No standard beyond `Fid2` and `Generic` in this work.
- No user-defined standards (a regex or rule a person types). Standards are code.
- No change to how keys are protected (`MeterKeyProtector`, Data Protection, the known key-ring gap stays as documented).
- No "declared former names" mechanism for the rename (deferred separately); the rename is outright, see "Rename".
- No change to the listener's protocol work (push identification, HLS-GMAC login, the reads it takes).

## Anti-goals

- FID2 rules reaching a device whose model did not choose FID2: no FID2 validation, no FID2 pre-fill, no FID2 title.
- The Connector reading `dm` tables directly, or any cross-schema SQL.
- A model default key change that leaves an inheriting device's `HighestPushCounter` in place: the device's counter
  restarts with its keys, so a stale stored counter would refuse every push from it.
- A key ever reaching a response, a log or a page (the existing rule; inherited keys follow it too).

## Constraints

- Integration events are at-least-once and unordered (the outbox design). Every consumer is idempotent through the inbox and
  must tolerate an older event arriving after a newer one, and a removal arriving before its creation.
- One module's migration writes only its own schema.
- The Connector worker (`Hosts.Connector`) composes the Connector alone: anything the listener needs must be in `cn`.
- The existing build rules (warnings as errors, analyzers), the generated-view rules (one `IUpdateCommand` per root, the
  type and field-text guards) and the migration pins (`MigrationPinTests`, `catalog-keys.txt`, `task-names.txt`) apply.

## Approaches

**Standard mechanism.**

- **1a, chosen: a strategy type.** `IDeviceStandard` in `Connector.Domain`, implemented by `Fid2Standard` and
  `GenericStandard`, looked up in a static `DeviceStandards` registry by a stored code (`fid2`, `generic`). One class owns
  every rule of a standard. Adding a standard is one class and one registry line. It is pure domain code, so the aggregates,
  the validators and the listener call the same thing.
- 1b: an enum and `switch` statements in `DeviceProfile`, its validators and the listener. Less code today, but a third
  standard touches every branch. Rejected: the standards are the part expected to grow.

**Delivery.**

- **2a, chosen: three PRs in order** — (1) the rename, (2) the DM events and the `cn` copy, (3) standards, model profiles
  and inheritance. The rename goes first so no new code is written under the old names; the copy goes before the model
  profiles because their picker and list read it.
- 2b: one PR. Rejected: one large diff mixing a mechanical rename with design work, hard to review and to bisect.

**Where per-model settings live** (decided earlier in the conversation): one `DeviceModelProfile` per model holding the
standard, the default keys and the default connection profile, chosen over keeping the model list on the connection
profile and adding a second per-model record beside it, so a model's communication settings live in one place.

**How the Connector learns DM names** (decided earlier): a copy in `cn` kept current by DM events, chosen over reading
DM's Contracts queries at read time, which works only in `Hosts.All` and cannot search or sort across schemas.

## Design

### PR 1 — rename "Meter" to "Device"

Every "meter" in the Connector that names the aggregate or its surface becomes "device":

| Today | After |
|---|---|
| `MeterProfile`, `MeterProfiles/` folders, `MeterProfileId`, `IMeterProfileRepository`, the commands/queries/views | `DeviceProfile`, `DeviceProfiles/`, `DeviceProfileId`, `IDeviceProfileRepository`, … |
| table `cn.meter_profile` and its indexes | `cn.device_profile` (migration `RenameMeterProfileToDeviceProfile`, a rename, no data change) |
| `permission.cn.meters.read` / `.update` / `.keys` | `permission.cn.devices.read` / `.update` / `.keys` |
| text keys under the meter-profile category | the same keys under the device-profile category (`catalog-keys.txt` updated) |
| `cn.meter.read.v1`, `MeterReadIntegrationEvent`, `MeterReadDomainEvent`, `MeterReadValues` | `cn.device.read.v1`, `DeviceReadIntegrationEvent`, … (no consumer exists, so the wire name is free to change) |
| `IMeterDirectory`, `MeterEndpoint`, `EfMeterDirectory`, `OnlineMeters`, metric `connector.meters.online` | `IDeviceDirectory`, `DeviceEndpoint`, … , `connector.devices.online` |
| `MeterKey`, `MeterKeyProtector`, `MeterKeyConverter` | `DeviceKey`, … — **but the Data Protection purpose string `Sergin.Connector.MeterKeys` stays unchanged**, or every stored key becomes unreadable |
| routes `/cn/meter-profiles…` | `/cn/device-profiles…` |

Not renamed: protocol terms that mean the physical meter in DLMS/FID2 documentation where "meter" is the standard's own
word (comments quoting the spec), the `tools/Sergin.MeterMinder.DeviceSimulator` (already "device"), the product name
MeterMinder.

There is no real deployment, so stored grants (`ua`) and translations (`st`) under the old names are not migrated. The dev
seed scripts (`dev-seed.sql`, `dev-seed-users.sql`) and the role grants they write move to the new names; a dev database
re-runs the seed or is re-granted by hand. The Connector's `CLAUDE.md`, the root `CLAUDE.md` and the Connector host
README are updated in the same PR.

### PR 2 — Device Management events and the copy in `cn`

**DM publishes** (new translators in `DeviceManagement.Application`, events in its `.Application.Contracts`):

- `dm.device.updated.v1` — `DeviceId`, `DeviceIdText`, `DeviceModelId`. Raised by `Device.Update` (a new domain event).
- `dm.device-model.added.v1` / `.renamed.v1` / `.removed.v1` — `DeviceModelId`, `ManufacturerId`, `Name` (`ManufacturerName`
  on `added` and `renamed`). Raised by `Manufacturer.AddModel`, `RenameModel`, `RemoveModel`.
- `dm.manufacturer.updated.v1` — `ManufacturerId`, `Name`. Raised by `Manufacturer.Update`.
- `dm.manufacturer.deleted.v1` is not needed: a manufacturer delete cascades its models, and each cascaded model must raise
  `device-model.removed.v1` so the copy follows. (Builder: confirm the soft-delete cascade path can raise per-model events;
  if not, raise `dm.manufacturer.deleted.v1` and remove its models in the consumer.)

`dm.device.created.v1` already carries the id text and model id and is unchanged.

**The Connector keeps** two read-only copies, written only by consumers and never by a command:

- `cn.known_device` — `device_id` (DM id, PK), `device_id_text`, `device_model_id`, `source_occurred_at_utc`.
- `cn.known_device_model` — `device_model_id` (PK), `name`, `manufacturer_id`, `manufacturer_name`, `removed_at_utc`
  (tombstone), `source_occurred_at_utc`.

Rules:

- Each consumer derives from `InboxIntegrationEventHandler` (dedup by message id).
- **Last writer by source time wins**: a consumer applies an event only if its `OccurredOnUtc` is newer than the row's
  `source_occurred_at_utc`; an older event is acknowledged and dropped.
- A removed model keeps its row with `removed_at_utc` set; a later-arriving `added`/`renamed` for it is dropped. Model ids
  are Guid v7 and never reused.
- A deleted device: the existing `cn.retired_device` tombstone already covers it; `cn.known_device` drops the row (or marks
  it; builder's choice) and a later `updated` for a retired device is dropped.
- A manufacturer rename updates `manufacturer_name` on every live model row of that manufacturer.

**New DM query.** DM has no list of all device models, only each manufacturer's child list. PR 2 adds
`GetDeviceModelListQueryCommand`, a list over every live model across manufacturers (model id, name, manufacturer id and
name). It is a normal list slice: `ListFieldSet`, validator, configuration requiring `ManufacturerPermissions.Read`, and an
endpoint. `Manufacturer` is unscoped, so the query sees every model whatever the caller's scope.

**Sync reach.** DM's device list is scoped, so a sync run by a regional user copies and opens only the devices in that
user's reach. This is acceptable: the consumers keep the copy complete, and the sync is only a backfill. The sync's page
action says so in its confirm text. To backfill the whole fleet, an administrator runs it at Root.

**Backfill.** "Open missing" (`OpenMissingMeterProfilesCommand`) becomes **"Sync from Device Management"**: in `Hosts.All` it
pages DM's device list and the new model list through DM's Contracts queries (in process, as today), upserts both copies (never
overwriting a row whose source time is newer than the sync), then opens a Pending device profile for every live device
without one. Same permission as today (`permission.cn.devices.update`).

**Lists.** The device profile list joins `cn.known_device` and `cn.known_device_model` and adds columns *Device* (id text) and
*Model* (model and manufacturer name). Quick search covers device id text, logical device name and model name; sort by
device id text and model name. The detail page shows the device id text in its title and trail instead of the profile id.
A device not in the copy yet shows its DM id.

### PR 3 — standards, device model profiles, inheritance

**Device standards** (`Connector.Domain/DeviceStandards/`):

```csharp
public interface IDeviceStandard
{
    DeviceStandardCode Code { get; }                 // "fid2", "generic"
    TextDefinition Name { get; }                     // shown in the picker
    bool DerivesSystemTitle { get; }                 // FID2: true, Generic: false
    ErrorOr<LogicalDeviceName> ValidateName(string value);
    ErrorOr<SystemTitle> SystemTitleFor(LogicalDeviceName name, SystemTitle? entered);
    LogicalDeviceName? NameFromDeviceId(string deviceIdText);   // pre-fill; Generic returns null
}
```

The exact signatures are the builder's. What each standard decides:

| | `Generic` | `Fid2` |
|---|---|---|
| Logical device name | any value, 1–16 ASCII characters | the FID2 shape (today's `LogicalDeviceName.IsValid`) |
| System title | 8 bytes, entered by a person (hex) | derived from the name by §4.1 (today's `SystemTitle.From`); not entered |
| Pre-fill name from DM device id | never | when the device id text is a valid FID2 name no live profile holds |
| Ready needs | name, system title, the three effective keys | name, the three effective keys (title follows from the name) |

`LogicalDeviceName` and `SystemTitle` become plain value objects (length rules only, 1–16 characters and exactly 8 bytes);
the FID2 rules move into `Fid2Standard`. `DeviceStandards.Get(code)` resolves a code; an unknown stored code is a startup
or load error naming the code, not a silent `Generic`.

**`DeviceModelProfile`** (new aggregate, `Connector.Domain/DeviceModelProfiles/`, table `cn.device_model_profile`):

- `DeviceModelId` (DM model id, unique among live rows), `Standard` (code), `ConnectionProfileId?`, `EncryptionKey?`,
  `AuthenticationKey?`, `MasterKey?`.
- `Audited().SoftDeletable().Versioned()`, unscoped.
- **Opened automatically** by the `dm.device-model.added.v1` consumer with `Generic`, no keys and no connection profile, and
  by the sync for every live model without one. Retired (soft deleted) by `device-model.removed.v1`. A model therefore
  always has a profile once the copy knows it; the fallback below covers only the window before that.
- Commands: update (standard, connection profile), set default keys (a transition, write-only keys, like `SetMeterKeysCommand`),
  clear one default key.
- Pages: `/cn/device-model-profiles` list (model, manufacturer, standard, connection profile, which default keys are set)
  and detail, generated views. Nav entry under the Connector group.
- Permissions: `permission.cn.device-model-profiles.read`, `.update`, `.keys`.

**`cn.connection_profile_model` is dropped.** Migration `AddDeviceModelProfiles` creates the table, opens a profile for every
model id present in `cn.connection_profile_model` (standard `generic`, its connection profile copied), then drops
`cn.connection_profile_model`. `ConnectionProfile` loses `DeviceModelIds`, `AddModelDefault`, `RemoveModelDefault`,
`ClearModelDefaults` and the value-list editing on its page; deleting a connection profile is refused while a live device
*or model* profile uses it. Any model not in that table gets its profile from the sync or the `added` consumer.

Note: the existing data has FID2-named simulator devices. The dev seed (`ConnectorDevSeeder`) and `dev-seed.sql` must open the
simulator's two Iran Transfo models' profiles with standard `fid2` and the FID2 test keys as model defaults, and the
seeded device profiles then carry no keys of their own.

**`DeviceProfile` changes:**

- **New `DeviceModelId` column** on `cn.device_profile`, set when the profile opens (from `dm.device.created.v1`, or from
  the sync). It is the device profile's own link to its model profile, so the listener does not depend on the copy.
  The `dm.device.updated.v1` consumer updates `cn.known_device` **and**, when the model changed, re-points the device
  profile's `DeviceModelId` in the same save. A model move follows the counter rule below. The device's name and title are
  then judged against the new model's standard, the same way as a standard change.
- **Counter rule, in one place:** `HighestPushCounter` is set to null whenever a device's **effective** encryption or
  authentication key changes. That happens in four cases: its own key set to a different value, its own key cleared (it
  falls back to the inherited one), its model default changed while it inherits, and a move to a model with different
  defaults while it inherits.
- `ConnectionProfileId` becomes nullable: null = the model profile's, else the global default.
- Each key nullable as today, now meaning "inherit"; `SetKeys` sets an override, and a new "clear key" returns one to
  inheriting.
- `SystemTitle` is stored for every profile (the lookup key). Under a deriving standard it is computed from the name; under
  `Generic` it is entered.
- **`Status` and `PendingReason` become stored columns**, computed in C# only, so the standard's rules live in one class
  and are never repeated in SQL. A `DeviceProfileReadiness` domain service takes the device profile, its model profile and
  the standard, and returns Ready, or Pending with a reason (no name, name invalid for the standard, no system title, a
  key missing). It runs in every save that changes a device profile. It also runs for every device profile of a model in
  the save that changes that model profile: its standard, its connection profile or a default key. That is the same
  fan-out as the counter reset, so one mechanism does both. The list's status column and filter read the stored column,
  and the listener only accepts a stored Ready.
- **Effective values**: connection profile = own ?? model's ?? the default connection profile; each key = own ?? model's.
- `DeviceCreatedConsumer` opens the profile with no own connection profile and no own keys, and pre-fills the name only
  through the model's standard (`NameFromDeviceId`). It no longer needs a connection profile to exist, so it no longer throws
  and retries when no default exists; the profile simply stays Pending.

**Standard changes on a model.** A device profile's name and title were valid under the old standard, and may not be valid
under the new one. Names are never rewritten. In the same save, the fan-out re-runs readiness for every device profile of the
model. A profile whose name fails the new standard becomes Pending, and its page shows the reason ("name is not valid for
FID2"). When the new standard derives the title and the name is valid, the fan-out also recomputes the stored title. A title
already held by another live profile leaves this one Pending with that reason.

**Default key change on a model.** When a model profile's encryption or authentication default changes (differs from the
stored one), the fan-out sets `HighestPushCounter` to null on every live device profile of that model that **inherits** that
key. This happens in the same transaction as the model profile's save, which mirrors today's `SetKeys` rule. A device with its
own key keeps its counter. The mechanism is the builder's (a domain event handled in the same save, or a set-based UPDATE
inside the save's transaction), but it must be atomic with the model save.

**Existing rows.** Migration `AddDeviceModelProfiles` adds `device_model_id` (nullable at first), `status` and
`pending_reason`. It leaves each existing profile's connection profile and keys as they are, as the device's own overrides.
There is no real deployment, so no attempt is made to work out which values were really "the model's". The new columns are
filled by the next sync, which sets `device_model_id` from the copy and re-runs readiness. Dev databases re-run the seed
instead. `device_model_id` stays nullable as shipped: a profile opened before the copy knows its device (the dev seed's
fallback, a legacy row before Sync) has no model, and readiness then judges it under Generic with no defaults.

**Listener.** `IDeviceDirectory.FindReadyAsync(systemTitle)` resolves the device profile by stored title, then its model
profile, and builds `DeviceEndpoint` from the effective connection profile and keys. Ready is checked the same way the query
checks it. Unreadable keys (own or inherited) still refuse that device alone with `connector.keys.unreadable`.

**Detail page.** Each key shows "own", "from model" or "not set"; the connection profile shows its name and whether it is
own or from the model. Set keys / Clear key act on the device's own keys only.

## Tests (new or changed)

- Standards: each rule of `Fid2Standard` and `GenericStandard` (no database). Pin that `Generic` accepts a non-FID2 name and
  never pre-fills.
- Copy: each DM event updates the copy; an older event after a newer one is dropped; removal before addition leaves the
  tombstone; manufacturer rename fans out; sync never overwrites a newer row.
- Model profiles: opened by the `added` consumer and by sync; retired by `removed`; the migration moves
  `cn.connection_profile_model` rows.
- Inheritance: effective key and connection profile; Ready with inherited keys; a default key change resets only inheriting
  devices' counters, atomically.
- Standard change: a profile valid under `Generic` and invalid under `Fid2` becomes Pending with a reason.
- Listener (loopback project): a device with inherited keys is identified and read.
- Lists: device id text and model name shown, searched, sorted.
- Rename: `MigrationPinTests`, `catalog-keys.txt`, the permission catalogue, the pseudo-locale sweep routes.

## Left to the builder

- Exact `IDeviceStandard` signatures and where readiness logic sits, within the rules above.
- How the default-key counter reset is made atomic.
- Whether `cn.known_device` deletes or marks a retired device's row.
- Names of new commands, texts and folders, following the module's conventions.
- The DM soft-delete cascade question in PR 2.

## Calls made during design (not asked of the user)

- Standards are code (`Fid2`, `Generic`), not user-defined; `Generic` is the fallback and applies no FID2 rule.
- A device model profile is opened automatically per DM model with `Generic`; nothing is opened by hand.
- Inherited values are null-means-inherit on `DeviceProfile`.
- Model default keys need their own permission, `permission.cn.device-model-profiles.keys`.
- The copy is last-writer-by-source-time with tombstones; "Open missing" becomes "Sync from Device Management".
- A standard change on a model never rewrites a device's name. Readiness is re-run for the model's devices: invalid ones show
  Pending with a reason, and derived titles are recomputed.
- Status and pending reason are stored and computed in C# only. No standard rule is ever written in SQL.
- The device profile stores its own `DeviceModelId`. A model move re-points it and follows the counter rule.
- The counter resets on any change of the effective encryption or authentication key, whatever the cause.
- Existing profiles keep their connection profile and keys as own overrides. The sync fills the new columns.
- PR 2 adds a DM "all device models" list query. The sync's device reach is the caller's scope.
- The Data Protection purpose string keeps the name "MeterKeys" through the rename.
