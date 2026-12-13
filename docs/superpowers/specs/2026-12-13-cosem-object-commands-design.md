# COSEM object commands (GET, SET, ACTION) — design

Date: 2026-12-13. Module: Connector (`cn`). Builds on the Connector module design
(`2026-12-03-connector-module-design.md`), the device simulator and Connector design
(`2026-12-02-device-simulator-and-connector-design.md`) and task commands (`2026-11-20-task-commands-design.md`).

## Intent

The HES can identify a meter and read three values on first contact, but nobody can ask a meter anything. This feature
lets a person send one COSEM request to one meter, as the Green Book defines it: **GET** an attribute, **SET** an
attribute, or **ACTION** (invoke a method). Each one is addressed by class id, OBIS code and attribute or method index.

Two audiences use the same page:

- **Operators** do routine work from a short guided list of known objects: read or set the clock, read the relay state,
  disconnect or reconnect.
- **Engineers** debug and commission with a free-form request to any object.

The person starts the request from DeviceManagement's device detail page. It runs as a task, and the page shows the
request while it runs and its result when it ends.

## Goals

1. A page per device where a person sends a GET, SET or ACTION and sees the result of the current request live, with
   the device's earlier requests below it.
2. A guided mode: a catalog declared in code for the FID2 standard. The first version has Clock and Disconnect control.
3. A free-form mode: class id, OBIS code, attribute or method index, and a value for SET and ACTION.
4. Every request runs as a task, so it appears in Task runs and the app bar panel like every other task.
5. A durable hand-off between `Hosts.All`, where tasks run, and `Hosts.Connector`, which holds the meter's socket.
6. The device simulator answers every request in the catalog, so the flow can be clicked through end to end.

## Non-goals

- DCUs: neither a DCU's own objects nor meters reached through a DCU (`GatewayRequest`).
- Scheduling, and bulk sends over many devices. The tasks are not `Schedulable()` and not `ISelectable`.
- Selective access (`AccessSelectorDescriptor`), for example a profile generic read by date range.
- Catalogs for the Generic standard or per device model. Generic devices get free-form only.
- Reading the meter's association `object_list` to offer objects in free-form. Possible later.
- Purging old request history.

## Anti-goals

- **A request that waits in the queue must not act on stale input.** "Set clock to HES time" takes the time when the
  Connector sends the request, not when the person clicked.
- **A write is never sent twice by a retry.** A task retry or a duplicate wake-up must not send a SET or an ACTION to the
  meter again.
- **An operator must never reach free-form by accident.** Free-form needs its own permission. The guided mode never lets
  a person type a class, an OBIS code or an index.
- **Scope must not leak.** Connector profiles are unscoped, but DM devices are scoped. A person must not command a device
  they cannot see in DeviceManagement, even by typing the URL.
- **No new network surface.** No port opens between the hosts, and no service-to-service auth is added.

## Constraints

- **FID2 meters keep their TCP connection open between pushes** *(your answer)*. A request is sent right away on that
  connection. A meter with no open connection is reported as not connected; nothing waits for its next dial-in.

- Tasks start and run in `Hosts.All`, with the TickerQ engine or the in-process stand-in. `Hosts.Connector` runs no
  task engine and holds every meter socket (`IdentifiedDevices`, `OnlineDevices`).
- A task returns `ErrorOr<Success>` and no response. A result needs its own storage.
- Task permissions are static per command (`RequirePermissions`). Different permissions mean different commands.
- A task that writes must be idempotent (`Tasks.TimedOut` can fire just as the command finishes). An exception or
  `Unexpected` is retried up to `MaxAttempts`.
- `DeviceContext.SendRequestAsync(string xmlRequest)` takes and returns GXDLMS XML, and it handles block transfer.
- `FirstContactReader` notes that two associations on one socket break the meter session. Requests to one meter must be
  serialized with the first-contact read too.
- Npgsql: notifications reach a connection only while it waits (`WaitAsync`) or runs a command. `NOTIFY` sent inside a
  transaction is delivered at commit. A listener that is down misses the notification for good.

## Approaches

