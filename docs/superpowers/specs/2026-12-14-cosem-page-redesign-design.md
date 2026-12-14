# COSEM page redesign (object tree, attribute rows, result modal) — design

Date: 2026-12-14. Module: Connector (`cn`). Builds on COSEM object commands (`2026-12-13-cosem-object-commands-design.md`).
Visual design: artboard B, "Combined, MeterMinder style", on the design canvas
<https://claude.ai/artifact/VUWMz8Vu8SpM9f1tqmDQ8o#artboard-Combined>.

## Intent

The COSEM page today offers a short radio list of catalog entries (clock and disconnector) and a free-form tab. Operators
use the page **daily** *(your answer)*, and they need to read anything a meter exposes and to run the few writes that are
safe for them, without typing class ids or OBIS codes.

The redesign turns the page into a browser of the meter's COSEM objects:

- On the left, the meter's objects grouped by interface class.
- On the right, the selected object's attributes and methods as rows. Each row carries its own commands: **Get** on every
  attribute, **Set** and **Run** where allowed, plus guided extras (for example "Sync to HES" on the clock time).
- Under both panels, the device's request history. Every result, and every value too big for its cell, opens in a modal.

## Goals

1. The page layout of design B, in MeterMinder's MudBlazor look (the shell's outlined papers, dense rows, filled small
   buttons).
2. An object tree from the device standard's object list (FID2 first), grouped by class with class id and count.
3. Attribute and method rows built from a code-declared table of COSEM interface classes.
4. **Get on every attribute** of every listed object, with `permission.cn.devices.cosem-read` *(your answer)*.
5. **Set and Run curated** *(your answer)*: with `permission.cn.devices.cosem-write`, only the Sets and Actions the
   standard lists as allowed. With `permission.cn.devices.cosem-free-form`, any Set and Action on any row.
6. A loading state on the button that sent the running request; every other command button disabled meanwhile.
7. Each attribute row shows the latest value read for it, and when it was read.
8. History under both panels. Each row opens its result in a modal: a table for arrays of structures, text otherwise, and
   a Raw XML tab.
9. **Discover** *(your answer: standard list first, then discover from the meter)*: read the association's `object_list`,
   store it per device profile, and show that list instead of the standard's from then on.

## Delivery in four steps

| Step | Content |
|---|---|
| 0 | DLMS library (`src/Libraries/Dlms`, own repo): join a GET answered in several blocks into one data element. |
| 1 | Class table, FID2 object list and curated writes, new read command, page redesign, value and result modal. |
| 2 | Discover: read and store `object_list`; the tree uses it when present. |
| 3 | Selective access on profile generic `buffer`: "By date" and "Last rows". |

Each step is its own PR. Step 0 is a PR in the Dlms submodule's repo and merges first; this repo then bumps the
submodule. This document designs all four steps.

## Non-goals

- DCUs and meters behind a DCU (unchanged from the COSEM commands design).
- Catalogs for the Generic standard or per device model. A Generic device has no standard list; it gets an empty tree
  until Discover fills it (step 2), plus "Any object…" for free-form holders.
- Bulk sends, schedules, writing to many meters.
- Editing the curated write list from the UI. It stays in code.
- Purging history.
- The design's "Filter objects" box is in scope; per-attribute search is not.

## Anti-goals

- **An operator must not reach an uncurated write.** With only `cosem-write`, a Set or Run button appears only for a
  curated entry, and the server refuses any other write even when the request is forged.
- **A Get must never write.** The new read command builds only GET requests, whatever it is given.
- **Discovered objects must not widen writes.** An object found on the meter gets Get rows only, unless the standard's
  curated list names the same class id, OBIS code and index.
- Everything the COSEM commands design forbids still holds: no stale "set to HES time", no write sent twice by a retry,
  no scope leak, no new network surface.

## Constraints

