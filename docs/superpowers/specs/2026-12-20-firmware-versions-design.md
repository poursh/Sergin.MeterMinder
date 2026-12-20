# Firmware versions — design

Date: 2026-12-20. Modules: DeviceManagement (`dm`), Connector (`cn`). Hosts: `Hosts.All`, `Hosts.Connector`, the
device simulator.
Builds on the Connector panels design (`2026-12-17-connector-panels-on-dm-pages-design.md`, step 1) and the Connector
module design (`2026-12-03-connector-module-design.md`).

This is step 2 of 3. Step 3 (firmware object lists: the COSEM objects a firmware version offers) gets its own design.
What is already decided for it is under "Decided for later".

Interactive mockup (flow diagram, device model page, device page, device list):
https://claude.ai/artifact/N3B689eTPStp7TizoZtXB8

## Intent

A device model ships with several firmware versions over its life. Two meters of one model on different firmware can
need different connection settings. Today the Connector knows one set of settings per model, and nobody knows which
firmware a meter runs.

The operator wants to:

1. Record a model's firmware versions next to the model in DeviceManagement: a version and a release date.
2. Give a firmware version its own connection profile when it needs one.
3. Say which firmware a device is expected to run.
4. See what the meter actually reports, and be warned when the two differ.
5. Find every device whose firmware differs, from the device list.

The goal of step 1 still holds: the operator edits everything for a device or a model on its DeviceManagement page.

## Decisions made with the user

1. **Firmware settings layer on top of the model.** A firmware version stores only what it changes. The device's
   effective connection profile resolves: the device's own, else its expected firmware's, else the model's, else the
   default connection profile.
2. **The expected firmware decides the settings.** The reported firmware is compared with it and never changes which
   settings apply.
3. **A firmware version overrides only the connection profile.** Keys and the device standard stay on the model and
   the device.
4. **The reported firmware is read on every accepted connection**, plus a **Read now** action on the device's
   Connection panel.
5. **A mismatch shows on the device page and in lists**, with a mismatch filter.
6. **DeviceManagement owns the firmware facts; the Connector owns the connection side** (approach A below).
7. **A model with no firmware versions is not a mismatch.** Its devices show `NoVersionsDefined`.
8. **The active firmware identifier is read at `1-0:0.2.0.255`.**

## Approaches considered

- **A. DM owns the firmware facts, the Connector owns the connection side. (Chosen.)** DM holds the model's versions
  and the device's expected version. The Connector copies both through its existing copy of DM's names, holds the
  per-version connection profile and the reported version, and sends the reported version back to DM as an event. DM
  keeps a copy of the reported version, so its device list filters natively. Firmware versions are model facts, so
  they live with the model; the connection side stays in the Connector. Cost: events in both directions, and DM's copy
  of the reported version lags by the outbox delay.
- **B. The Connector owns everything firmware.** One owner, no copies, panels as in step 1. Rejected: firmware versions
  vanish from DM's own pages, and the DM device list cannot filter mismatches without a second SharedKernel extension
  (columns and filters contributed across modules).
- **C. DM owns everything firmware, including the per-version connection profile.** Simplest lists. Rejected: DM would
  reference Connector connection profiles, which breaks the step 1 boundary (DM references no Connector type, text or
  permission).

## Goals

1. The DM device model page shows a **Firmware versions** panel: each version with its release date and note, and how
   many live devices expect it. The operator adds, edits and removes versions there.
2. The DM device page gets an **Expected firmware** field, chosen from its model's versions, and shows the **reported
   firmware**, its read time and a state (below).
3. The DM device list gets a **Firmware** column (the state) and a **Firmware mismatch** filter.
4. The model's **Connection** panel (step 1) gets a row per firmware version: its connection profile, or "From model".
   The operator sets and clears it there.
5. The device's **Connection** panel shows where the effective connection profile comes from, now including
   "From firmware {version}", shows the reported firmware, and offers **Read now**.
6. The listener reads the meter's firmware on every accepted connection. A change is published to DM.
7. The simulator answers the firmware read, with a configurable version.

## Non-goals