| | How | Trade-off |
|---|---|---|
| **A (chosen)** | A `cn.cosem_request` table is the queue and the history. Postgres `LISTEN`/`NOTIFY` wakes each side; a short poll is the fallback. | One extra database round trip each way, a few milliseconds. No new port, no auth between services, survives restarts. History is the same row. |
| B | gRPC from `Hosts.All` to the Connector. | Slightly faster, but the Connector exposes an endpoint with auth, and with several Connectors something must route each call to the instance that holds the socket. History still needs a table. |
| C | Run the task inside `Hosts.Connector`. | Dropped: the stand-in engine runs items only in the process that started them, and TickerQ would need per-host routing. |

**Ownership:** the Connector module owns the commands, the tasks, the request table and the page. DeviceManagement only
links to the page. DM's view builder refuses commands of another root, and DM must stay free of DLMS.

## Design

### Commands (Connector, `DeviceProfiles/Commands/Cosem/`)

Three task commands on `DeviceProfile`, one per permission. Each one is `ITaskCommand<DeviceProfile, DeviceProfileId>`,
with `OnePerRecord()`. They are not schedulable and not selectable.

| Command | Arguments | Permission | Task name |
|---|---|---|---|
| `ReadCosemObjectCommand` | `CatalogEntry` (key) | `permission.cn.devices.cosem-read` | `cn.device-profile.read-cosem-object` |
| `WriteCosemObjectCommand` | `CatalogEntry` (key), `Value` (typed by the entry, may be empty) | `permission.cn.devices.cosem-write` | `cn.device-profile.write-cosem-object` |
| `SendCosemRequestCommand` | `Operation` (Get, Set, Action), `ClassId`, `Obis`, `Index`, `ValueXml` (Set, Action) | `permission.cn.devices.cosem-free-form` | `cn.device-profile.send-cosem-request` |