- **Answers in several blocks are refused today.** `GetResponseContext` fetches every block but returns one XML per
  block, and `CosemRequestSender` refuses any answer in more than one block ("The meter answered in N blocks; block
  answers are not read."). The simulator's PDU is 1024 bytes, so `object_list`, `capture_objects` and any buffer need
  step 0 first. *(Found by the builder check.)*
- A claimed request expires after the connection profile's response timeout plus 30 s (`ClaimedGraceSeconds`), counted
  from the start of the send and covering the whole multi-block read.
- Task permissions are static per command. A different permission means a different command.
- One unfinished request per meter (partial unique index on `cn.cosem_request`). Two reads for one button ("Get scaled")
  run one after the other.
- `CosemRequest` already stores operation, class id, OBIS, index, `ResultCode`, `ResultXml` and `Error`; the history query
  already returns them.
- Every visible text is a `TextDefinition` or `FieldText`. A `.razor` file holds markup only. Blazor injects
  `ISerginDispatcher` only.
- Every write command has a FluentValidation validator. New ids use `Guid.CreateVersion7()`.
- A new table needs its migration in the same PR.
- The device simulator must answer every object of the FID2 list, so the page can be clicked through end to end.

## Approaches

| | How | Trade-off |
|---|---|---|
| **1 (chosen)** | New `ReadCosemAttributeCommand` addressed by class id, OBIS and index, under `cosem-read`. Curated writes stay `WriteCosemObjectCommand` with catalog keys under `cosem-write`. Free-form stays `SendCosemRequestCommand`. | One command per permission, which fits static task permissions. Works for discovered objects. Moderate work. |
| 2 | Send everything through the free-form command and check permissions by content in the handler. | Less code, but the permission depends on the payload, which the per-command policy model does not support. |
| 3 | Grow the catalog to one entry per attribute. | No new command, but thousands of entries, and it breaks when a discovered list replaces the standard one. |

## Design

### Step 0: block transfer in the DLMS library

`GetResponseContext` (or a new method beside it) joins the raw data of every `GetResponseWithDataBlock` block and
decodes the result as one data element, returning one XML. The Dlms tests cover a two-block and a many-block answer, and
a block that fails mid-way. `CosemRequestSender` then accepts the joined answer, and its "block answers are not read"
refusal goes. *(Your answer: the library joins blocks.)*

### Interface class table (Connector Domain, `DeviceStandards/Cosem/Classes/`)

A static, code-declared registry of the COSEM interface classes the page can describe. Step 1 covers the classes in the
FID2 list: Data (1), Register (3), Profile generic (7), Clock (8), Association LN (15), Disconnect control (70).

```csharp
public sealed record CosemInterfaceClass(ushort ClassId, byte Version, string Key,
    IReadOnlyList<CosemAttributeDefinition> Attributes, IReadOnlyList<CosemMethodDefinition> Methods);
public sealed record CosemAttributeDefinition(byte Index, string Name, string DataType, bool Static);
public sealed record CosemMethodDefinition(byte Index, string Name);
```

- `Name` is the Blue Book identifier (`logical_name`, `scaler_unit`, `remote_disconnect`). It is shown as is, in a
  monospace style, as a technical identifier. *(My call: the identifier is what engineers and documentation use. The
  class names "Clock", "Register" and the object names are translated texts.)*
- **The table is keyed by class id only.** The version the meter reports (standard list or discovered) is shown in the
  object header but does not pick the table; each class holds the attribute and method layout of the version we know.
  *(My call, from the builder check: the simulator reports Association LN v3 and Disconnect control v1; keying by
  version would drop their rows and curated buttons after Discover.)*
- A class id missing from the table: the rows fall back to "attribute 1…n" with Get only, where n comes from
  the discovered access rights (step 2), or a single row "attribute 2" when unknown. *(My call.)*

### The standard's object list and curated writes

`IDeviceStandard` gains `CosemObjectList Objects` beside `CosemCatalog Catalog`.

```csharp
public sealed record CosemObjectDefinition(string Key, ushort ClassId, byte Version, string Obis);
```

FID2 list (step 1). Versions are those the simulator (Gurux defaults) reports:

| Key | Class | OBIS |
|---|---|---|
| `association.current` | 15 v3 | `0-0:40.0.0.255` |
| `data.demand-integration-period` | 1 | `1-0:0.8.0.255` |
| `data.load-profile-interval` | 1 | `1-0:0.8.4.255` |
| `register.active-energy-import` | 3 | `1-0:1.8.0.255` |
| `register.active-energy-export` | 3 | `1-0:2.8.0.255` |
| `register.active-power-import` | 3 | `1-0:1.7.0.255` |
| `register.voltage-l1` | 3 | `1-0:32.7.0.255` |
| `profile.load-profile-1` | 7 v1 | `1-0:99.1.0.255` |
| `profile.standard-event-log` | 7 v1 | `0-0:99.98.0.255` |
| `clock` | 8 | `0-0:1.0.0.255` |
| `disconnector` | 70 v1 | `0-0:96.3.10.255` |

**Curated writes** are the catalog's Set and Action entries; the catalog keeps its shape. A curated entry matches a row
by class id, OBIS and index, whatever the version. The FID2 catalog keeps its
current Set and Action entries and adds:

| Key | Object | Op | Index | Value kind | Confirm |
|---|---|---|---|---|---|
| `clock.time-zone.set` | Clock | Set | 3 | `TypedValue` | yes |
| `profile.load-profile-1.capture` | Load profile 1 | Action | 2 | `ActionZero` | yes |

- New value kind `TypedValue`: the operator enters a value of the attribute's data type in a typed editor (number,
  boolean, text). The command carries it as `Value` (string); the handler turns it into the GXDLMS element for the
  attribute's data type from the class table. *(My call: a time zone is the daily case; more can be added by editing the
  catalog.)*
