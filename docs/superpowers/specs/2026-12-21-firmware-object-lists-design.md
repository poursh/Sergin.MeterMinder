# Firmware object lists — design

Date: 2026-12-21. Module: Connector (`cn`). Hosts: `Hosts.All`, `Hosts.Connector`, the device simulator.
DeviceManagement (`dm`) does not change.
Builds on the firmware versions design (`2026-12-20-firmware-versions-design.md`, step 2), the Connector panels
design (`2026-12-17-connector-panels-on-dm-pages-design.md`, step 1) and the Connector module design
(`2026-12-03-connector-module-design.md`).

This is step 3 of 3.

## Intent

A firmware build decides which COSEM objects a meter offers. Today the Connector knows a meter's objects only after an
operator presses Discover on that meter, and nothing says what a meter on a given firmware *should* offer.

The operator wants to:

1. Keep, per firmware version, the list of COSEM objects that firmware offers: the reference.
2. Fill that list from a meter that is known to run that firmware, or by hand.
3. Be warned when a meter's discovered objects differ from its firmware's reference, and find every such meter from a
   list. A bad build, a wrong expected firmware, or a meter that silently changed shows up without anyone opening it.

The COSEM page also starts from the firmware's list for a meter that has not been discovered yet.

## Decisions made with the user

1. **Purpose: flag meters whose Discover result differs from their firmware's list.** The list is a reference to check
   against, not only a starting tree.
2. **"Differs" compares the set of objects plus their version.** An object is its (class id, OBIS code). A missing
   object, an extra object, or the same object with another version is a difference. Access modes are ignored: they
   depend on the client association that read the list.