- The free-form permission alone allows GET, SET and ACTION on any object. It is meant for engineers.
- **One unfinished request per meter, across all three commands.** `OnePerRecord()` covers only one task, so the guard
  is the table's own: a partial unique index on `cosem_request(device_profile_id) WHERE status IN ('pending',
  'claimed')`, and a validator check that refuses with `Cosem.RequestInProgress` before the run starts. The handler maps
  a 23505 on insert to the same error. `OnePerRecord()` is still set on each task. *(My call: the page shows one
  current request, and a meter answers one association at a time anyway.)*
- Validators:
  - Read and Write: the entry exists in the device's standard catalog, and the entry allows the command (a Read entry is
    not Writable). The value fits the entry's value kind.
  - Free-form: `ClassId` 1-65535; `Obis` parses as six groups (`A-B:C.D.E.F` or dotted); `Index` ≥ 1; `ValueXml` is
    required for Set, optional for Action, refused for Get, and must parse as one GXDLMS data element.
  - All three: the device profile is Ready, and the DM device is in reach (below).
  - **A retried item skips these checks.** Run items go through the full pipeline again on each attempt. When a row
    for the current run item (`IRunItemContext.RunItemId`) already exists, the validator passes, and the handler takes
    over the existing row. Otherwise a retry could report a validation failure while the meter carries out the SET or
    ACTION it already claimed. *(My call.)*
- Permissions are registered in the DeviceProfile aggregate's feature configuration, with labels in the same
  configuration (see the DM note on texts and permissions together). The dev seed grants read and write to the seeded
  roles that hold `permission.cn.devices.update`, and free-form to the admin role only.

### Scope

Before a request is written, the validator dispatches DM's `GetDeviceByIdQueryCommand` in process for the profile's DM
device id. That query applies the person's scope. `NotFound` refuses the request with not-found. The page does the same
check on load. *(My call: the Connector already calls DM in process for Sync.)*

That query needs `permission.dm.devices.read` in the device's scope. Every person who sends a request therefore needs
DM read as well as a `cn.devices.cosem-*` permission. They already need it to open the DM device page that links here.
The dev seed grants the cosem permissions only to roles that hold DM read.

### The catalog (Connector Domain, beside `DeviceStandards/`)

- `IDeviceStandard` gains `CosemCatalog Catalog`. `GenericStandard` returns an empty catalog. `Fid2Standard` returns
  `Fid2CosemCatalog`.
- An entry: a stable key, class id, OBIS code, operation (Get, Set, Action), attribute or method index, value kind, a
  "confirm before sending" flag, and a result formatter key.
- Labels, confirm texts and result texts are `TextDefinition`s in the Presentation project, keyed by the entry key, per
  the "UI texts in presentation" rule. The guard at start fails when an entry has no label.

First FID2 entries:

| Key | Object | Operation | Index | Value kind | Confirm |
|---|---|---|---|---|---|
| `clock.time.get` | Clock `0-0:1.0.0.255`, class 8 | Get | attr 2 | none | no |
| `clock.time.set-now` | Clock | Set | attr 2 | `HesTimeNow` (resolved by the Connector when sent) | yes |
| `clock.time.set` | Clock | Set | attr 2 | `ClockValue` (date-time and deviation, entered) | yes |
| `disconnect.output-state.get` | Disconnect control `0-0:96.3.10.255`, class 70 | Get | attr 2 | none | no |
| `disconnect.control-state.get` | Disconnect control | Get | attr 3 | none | no |
| `disconnect.remote-disconnect` | Disconnect control | Action | method 1 | none (sends `integer 0`) | yes |
| `disconnect.remote-reconnect` | Disconnect control | Action | method 2 | none (sends `integer 0`) | yes |

**Clock SET has two options** *(your decision)*:

- **Set to HES time**: the Connector sends its UTC time at the moment it sends, with deviation 0.
- **Set to a value**: the operator enters a date and time to the second, and a deviation in minutes. The Connector
  sends them as entered. The deviation is −720 to +840 minutes, or "not specified" (`0x8000`).

Both options:
- send a COSEM `date-time` with clock status `0x00` (valid, no daylight saving) *(my call)*;
- compute the day of week from the date.

**Deviation sign.** As I read the Blue Book, the deviation is "minutes of local time to UTC", so UTC = local time +
deviation. UTC+03:30 is then deviation −210. Some meters use the opposite sign, which is why Gurux has
`UseUtc2NormalTime`. The page shows the entered value as a UTC offset next to the field ("deviation −210 = UTC+03:30"),
and the Connector sends it by the Blue Book. *(My call.)* If a device model needs the reverse sign, it becomes a
model-profile setting later.

The result formatters show:
- the clock as the meter reports it: date and time, deviation and clock status, with the UTC time next to it when the
  deviation is set;
- the output state as Connected or Disconnected;
- the control state as Disconnected, Connected or Ready for reconnection.

### The request table (`cn.cosem_request`)

A plain table, not an aggregate: no audit, soft delete or version. It is its own record of who did what. *(My call, the
same as `cn.device`.)*

| Column | Notes |
|---|---|
| `id` | `Guid.CreateVersion7()` |
| `device_profile_id`, `dm_device_id` | the target |
| `logical_device_name` | copied from the profile when the row is written. The Connector looks up the meter's connection by it, as `IdentifiedDevices` is keyed |
| `task_run_id`, `task_run_item_id` | **unique** on `task_run_item_id`: one row per run item, which makes the task idempotent |
| `operation`, `class_id`, `obis`, `index` | what is sent |
| `catalog_entry` | null for free-form |
| `value_xml` | for Set and Action. For `HesTimeNow`, a marker resolved by the Connector |
| `status` | `pending`, `claimed`, `succeeded`, `failed`, `expired`, `cancelled` |
| `result_code` | the DLMS data-access-result or action-result, as text |
| `result_xml`, `error` | the decoded answer, or why it failed |
| `requested_by_user_id`, `requested_at_utc`, `claimed_at_utc`, `claimed_by`, `completed_at_utc` | `claimed_by` is the Connector instance name |

Indexes: `(device_profile_id, requested_at_utc desc)` for the history, and a partial index on `status = 'pending'` for
claiming. Migration in the same PR.

**Every status change is a conditional update** (`WHERE status = <expected>`). Whoever loses the race changes nothing.
This is the whole concurrency rule between the task, the Connector and a cancel.

### Hand-off with LISTEN/NOTIFY

Channels: `cn_cosem_request` (payload: the request id) and `cn_cosem_result` (payload: the request id).

**Task handler (in `Hosts.All`)**, one handler shape for all three commands:

1. Insert the row for this run item if it does not exist yet, and `pg_notify('cn_cosem_request', id)` in the same
   transaction. A retried item finds its row and does not insert or send again.
2. Wait for the row to reach a final status. A singleton `CosemResultListener` (hosted service, one dedicated
   `NpgsqlConnection` with `Keepalive`) runs `LISTEN cn_cosem_result` and completes in-memory waiters by id. The handler
   also re-reads the row every 5 s in case a notification was lost. It calls `ITaskProgress.KeepAliveAsync()` on every
   wake.
3. Pending for more than **30 s**: update `pending → expired` with error "The meter is not connected". If the update
   changes nothing, the row was claimed meanwhile; keep waiting.
4. Claimed for longer than the connection profile's response timeout plus 30 s: update `claimed → failed` with
   "The Connector stopped answering". A late Connector write is then ignored, because it expects `claimed`.
5. Succeeded: return `Result.Success`. Failed or expired: return a final `ErrorOr` error (never `Unexpected`, so the
   engine does not retry), with the row's error as the description.
6. Cancelled run: update `pending → cancelled`. Once claimed, the request cannot be recalled from the meter. The handler
   stops waiting and the row still finishes on its own.

**Connector (in `Hosts.Connector`)**: a `CosemRequestWorker` hosted service.

1. One dedicated `NpgsqlConnection` with `Keepalive` runs `LISTEN cn_cosem_request` and loops on `WaitAsync`. It also
   polls every 5 s and on start.
2. Claim: `WITH picked AS MATERIALIZED (SELECT id … WHERE status = 'pending' AND logical_device_name = ANY(@names)
   ORDER BY requested_at_utc LIMIT @max FOR UPDATE SKIP LOCKED) UPDATE … SET status = 'claimed', claimed_by,
   claimed_at_utc = now() FROM picked WHERE id = picked.id AND status = 'pending'`. Not `WHERE id IN (SELECT … LIMIT …
   SKIP LOCKED)`: Postgres may run that subquery again per row, and it then claimed more rows than the limit. `@names` is the meters
   whose connection on this instance is **connected now**. Today `IdentifiedDevices` never drops an entry and
   `OnlineDevices` keeps closed connections. This feature adds removal on disconnect (or an `IsConnected` filter), so a
   dropped meter's request expires as "not connected" instead of being claimed and failing. Several Connectors stay
   correct, and a meter that redials to another instance is held only there. Just before sending, the worker checks
   that the connection is still open. If it is not, the worker hands the row back with `claimed → pending`.
3. Per meter, requests run one at a time. This feature adds a **new** per-meter lock: nothing serializes associations
   today, and `FirstContactReader` opens its `DeviceContext` without one. The first-contact read takes the same lock.
   Different meters run in parallel.
4. Send: resolve `HesTimeNow` now, build the request XML (`GetRequestNormal`, `SetRequestNormal`, `ActionRequestNormal`),
   open an association on the meter's connection with its `DeviceConfiguration`, and call `SendRequestAsync`.
5. Write `succeeded` or `failed` with `result_code`, `result_xml` and `error`, conditional on `claimed`, and
   `pg_notify('cn_cosem_result', id)` in the same transaction.
6. A meter that disconnects mid-request: `failed` with the error. The Connector never retries a request itself. On
   shutdown, a request whose send has not started goes back to `pending`; one whose send has started is `failed` with
   "Connector stopped while the request was in flight; the meter may have carried it out."

### The page

Route `/cn/devices/{deviceId:guid}/cosem`. `deviceId` is the **DM device id**, so DM links to it without knowing
Connector ids. A hand-written page (rung 3), built from SharedKernel parts. Title "COSEM commands" with the device id
text, and a breadcrumb back to the DM device.

```
Device 1234567890 · FID2 · Online            [Guided | Free-form]
┌ Guided ────────────────────────────────────────────────────────┐
│ Object  [Clock — time            ▾]                              │
│ Action  (•) Read   ( ) Set to HES time   ( ) Set to…  [date]     │
│                                                       [ Send ]   │
└──────────────────────────────────────────────────────────────────┘
┌ Current request ────────────────────────────────────────────────┐
│ Clock — read time   ● Succeeded   sent 10:42:03 · 0.8 s          │
│ 2026-12-13 10:42:02 (UTC+03:30)                                  │
│ ▸ Raw response                                                   │
└──────────────────────────────────────────────────────────────────┘
History
  10:42  Clock — read time          Succeeded   pejman
  10:31  Disconnect — reconnect     Failed: meter not connected