- The catalog's Get entries are no longer shown as their own commands; Get comes from the rows. They stay in the
  catalog, and `ReadCosemObjectCommand` stays registered (its task name is pinned), but the page no longer sends it.
  *(My call: removing a pinned task is a separate cleanup.)*
- Guided extras are catalog entries too, shown as outlined buttons on the attribute they act on:
  - "Sync to HES" = existing `clock.time.set-now` on clock attribute 2.
  - "Get scaled" on a Register's `value`: the page sends a Get of attribute 3, then a Get of attribute 2, and shows the
    scaled quantity. Not a catalog entry, a page behaviour. *(My call.)*
  - "Refresh tree" on Association `object_list` = Discover (step 2).

- **No plain Get on profile generic `buffer` (attribute 2) in step 1** *(your answer)*. A full buffer read without
  selective access can outlast the claimed-request limit on a real meter. Until step 3 the row showed "Comes with date
  and entry reads" in place of the button; step 3 replaced it with "By date" and "Last rows" (see Step 3). The other
  profile generic attributes keep their Get. Free-form holders can still send a GET of attribute 2 through "Any object…".

### New command: `ReadCosemAttributeCommand`

`ReadCosemAttributeCommand(DeviceProfileId Id, ushort ClassId, string Obis, byte Index)`, an
`ITaskCommand<DeviceProfile, DeviceProfileId>`, `OnePerRecord()`, task name `cn.device-profile.read-cosem-attribute`
(pinned in `task-names.txt`), permission `permission.cn.devices.cosem-read`, a hidden view with its own task label.

- Validator: class id 1–65535, OBIS parses, index ≥ 1, profile Ready, device in reach, no unfinished request (the same
  rules and the same retry skip as the existing commands). The object need not be in any list: Get is open.
- Handler: queues a `CosemRequest` with `Operation = Get` and `CatalogEntry = null`, exactly as free-form does for a Get.
  It shares the queueing code with the other three commands.

### Write path and server-side checks

- `WriteCosemObjectCommand` gains `string? Value` for `TypedValue` entries. Its validator refuses a value for any other
  kind, and an entry of the wrong kind for the value.
- Free-form keeps its own permission and stays the only way to an uncurated write.
- The page decides which buttons show; the server decides what runs. No new server rule is needed: an operator without
  free-form can only reach `WriteCosemObjectCommand`, and that takes catalog keys only.

### Latest values per attribute

A new query, `GetCosemObjectValuesQueryCommand(DeviceProfileId, string Obis)` under `cosem-read`, returns for each
attribute index of the selected object the latest
`Succeeded` request with `Operation = Get` on that OBIS, with `ResultXml` and `CompletedAtUtc`. One raw SQL query with
`DISTINCT ON (index) … ORDER BY index, completed_at_utc DESC`. *(My call: values follow the selected object, so the page
loads them when the object changes and after each finished request.)*

### Page (Connector Presentation Blazor, `DeviceProfiles/Cosem/`)

Same route `/cn/devices/{deviceId:guid}/cosem`, built from SharedKernel parts, in the layout of design B:

```
[breadcrumb: Home / Device management / Devices / 4601002 / COSEM commands]   [Discover] [Reload]
┌ 4601002 ─ fields: device id · standard · status · connection · last read · objects ┐
┌ Filter ─────────┐ ┌ Clock 0-0:1.0.0.255 · class 8 v0 ─────────────────── [GET ALL] ┐
│ Clock      8 [1]│ │ #  Attribute           Value               Commands             │
│  Clock          │ │ 2. time (dyn.)         2026-12-14 09:41    [SYNC TO HES][GET][SET]│
│ Register   3 [4]│ │ 3. time_zone (static)  −210 (UTC+03:30)    [GET][SET]           │
│  …              │ │ … methods: 1. adjust_to_quarter            [RUN]                │
│ Any object…     │ └──────────────────────────────────────────────────────────────────┘
└─────────────────┘
┌ History · 12 ─ Sent · Request · Object · Status · By · [RESULT] ───────────────────┐
```