- Firmware upgrades (image transfer, activation). The HES records versions; it does not install them.
- The firmware's COSEM object list. That is step 3.
- Per-firmware keys or device standard (decision 3).
- Notifications on a mismatch. The list filter is the way to find them (decision 5).
- Changing which settings apply based on the reported version (decision 2).

## Anti-goals

- A meter's report silently changing how the HES talks to it.
- DM code referencing a Connector type, text or permission.
- An operator edit of a device failing with 412 because a meter connected meanwhile.
- A first-contact read that stops recording clock, serial and energy because a meter does not answer the firmware read.

## Terms

- **Firmware version**: a row on a device model. **Version text** (required, at most 100 characters, unique within the
  model among live versions), **release date** (a date, optional), **note** (optional, at most 500 characters).
- **Expected firmware**: the firmware version an operator says a device runs. Optional.
- **Reported firmware**: the text the meter answered for its active firmware identifier, and when it was read.
- **Firmware state** of a device, decided in this order:
  1. `NotReported`: nothing reported yet.
  2. `NoVersionsDefined`: reported, and the device's model has no live firmware version. **Not a mismatch** (user's
     decision): right after rollout no model has versions, and the fleet must not light up.
  3. `Matches`: a version is expected and the reported text equals its text.
  4. `Unknown`: the reported text matches no live version of the device's model (which has at least one).
  5. `Differs`: a version is expected and the reported text is another live version of the model.
  6. `NotExpected`: the reported text matches a live version of the model, and no version is expected.
- **Mismatch** means `Differs` or `Unknown`. That is what the filter selects and what shows a warning.
- **Normalizing**: the Connector stores the reported text with leading and trailing white space and trailing NUL bytes
  removed. DM trims a version text when it is saved. Matching is then plain equality, ordinal and case-sensitive.
- **One definition of the state** (my call, from the builder check): the list is server-paged, so the filter runs in
  SQL. The state is one SQL expression over the report copy, the device's expected version and the model's live
  versions, written once in DM's query repository and used by the detail, the list and the filter. Nothing about the
  state is stored, so editing, adding or removing a version, or changing the expected firmware, needs no recompute:
  the next read sees it. A version re-added with a reported text matches again by itself.

## DeviceManagement

### Firmware versions

- `FirmwareVersion` is an entity inside the `Manufacturer` aggregate, owned by a `DeviceModel`
  (`Domain/Manufacturers/DeviceModels/`). Written only through `Manufacturer` (`AddFirmware`, `UpdateFirmware`,
  `RemoveFirmware`), which holds the uniqueness rule, like `AddModel`. Guaranteed by a partial unique index on
  `(device_model_id, version)` among live rows.
- It inherits the manufacturer's features: audited, soft-deleted, versioned. Commands use
  `ManufacturerPermissions.Update` and the manufacturer's version, like model commands.
- **Remove is refused while a live device in any scope expects the version** (soft delete fires no foreign key; same
  reason as `RemoveDeviceModelCommandValidator`). Removing a model removes its versions; the existing refusal of a model
  with live devices still guards it.
- Events: `dm.firmware-version.added.v1`, `.updated.v1`, `.removed.v1`, each carrying firmware id, model id, version
  text and the source time. Removing a manufacturer or a model raises a removal per version, as it does per model.
- **Page**: generated views do not nest a child inside a child, so DM adds its own **Firmware versions** panel to its
  own model page through the step 1 extension point (`DeviceManagementPanelKeys.DeviceModel`). Add, edit and remove
  open dialogs. The panel lists versions newest release date first, then by version text. Each row shows how many live
  devices (every scope) expect it, as the Remove rule counts them.

### Expected firmware on the device

- `Device` gains `ExpectedFirmwareId` (nullable). **Set by its own command** `SetDeviceExpectedFirmwareCommand`, from a
  DM **Firmware** panel on the device page (decided while planning: the generated device form cannot offer a picker
  whose choices depend on the chosen model). The validator refuses a firmware that is not a live version of the
  device's model.
- **Changing the device's model clears the expected firmware** unless the same command sets one of the new model's
  versions.
- `DeviceCreated` and `DeviceUpdated` domain and integration events carry `ExpectedFirmwareId`. The integration events
  change in a backward-compatible way (an added nullable field) or get a `.v2`; builder's call, checked against how
  the Connector consumes them.