3. **The state is computed when read, never stored** (as step 2's firmware state).
4. **Flagged meters are found on the Connector's Device profiles list** (`/cn/device-profiles`), with an object list
   column and a "differs" filter. Not on DeviceManagement's device list: no new events, no stored copy.
5. **Two ways to fill a list: promote a device's Discover result, and edit by hand.** Importing a manufacturer file is
   deferred: no real files exist yet, and a parser for a guessed format would be wrong.
6. **Promote is allowed only when the device's firmware matches**: its reported firmware is its expected firmware. A
   Discover result from a meter on another build would poison the reference.
7. **Promote replaces the firmware's whole list**, after a confirm that says what is replaced by what.
8. **The firmware's list is edited on its own page**, `/cn/firmware-versions/{id}/objects`, reached from the model
   page's Firmware connections table.
9. **Discover runs automatically when the reported firmware changes, plus a one-time catch-up** for meters already in
   the field. One rule covers both (see "Automatic Discover").
10. **Storage: own tables, the flag computed by SQL when read** (approach A below).

## Approaches considered

- **A. Own tables, flag computed when read. (Chosen.)** `cn.firmware_object_list` (one header per firmware) and
  `cn.firmware_cosem_object` (its rows). The flag is a set comparison in the device profile query, as step 2's
  `FirmwareStateSql`. Always current: one list edit re-flags every device at once. Cost: a per-row set comparison in the
  device profile list; fine to tens of thousands of meters with the indexes below.
- **B. Reuse `cn.cosem_object` with an owner column (device profile or firmware).** Rejected: the access columns sit
  empty for firmware rows, the foreign keys need a two-owner check, and every existing reader of that table needs an
  owner filter; one missed filter leaks firmware rows into a device's COSEM page.
- **C. Own tables plus a stored per-device result.** Fastest filter. Rejected: one list edit rewrites a row per device
  on that firmware, and a missed recompute leaves a stale flag. It can come later if the list filter gets slow.

## Goals

- A firmware version has at most one object list. A list may be empty.
- Promote and hand edit, with audit (who, when) and the list's source shown.
- Object list state per device: `NoFirmwareList`, `NotDiscovered`, `Matches`, `Differs`.
- The state shows in the device's COSEM view (with a Differences view), in the device page's Connector panel, and as
  a column and a filter on `/cn/device-profiles`.
- Automatic Discover on a new reported firmware, and once for every meter already reporting one.
- The COSEM page tree: the device's own list, else its expected firmware's list, else the standard's list.

## Non-goals

- Importing a manufacturer file (deferred; see Decision 5).
- Comparing access modes.
- Anything in DeviceManagement: no field, event, list column or text there.
- Scheduling Discover across a fleet (the task engine still refuses to schedule `ReadCosemObjectListCommand`).
- Refusing requests for objects that are not in the firmware's list. The list warns; it never blocks.
- Copying a list from one firmware to another.

## Anti-goals

- A flag that lies. A device must never show `Matches` from a stale comparison: no stored result.
- A reference built from the wrong firmware. Promote from a meter on another build is refused, not warned.
- Fleet traffic spikes. Automatic Discover runs at most once per meter per firmware, retried with a limit (below),
  never on every connection.
- A device's own COSEM page showing firmware rows as if the meter listed them. The caption always says which list is
  drawn.

## Terms

- **Firmware list**: the object list of one firmware version, `cn.firmware_object_list` plus its rows.
- **Device list** (in this document): the objects a meter listed when last discovered, today's `cn.cosem_object` rows
  of its device profile. Not the Device profiles *page*.
- **Object**: (class id, OBIS code). **Row**: object plus version.
- **Firmware matches**: the device's reported firmware equals the `Version` of its expected firmware's live Connector
  copy, after the same trim the Connector already applies (`DeviceProfile.TrimFirmware`). The same rule as DM's
  `Matches`.

## Connector

### Storage

`cn.firmware_object_list`, an aggregate `FirmwareObjectList`:

- Key: the firmware version id (`FirmwareVersionReference`, the Connector copy's id). One list per firmware.
- `Source`: `Promoted` or `Manual`. `Promoted` also stores the device profile id and the device's DM id text it came from,
  and the Discover read time of that device's list.
- Audited and versioned (row version), using the existing aggregate features, with their migration in the same PR.
- Not scoped: firmware versions are model catalog data, like device model profiles.
- Not soft deletable. A firmware copy that becomes a tombstone (`RemovedAtUtc`) hides its list: every reader treats a
  list whose firmware copy is removed as absent. The rows stay.

`cn.firmware_cosem_object`, child rows of the list: `class_id`, `obis` (same text form as `cn.cosem_object`), `version`.
Primary key (firmware version id, class id, OBIS): an object appears once.

Index for the comparison: the primary key above serves lookups by (firmware, class, OBIS).

### Which firmware a device's Discover ran under

The comparison and the automatic Discover both need to know under which reported firmware a device list was read.
Add, per device profile, a record of the last successful `object_list` read: when (today's `read_at_utc`), how many
objects, and the device's `ReportedFirmware` at that moment (null if none reported yet). It is written in the same
transaction that replaces the device's `cn.cosem_object` rows (`CosemRequestQueue.CompleteAsync` and the automatic
path). It also separates "discovered, meter listed nothing" from "never discovered", which today's rows cannot.

- **Which firmware is stamped** (designer's call): the device's `ReportedFirmware` only when it was read on the current
  connection (`ReportedFirmwareAtUtc` at or after the connection's start). Otherwise null. A request runs only on a
  connected meter, and every accepted connection reads the firmware first, so the stamp is current; when that read
  failed, null keeps a stale text from passing Promote's check.
- **Backfill** (designer's call): the migration adds a read record for every device profile that already has
  `cn.cosem_object` rows: the rows' `read_at_utc`, their count, and a null firmware. Those meters then compare at once
  (`Matches` or `Differs`), and the automatic Discover refreshes them at their next connection.
- **A failed automatic read** (designer's call) is stored beside the read record: the firmware text it ran under and
  when. A failure never touches the rows or the last successful read.

### Object list state

Computed in SQL in the device profile query (as step 2's `FirmwareStateSql`), in this order:

| State | When |
|---|---|
| `NoFirmwareList` | No expected firmware, or its copy is missing or removed, or it has no firmware list. |
| `NotDiscovered` | The device has no successful `object_list` read. |
| `Matches` | The device's rows and the firmware list's rows are equal as sets of (class, OBIS, version). |
| `Differs` | Otherwise. |

Only `Differs` is flagged. The comparison always uses the **expected** firmware's list (step 2, Decision 2), even when the
device list was read under another firmware. Such a device shows `Differs` here and a firmware mismatch in step 2's flag,
which is true on both counts.

The same rule in C# serves the Differences view, so the view and the column can never disagree on one device: one
SQL and one C# implementation, each with the same test cases (see "Tests").

### Differences view

On the device's COSEM page, beside the object list panel. Three groups, each sorted by class then OBIS:

- **Missing**: in the firmware list, not on the meter.
- **Extra**: on the meter, not in the firmware list.
- **Other version**: on both, versions differ; shows both versions.

Shown only when the state is `Matches` or `Differs`. For the other states it says why there is nothing to compare.

### Promote

`PromoteCosemObjectListCommand(DeviceProfileId)`, button "Use as firmware {version} list" next to Discover.

- Refused unless the firmware matches (see Terms) and the device has a successful `object_list` read made under its
  current reported firmware. The disabled button and the refusal say why: "Meter reports 1.2.0, expects 1.1.0", "No
  expected firmware", "Discover first", "Discovered under 1.0.0; Discover again".
- Replaces the firmware's whole list with the device's rows (class, OBIS, version), creating the list if none exists.
  Sets `Source = Promoted` with the device and read time.
- Confirm first: "Replaces 42 objects of firmware 1.1.0 with 45 from {device} (Discovered {time})". When no list exists:
  "Creates the firmware 1.1.0 list with 45 objects from {device}".
- Expected version: the list's row version as the page read it, so two promotes at once cannot silently overwrite.

### Hand edit

The page `/cn/firmware-versions/{id}/objects`:

- Header: model, firmware version, source ("Promoted from {device}, discovered {time}" or "Edited by hand"), last
  change (audit).
- "{N} devices expect this firmware, {M} differ", each a link to `/cn/device-profiles` filtered by that firmware and,
  for M, by `Differs`. Counts cover the same rows that list shows: device profiles are
  unscoped and `cn` stores no device scope, so neither is limited by scope (corrected when planning).
- Table: class (id and name from `CosemInterfaceClasses`), OBIS, version. Sorted by class then OBIS.
- Actions: Add object (class id, OBIS, version), Remove, Change version, Clear list (empties it; the list still
  exists), Delete list (the firmware then has none: `NoFirmwareList`). Create list when none exists (empty).
- Each action is a command with a validator, the list's expected row version, and the permission below. Any edit sets
  `Source = Manual`.
- Validation: class id 0 to 65535, OBIS in `a-b:c.d.e.f` form with each part 0 to 255, version 0 to 255, no duplicate
  object.

The model page's Firmware connections table (`DeviceModelConnectionPanel`) gains an **Object list** column: "{n}
objects · {source}" with Open, or "—" with Create.

### Permissions

- New: `permission.cn.firmware-object-lists.update`, "Edit firmware object lists". Needed for promote and every hand
  edit.
- Reading the page and the column: `permission.cn.device-model-profiles.read`.
- Promote also needs `permission.cn.devices.read` on the device (scope checked server side, as other device commands).

### Automatic Discover

In `FirstContactReader`, after the `read-firmware` step, as its own step `discover-objects`, in an association of its own and
under the same meter lock:

- **Run when** the device has a reported firmware, and its last successful `object_list` read was not made under that
  reported firmware (none, or under another text). This one rule covers a firmware change, meters already in the field
  (their reads, if any, have no firmware recorded) and new meters.
- **Do not run when** no firmware was reported (the firmware read failed or the meter lacks the object): without a
  firmware there is nothing to compare against.
- Reads `15/0-0:40.0.0.255/2` and stores the result through the same parser (`CosemObjectListParser`) and the same
  replace as `CosemRequestQueue.CompleteAsync`, including the new read record. One shared store method, not a copy.
- The answer is large and comes in blocks. `FirstContactReader` sends single Gets today; the operator path joins blocks
  in `CosemRequestSender` (`GetResponseBlocks.ToNormal`). The automatic read must join blocks the same way, through a
  shared helper, not a second implementation. Check this first when planning.
- **Retry limit**: a failed automatic read is recorded (firmware text and time). It is not retried for the same firmware
  until 24 hours have passed. A meter whose `object_list` read always fails costs one read a day, not one per
  connection.
- A failure is logged at the `discover-objects` step like the other first-contact steps, and changes nothing stored.
- Operator Discover is unchanged and always allowed.

Cost: one `object_list` read per meter per firmware, plus one per existing meter at its next connection after deploy.

### COSEM page tree

`CosemTreeSource` picks, in order:

1. The device list, as today ("From the meter, read {time}"). A successful read that listed nothing counts: the tree
   is empty, with that caption (designer's call).
2. Else the expected firmware's list: "From firmware {version} list". No access modes: every attribute keeps its Get.
3. Else the standard's list, as today.

### Device profiles list

`/cn/device-profiles` gains:

- Column **Object list** with the state text (plain text: generated list rows render no components; see step 2).
- Filter **Object list differs** (Yes), through the SharedKernel `Text` list filter with a configured component added in
  step 2 (`IListTextFilterLabel`).
- Filter **Firmware** (by expected firmware id), used by the links on the firmware list page.

### Device page Connector panel

The device's Connector panel on `dm.device` shows the object list state as a chip (`Matches` green, `Differs` warning,
others neutral) with a link to the COSEM page's Differences view.

## Simulator

The simulator already answers `object_list`. It must answer the firmware read and the object list consistently, so a
dev run shows `Matches` and, with a switch, `Differs`: add an option to drop one object or change one version on some
meters.

## Dev seed

`dev-seed.sql` gets one firmware list for a seeded FID2 firmware, equal to what the simulator lists, plus Persian (`fa`)
rows for every new text.

## Tests the builder must cover

1. **State**: each of `NoFirmwareList` (no expected firmware; firmware copy removed; no list), `NotDiscovered`,
   `Matches`, `Differs` by missing, by extra, by other version; access modes differing alone is `Matches`; an empty firmware
   list against an empty device list is `Matches`.
2. **SQL and C# agree**: the same cases through the list column and the Differences view.
3. **Filter**: "differs" returns only `Differs`, over the same rows the list shows today.
4. **Promote refused**: firmware not matching, no expected firmware, never discovered, discovered under another
   firmware; and promote replaces the whole list, sets the source, and fails on a stale row version.
5. **Automatic Discover**: runs on a first report, on a changed report, and once for a device with old rows and no
   recorded firmware; does not run again for the same firmware; does not run without a reported firmware; a failure
   waits 24 hours for the same firmware.
6. **Shared store**: the operator path and the automatic path write identical rows and read records.
7. **Tree**: device list, else firmware list, else standard; firmware rows show every Get.
8. **Hand edit**: validation bounds, duplicate refused, Clear vs Delete, permissions.
9. **Removed firmware**: its list disappears from every reader.
10. **Stamp and backfill**: an operator Discover on a connection whose firmware read failed stamps null; existing
    rows get a backfilled record with a null firmware and compare at once.
11. **Block transfer**: an automatic read of a multi-block `object_list` stores every object.

## Open questions

None.

## Left to the builder

- Table, column, index and command names, and the migration split.
- Where the per-device read record lives: columns on `cn.device_profile` or a small table keyed by device profile.
- Whether the Differences view is a panel on the COSEM page or a dialog from it.
- The exact layout of the firmware list page and its dialogs (MudPaper panels, generated views where they fit).
- Text keys, following the module's text categories.