Components (each `.razor` with a `.razor.cs`):

- `CosemObjectTree`: groups by class (class text, class id, count), a filter on name, OBIS and class id, and "Any
  object…" at the end for free-form holders (opens the existing free-form form in a dialog). *(My call: a dialog keeps
  the right panel for rows.)*
- `CosemObjectPanel`: header (object name, OBIS, class and version), Get all, attribute rows, method rows. Get all sends
  the readable attributes one after another (never `buffer` in step 1), stopping at the first failure. *(My call.)*
- `CosemAttributeRow` / `CosemMethodRow`: value cell (formatted latest value, ellipsis, a View button when the value is a
  table or longer than the cell), commands, and the inline editor or confirm panel under the row.
- `CosemResultDialog`: a `MudDialog` with title, a subtitle (operation, OBIS, time, status, who), Table and Raw XML tabs
  for an array of structures, text otherwise, and Copy and Close.
- `CosemHistory`: full width under both panels. Each row has a Result button that opens `CosemResultDialog`; a Running
  row shows a spinner chip and a disabled Result button.

Behaviour:

- **Buttons by permission.** Get: `cosem-read`. Set/Run: shown if a curated entry exists for (class, OBIS, op, index) and
  the person has `cosem-write`, or if the person has `cosem-free-form` (then sent as `SendCosemRequestCommand`, with the
  typed editor when the data type is known, else XML). A curated entry wins when both apply.
- **Loading.** The button that sent the running request shows a `MudProgressCircular` (small, indeterminate) and keeps
  its colour; all other command buttons are disabled until the request ends. The page knows "its" request from the run
  id, as today.
- **Colours** (MudBlazor `Color`): Get = Primary, Set = Warning, Run = Error, guided extras = outlined in their
  operation's colour.
- **Editors** under the row: clock (date-time, deviation with live UTC offset, "not specified"), typed value, and the
  confirm text of the entry. Confirm entries ask in the panel, not in a separate dialog.
- **Live updates** stay as today: the notifier plus the 2 s re-read while a request is unfinished.
- The current-request card is removed. A new request appears at the top of History as Pending/Running and turns to its
  final status there.

### Result formatting (Presentation)

`CosemResultFormatter` grows from per-catalog-entry formatting to per-data-type formatting:

- Scalars: numbers, booleans, enums, octet-strings as text, and date-times (octet-string of 12 bytes on a clock-typed
  attribute) as the clock is formatted today.