- `DeviceQueryResponse` is on the gRPC wire. Adding the field means changing `devices.proto`, `DeviceGrpcService`,
  `GetDeviceByIdGrpcInvoker` and `DeviceGrpcRoundTripTests` (module CLAUDE.md).
- `DeviceQueryResponse` carries the expected firmware for the detail and gRPC. Create and Update keep their shapes.
- No backfill: existing devices start with no expected firmware. (My call.)

### Reported firmware copy

- A plain table `dm.device_firmware_report`, not part of the `Device` aggregate: DM device id, reported text, read time,
  source time. **Not on `Device`**: a meter report would otherwise bump the device's row version and audit, and an
  operator's edit would 412 because a meter connected.
- Written by a consumer of the Connector's `cn.device.firmware-reported.v1` (below). Newest source time wins, the same
  rule as the Connector's copy of DM's names.
- A deleted device's report row goes with it (or is ignored by every read; builder's call).
- The device detail, the device list and the overview read it with a `LEFT JOIN`.
- The table is not scoped itself. Every read joins it to `dm.device` and applies the device's scope
  (`ScopeColumns.ReachSql`) and `deleted_at_utc IS NULL`. (My call.)

### Device page and list

- Detail: **Expected firmware** (version text and release date, or "Not set"), **Reported firmware** (text and read
  time, or "Not reported"), **Firmware state** as a chip, with a warning style for a mismatch.
- List: a **Firmware** column showing the state, and a **Firmware mismatch** filter (`Differs` or `Unknown`). The filter
  respects scope like the rest of the list. `NoVersionsDefined` shows as a neutral chip, never in the filter.
- Texts are `TextDefinition`s under `device-management.*`.

## Connector

### Copies of DM's firmware facts

- `cn.firmware_version` joins the copy tables (`Domain/Devices/`): firmware id, model id, version text, `removed_at_utc`,
  `source_occurred_at_utc`. Filled by the three firmware events, newest source time wins, removals kept as tombstones;
  same rules as `cn.device_model`.
- `DeviceProfile` gains `ExpectedFirmwareId` (nullable), copied from the device events the same way `DeviceModelId` is
  today. Sync copies firmware versions with the models and expected firmware with the devices.
- **Out of order** (my call): events arrive unordered on separate paths. A device whose expected firmware has no copy
  yet resolves as if no firmware were expected (it falls through to the model), and its panel shows "Expected firmware
  not copied yet". An override whose firmware copy is a tombstone is ignored and dropped.
- No backfill of overrides: every model starts with none.

### Connection profile per firmware

- The model profile gains firmware overrides: `(firmware id, connection profile id)` pairs, at most one per firmware.
  Stored as a child table of `cn.device_model_profile`. A change raises `DeviceModelProfileChanged`, so the existing
  fan-out handles devices.
- **Effective connection profile**: own, else the override for the device's expected firmware, else the model's, else
  the default. One C# rule (`EffectiveConnectionProfileId`) used by the listener, the lists and the panels. The source
  shown is Own, From firmware {version}, From model, Default.
- The firmware's removal (event) drops its override.
- **Connection profile delete** is refused while an override uses it, as for device and model profiles. The default's
  "inherited" check counts devices whose firmware override exists as not inheriting the default.
- Commands: set and clear a firmware's connection profile on a model profile. Permission and version as the existing
  model profile update. Each has a validator.

### Reading the firmware

- **Which object**: the active firmware identifier, class 1 (Data), attribute 2, OBIS **`1-0:0.2.0.255`** (user's
  decision) for both FID2 and Generic. Each `IDeviceStandard` names its OBIS code (`FirmwareObis`), so a later standard
  can differ. The simulator answers the same code.
- **On every accepted connection**: `FirstContactReader` reads it in a **separate request after** the existing reads, so
  a meter that refuses it still records clock, serial and energy. A refusal is logged at its own step
  (`read-firmware`) and changes nothing stored.
- The read text is decoded as ASCII (octet string or visible string), trimmed as in the matching rule.
- **Stored on the device profile**: `ReportedFirmware` and `ReportedFirmwareAtUtc`. Saved with the read. The read time
  updates on every read.