```

- **Guided**: the object list comes from the device's standard catalog, filtered by the person's permissions. The
  operation choice and the value input follow the entry. Entries flagged "confirm" ask first.
- **Free-form** (shown only with the free-form permission): operation, class id, OBIS, index, and value XML for Set and
  Action. Always asks before Set and Action.
- **Send** calls `ISerginDispatcher.StartTaskAsync` with the matching command and the profile as target. The page keeps
  the run id. Until the run item writes its row, the current request shows "Queued".
- **Live result**: the page subscribes to an in-process notifier fed by `CosemResultListener` and also re-reads every
  2 s while the current request is unfinished. That is the same rhythm the schedules section uses.
- **Header status**: Ready or Pending (with the reason) from the profile. Online comes from the latest request result
  and `LastReadAtUtc`. `Hosts.All` cannot see the Connector's live socket set. *(My call.)*
- **History**: this device's last 50 requests, newest first, paged. A row opens in the current-request card.
- A Generic device opens in free-form, or says "No guided commands for this device standard" for a person without
  free-form.
- A device without a live profile: "This device has no Connector profile" and no form.

### DeviceManagement

`DeviceViewConfiguration` gains
`view.Link(DeviceUiTexts.CosemCommands, Icons.Material.Outlined.SettingsRemote, id => $"/cn/devices/{id}/cosem")`.
DM names only the route string; it references no Connector type. If `Link` cannot be hidden by permission today, the
link shows for everyone who sees the device, and the page answers forbidden.

### Texts

Every visible text is a `TextDefinition` or `FieldText` in Connector Presentation (`CosemUiTexts`, catalog labels) and
`DeviceUiTexts.CosemCommands` in DM. Error texts are added for: not connected, Connector stopped answering, profile not
Ready, unknown catalog entry, and the DLMS data-access-result and action-result values.

### Device simulator

- Add `GXDLMSDisconnectControl("0.0.96.3.10.255")`, with `remote_disconnect` and `remote_reconnect` changing the output
  and control state. The state is saved in the state file.
- The clock becomes writable. A SET changes the meter's clock offset.

### Tests

- Integration (`IntegrationTests.All`, Docker): each command through `StartTaskAsync` with a fake Connector worker that
  claims and answers rows. Success, failure, expiry with no Connector, a claimed row whose Connector goes silent, cancel
  while pending, and a retried run item that does not insert or send again. Permissions per command. A device out of
  scope is refused. The model carries `cn.cosem_request`. Task names pinned in `task-names.txt`.
- Connector (`Connector.IntegrationTests`, no Docker where possible): the worker against the simulator — the clock
  get/set and disconnect/reconnect round trips, a free-form GET, and two requests to one meter in order without a
  second association.
- LISTEN/NOTIFY: a notification lost while the listener reconnects is picked up by the poll.
- Headless browser on the real host: from the DM device, open the page, read the clock, disconnect with confirm, and
  see the live result and the history.

## Left to the builder

- Class and project placement inside the Connector, following `module-layout.md`.
- The shape of the per-meter lock shared with `FirstContactReader`.
- How the listener connection reconnects and backs off.
- Parsing and pretty-printing GXDLMS XML for the raw view.
- Whether the poll intervals (5 s worker and handler, 2 s page) become options.
- The icon choice.