- `scal_unit_type` structures as `{scaler, unit}` with the unit's Blue Book name.
- A Register value with a known scaler_unit (latest value of attribute 3) also shows the scaled quantity.
- Arrays of structures (buffer, object_list, capture_objects) become a table: one column per structure element, headers
  from the class table where known (capture objects give the buffer's headers), else "1, 2, 3…".
- Anything else: the raw element, pretty-printed.

### Step 2: Discover

- New task command `ReadCosemObjectListCommand(DeviceProfileId Id)`, `cosem-read`, task name
  `cn.device-profile.read-cosem-object-list`. It queues a Get of class 15, `0-0:40.0.0.255`, attribute 2.
- **The Connector stores the list**, in the same transaction that marks the request Succeeded, for any successful Get of
  class 15, `0-0:40.0.0.255`, attribute 2 (from Discover, the row's own Get, or free-form). The parsing lives in Connector
  Infrastructure. A cancelled or expired task therefore never loses a list the meter sent. *(My call, from the builder
  check.)* It replaces the profile's rows in a new table `cn.cosem_object (device_profile_id, class_id, version, obis,
  attribute_access jsonb, method_access jsonb, read_at_utc)`, primary key `(device_profile_id, obis, class_id)`. One
  migration. *(My call: a plain table like `cosem_request`, no aggregate features.)*
- The tree shows the stored list when the profile has one, else the standard list. A caption under the filter says which:
  "From the meter, read 2026-12-14 09:12" or "FID2 standard list".
- Object names: the standard list's name when the OBIS matches, else the OBIS code. Rows for discovered objects use the
  class table; access rights hide Get on attributes the meter marks no-access.

### Step 3: selective access

`ReadCosemAttributeCommand` gains an optional selection (`CosemSelection`: a range of two UTC times, or a range of two
entry numbers). The Connector builds the access selector and its parameters for a `GetRequestNormal`. The page shows
"By date" and "Last rows" on the profile generic `buffer`, which keeps no plain Get. Free-form never sends a selection.
A free-form holder can still send a full Get of the buffer through "Any object…". *(Decisions below are my calls; the
outline left them open.)*

- **Range restricting object**: always the clock, `{8, 0-0:1.0.0.255, attribute 2, data_index 0}`. FID2's load profile
  and event log capture the clock first, and so do almost all meters. Reading `capture_objects` first would double
  every read.
- **Range bounds**: COSEM date-time in UTC, deviation 0, clock status `00`, the form "Sync to HES" sends.
  The operator types `yyyy-MM-dd HH:mm` in the page's UI time zone and the page converts it to UTC. `selected_values` is
  an empty array: all columns.
- **Entry parameters**: `from_entry`, `to_entry` (UInt32, 1-based, oldest first), `from_selected_value` 1 and
  `to_selected_value` 0 (all columns).
- **"Last rows" is two reads**, the way "Get scaled" is: a Get of attribute 7 (`entries_in_use`) = n, then an entry read
  from `max(1, n − N + 1)` to `n`. If n is 0 no second read is sent and the page says so. The Connector needs nothing
  new. A row captured between the two reads shifts the window by one, which is acceptable.
- **Limits**: a range of at most 31 days and at most 1000 entries. "Last rows" defaults to 96 (a day of 15-minute
  rows). "By date" defaults to yesterday 00:00 to today 00:00 in the UI time zone. The validator enforces the limits.
- **Only where the class table says `NeedsSelectiveAccess`**, today 7/2. A selection on any other attribute is
  refused, and a plain Get of 7/2 stays refused.
- **Storage**: `cn.cosem_request` gains `access_selector smallint NULL` and `access_xml text NULL` (the selector and its
  parameters element). Older rows keep NULL, a plain Get. The Connector places
  `<AccessSelection><AccessSelector Value="01" /><AccessParameters>…</AccessParameters></AccessSelection>` after
  `<AttributeDescriptor>`. A selection only ever builds a Get: a Get must never write.
- **History** shows the selection after the attribute: "by date 2026-12-13 09:30 – 2026-12-13 11:30" or "rows 93–96".
- **Checked headless** on the simulator: load profile `1-0:99.1.0.255` by date 06:00–08:00 UTC gives 9 rows (both ends
  included), "Last rows" 4 gives 4 with the newest last, and the event log `0-0:99.98.0.255` "Last rows" 96 gives its 10 rows.

### Texts

New `TextDefinition`s in Connector Presentation: class names, FID2 object names, page labels (Attribute, Value,
Commands, Method, What it does, Get all, View, Result, Table, Raw XML, Copy, Copied), method descriptions for the class
table's methods, guided extra labels, and the confirm text for each new curated entry.

### Device simulator

Adds the FID2 list's objects: two Data, four Registers with scaler_unit, two Profile generics with a few days of
15-minute rows and an event log, and capture objects. The association's object list lists them, for step 2.

### Tests

- Dlms (no Docker): block joining, step 0.
- Integration (Docker): `ReadCosemAttributeCommand` for a listed and an unlisted object; no Get button on `buffer`; refused without `cosem-read`;
  `WriteCosemObjectCommand` with `TypedValue`; an operator without free-form cannot reach an uncurated write (no command
  accepts it); the latest-values query returns the newest succeeded Get per index. Task names pinned.
- Connector (no Docker): Gets against the simulator for each class; step 2 parses `object_list` and stores it.
- Presentation unit tests for the formatter: scalars, scal_unit, a buffer table, an object list table, fallback.
- Headless browser on the real host: open the page, pick each class, Get a value, Set the time zone with confirm, see the
  spinner, open the object list and capture objects tables and a history result in the modal.

## Left to the builder

- Placement of classes and projects inside the Connector, following `module-layout.md`.
- How the typed editor maps each data type to a MudBlazor input.
- The exact table header texts for buffers when capture objects are not known.
- Whether "Get all" reads in parallel requests later (today one at a time by the per-meter rule).
- Icons.