- **Published only when the text changes** (or on the first report): `cn.device.firmware-reported.v1` with DM device
  id, text and read time. An unchanged text publishes nothing, so a meter that connects every few minutes does not
  flood the outbox.
- **Read now**: a Connection panel action, shown with `devices.cosem` (the right that sends requests to a meter). It
  sends the firmware GET as a COSEM request task, reusing the COSEM request path (`Hosts.All` runs the task,
  `Hosts.Connector` sends it on the meter's open socket). A meter that is not connected fails the run with the existing
  "not connected" outcome; the panel says so. A successful answer is stored and published as above.
  - **Who stores it** (my call): the COSEM task in `Hosts.All` already waits for the request's final row
    (`result_xml`). A dedicated Read firmware task command in the Connector sends the GET through that path and, on
    success, parses the answer and records it through the same method the listener uses. The read time updates even when
    the text is unchanged.

### Event delivery from the Connector to DeviceManagement

The Connector CLAUDE.md warns: both hosts run the `cn` outbox relay, and a relay with no handler marks rows processed.
`Hosts.Connector` has no DM consumer, so it would swallow `cn.device.firmware-reported.v1`.

- **`Hosts.Connector` stops relaying the `cn` outbox.** It still writes outbox rows in the same save as the read.
  `Hosts.All` relays them and its DM consumer handles them. Both hosts share the database, so nothing else changes.
- Consequence: the reported version reaches DM only while `Hosts.All` runs. That matches how readings already wait in
  the outbox.
- The DM consumer derives from `InboxIntegrationEventHandler`, so a redelivery changes nothing.
- `Hosts.Connector` relays **no** outbox at all after this change, so the existing `cn.device.read.v1` also flows only
  through `Hosts.All` (nothing consumes it yet). The Connector CLAUDE.md warning about the double relay is rewritten,
  and the docker-compose flow and Connector tests are checked for a dependency on the worker's relay. (My call.)

### Panels

- **Model Connection panel**: a **Firmware** section, one row per live version of the model: version text, its
  connection profile or "From model", and Set / Clear actions with the model profile's update right.
- **Device Connection panel**: the effective connection profile's source includes "From firmware {version}". A
  **Firmware** line: expected (from the copy), reported text and read time, and **Read now**. The panel does not compute
  the state; DM's page shows it. (The panel may show the expected and reported texts side by side.)

## Simulator

- Answers the firmware GET with a version from its configuration (default `1.0.0`), per meter or for all.
- A setting makes a share of meters report a different version, so a mismatch can be shown in development.
- The dev seed adds versions `1.0.0` and `1.1.0` to each seeded model and expects `1.0.0` on seeded devices.

## Tests the builder must cover

1. **Precedence**: a device with no own connection profile, on a model whose expected firmware has an override, uses
   the override; with no expected firmware it uses the model's; an own profile beats both.
2. **The meter does not decide**: a meter reporting another version keeps the expected firmware's connection profile.
3. **A refused firmware read** still records clock, serial and energy, and stores nothing about firmware.
4. **Only a change publishes**: two reads of the same text publish one event; a changed text publishes again.
5. **No 412 from a meter**: an operator saving a device after its meter reported firmware succeeds.
6. **State**: each of `NotReported`, `NoVersionsDefined`, `Matches`, `Unknown`, `Differs`, `NotExpected`, including
   trailing NUL and spaces; `NoVersionsDefined` is not in the mismatch filter.
7. **Filter**: the mismatch filter returns `Differs` and `Unknown` only, in the current scope only.
8. **Remove refused** while a device in another scope expects the version.
9. **Model change** clears the expected firmware.
10. **Delivery**: `Hosts.Connector` does not mark `cn` outbox rows processed.

## Decided for later (step 3)

- Step 3 attaches a COSEM object list to a firmware version, keyed by the Connector's copy of the firmware id.
- The expected firmware, not the reported one, picks the object list, for the same reason as decision 2.

## Open questions

None. Answered by the user: a model with no versions is not a mismatch (`NoVersionsDefined`); the firmware OBIS code
is `1-0:0.2.0.255`.

## Left to the builder

- Table, column and index names; migration split; the exact dialogs' layouts.
- Whether the device integration events gain a field or a `.v2`.
- Whether DM's report row is deleted with the device or only hidden.
