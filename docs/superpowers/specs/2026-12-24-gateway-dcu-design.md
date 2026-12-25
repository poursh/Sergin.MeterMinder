# Gateways (DCUs) and the meters behind them: design

Date: 2026-12-24. Status: approved 2026-12-24, with the live connection sign added.
Modules: DeviceManagement (`dm`), Connector (`cn`). Also `src/Libraries/Dlms` (submodule), both hosts and the device
simulator.
Builds on the Connector module design (`2026-12-03-connector-module-design.md`) and the COSEM object commands design
(`2026-12-13-cosem-object-commands-design.md`), which left DCUs out as a non-goal.

## Intent

Some meters have no connection of their own to the HES. They sit behind a data concentrator (DCU), also called a gateway,
and only the DCU connects. The operator wants to:

1. Record a DCU as a device.
2. Register meters under a DCU, and unregister them, in DeviceManagement.
3. Send requests to those meters as to any other meter. The Connector sends them through the DCU's connection.

The code says **gateway**. The UI says **Gateway/DCU**.

## Decisions made with the user

1. The DCU speaks the **DLMS gateway protocol** (Green Book Ed. 11, 10.10).
2. **Both ways of sharing a DCU's connection are supported, and it is configurable**: one association at a time, or
   several interleaved.
3. **Registering is a record in our system only, for now.** Nothing is sent to the DCU. The system warns the user of this.
4. **The information is split (approach B).** DeviceManagement holds which DCU a meter is under. The Connector holds how
   the DCU addresses the meter, in the Connection panel, as it holds every other connection setting of a meter.
5. **A DCU is handled as meters are.** Read here as: a DCU gets a device profile, keys, a connection profile, a Connection
   panel and a FID2 identity push, like a meter.
6. **The app shows live whether a device is connected** (asked for with the UI mockup).

The rest of this document was proposed and approved on 2026-12-24.

## Approaches considered

- **A. All in DeviceManagement.** One dialog takes the meter, network id and physical address. One step, but
  DeviceManagement holds communication fields.
- **B. Split. (Chosen.)** The link is in DeviceManagement and the address in the Connector. This keeps the module split
  the repo already has. The cost is two steps: a registered meter is Pending until its address is entered.
- **C. All in the Connector.** The smallest change, but DeviceManagement would not know which meters are under a DCU,
  which is the first thing asked for.

## Goals

- An operator can see, register and unregister the meters of a DCU on the DCU's page.
- Every COSEM request that works for a directly connected meter works for a meter behind a DCU.
- A meter that waits its turn behind a busy DCU is never reported as "not connected".
- An answer from one meter is never taken as the answer of another.

## Non-goals

- Sending the meter list to the DCU, or reading the list the DCU holds.
- Pushes from meters through the DCU. They are ignored safely.
- Readings stored in the DCU.
- A DCU under another DCU.
- The HES dialling a DCU. The DCU dials in, as meters do.
- HDLC between the HES and the DCU. The connection uses the wrapper, as today.

## The gateway protocol

A request to a meter behind a DCU carries a prefix in front of the normal APDU. The answer carries the same prefix with
another first byte.

| Field | Size | Value |
|---|---|---|
| Header | 1 byte | `E6` request, `E7` response |
| Network id | 1 byte | `00` when the DCU has one network |
| Address length | 1 byte | L |
| Physical address | L bytes | The meter's address on the DCU's network |
| APDU | rest | Unchanged, ciphered with the meter's own keys |

- A request without the prefix is for the DCU itself.
- The client and server SAPs stay in the wrapper header. The DCU copies them to its own network.
- Security is end to end. The DCU does not need the meter's keys.

## DeviceManagement

### Device type

- `DeviceModel` gets `Kind`: `Meter` or `Gateway`, stored as lower-case text in `dm.device_model.kind`. The migration sets
  every existing model to `meter`.
- The kind is chosen when the model is added and never changes. A wrong choice is fixed by removing the model and adding
  it again; removal is already allowed only while no live device uses the model.
- `dm.device-model.added.v1` and `GetAllDeviceModels` (used by Sync) carry the kind. It is an optional field, and a missing
  value means `Meter`.
- The device list gets a type column and filter. The model page shows the type.

### The link

- `Device` gets `GatewayId` (`dm.device.gateway_id`, nullable, foreign key to `dm.device`, `ON DELETE RESTRICT`, indexed).
- Two commands on the **meter's** aggregate, both transitions with the device update right and the meter's row version:
  - `RegisterDeviceUnderGatewayCommand(Id, GatewayId)`
  - `UnregisterDeviceFromGatewayCommand(Id)`
- One event, `dm.device.gateway-set.v1` (device id, gateway id or null), raised only on a change.

| Situation | Result |
|---|---|
| The gateway's model is not of kind Gateway | Refused |
| The device's model is not of kind Meter | Refused |
| The meter is already under another DCU | Refused, naming that DCU. Unregister it first |
| The caller cannot reach both devices from the current scope | Refused as not found |
| Delete a DCU that has live meters, in any scope | Refused, with the count |
| Change the model of a DCU that has meters to a Meter model | Refused |
| Change the model of a registered meter to a Gateway model | Refused |
| Delete a registered meter | Allowed. It no longer counts as a meter of the DCU |

The checks that decide a refusal look in every scope, as the module's other in-use checks do. A soft delete fires no
foreign key, so the delete rule is a validator.

`DeviceQueryResponse` gets the gateway's id and device id text, and the kind. The record is on the gRPC wire, so
`devices.proto`, the service, the invoker and the round-trip test change with it. The device list item, which Sync reads,
carries the gateway's id too.

### Pages

On a DCU's page, a **Meters** panel (`MudPaper`):

```
Meters (3)                                      [Register meters]
Device id          Model         Scope
SRG0010710000101   ITF-1P-100    North / Feeder 4   [Unregister]
SRG0010710000102   ITF-1P-100    North / Feeder 4   [Unregister]
SRG0030710000103   ITF-3P-200    North / Feeder 7   [Unregister]
1 more meter is in a scope you cannot see from here.
```

- **Register meters** picks one or more meters that are under no DCU. It sends one command per meter and shows a result
  per meter, so one refusal does not stop the others.
- On a meter's page, a line shows its DCU with a link, and Register or Unregister.
- **The warning** is a warning alert in both dialogs, always visible before the confirm button:
  - Register: "This changes the record in MeterMinder only. The DCU is not told. Make sure the DCU itself is set up to
    serve this meter. Then enter the meter's address in its Connection panel."
  - Unregister: "This changes the record in MeterMinder only. The DCU is not told and may still serve this meter. The
    address in the Connection panel is cleared."

## Connector: data and rules

### Copies from DeviceManagement

- `cn.device_model.kind`, from the model event and Sync.
- `cn.device_profile.gateway_device_id` and `gateway_source_at_utc`, from `dm.device.gateway-set.v1` and Sync. The newest
  source time wins, as for the expected firmware. An event for a device with no live profile is dropped, and Sync
  catches it up.

### The meter's address

- `DeviceProfile` gets `GatewayNetworkId` (0 to 255) and `GatewayPhysicalAddress` (1 to 32 bytes, entered as hex).
- `SetGatewayAddressCommand` sets both. It is a transition with the device profile update right. Like the other panel
  commands, it checks the right again on the device's scope. It is refused for a device that is under no DCU.
- The address is unique per DCU and network id among live profiles: a validator, and the partial unique index
  `ix_device_profile_gateway_address`.
- Any change of the DCU, including unregistering, **clears the network id and address**. A kept address could reach a
  different meter behind the new DCU.

### Readiness

One new check, after the keys: a profile that is under a DCU and has no address is Pending with the reason
`NoGatewayAddress`. All other rules stay. The meter still needs its name, its system title and its keys, because security
is end to end. `ApplyGateway` raises `DeviceProfileChanged`, so readiness runs in the same save.

### Connection panel

- A meter under a DCU shows the DCU (link), the network id and the address, with **Set address**.
- The network id is prefilled with `0`.
- A DCU shows its parallel limit and where it comes from (own, firmware, model, default).
- A DCU also lists its meters with network id, address, status and **Set address**, so an operator can finish many meters
  on one page. This list is the Connector's: DeviceManagement's Meters panel cannot show addresses or status.

### Sharing the DCU's connection

- `ConnectionProfile` gets `MaxParallelAssociations`, 1 to 16, default 1. The migration sets existing records to 1. It
  matters only for a DCU.
- `1` means one association at a time. More means that many meters are interleaved on the socket.
- The DCU takes it from its effective connection profile (own, expected firmware, model, default). It is read when the DCU
  connects, so a change applies at its next connection.
- One meter never has two associations at once, whatever the limit.

```
limit 1:  A open  auth  read  release | B open  auth  read  release
limit 2:  A open        auth        read        release
          B       open        auth        read        release
```

## DLMS library (`src/Libraries/Dlms`, its own PR)

What exists: the request prefix is built, and `GatewayResponse` is unwrapped. A throwaway test with the Gurux package
confirmed that it ciphers the inner APDU and leaves the prefix in clear, and that it deciphers an APDU inside an `E7` frame.

What changes:

1. **The public association gets the prefix.** `WrapperProtocol.Establish(forPublicRequest: true)` drops the gateway
   settings today. The invocation counter would be read from the DCU instead of the meter.
2. **Answers are matched to the meter.** `ClientConnection` keeps one waiting request per connection today, and takes the
   next frame as its answer. It will keep one per address: (network id, physical address), and one for frames with no
   prefix, which is the DCU itself.
   - A frame with an `E7` prefix goes only to the request waiting for that address. With none waiting, it is dropped and
     logged.
   - A frame with no prefix never answers a request to a meter.
3. **A connection view per meter.** A view shares the DCU's socket and adds the meter's address to the matching. Writes to
   the socket are serialized. Waiting for an answer does not block another view. Disposing a view leaves the socket open.
4. **A timeout per request.** The socket has one receive timeout today (30 s). A view takes the meter's own response
   timeout from its connection profile.

With no gateway settings, the bytes sent and the matching do not change. The existing golden files prove it.

New tests: ciphered gateway request, plain and ciphered gateway response, prefixed public association, two interleaved
addresses, a late answer after a timeout, an answer with no prefix.

A late answer from the **same** meter can still reach that meter's next request. That is so for direct meters today and
is not changed here.

## Connector: listener and requests

### Identification

- A DCU is identified by the same push as a meter: a FID2 logical device name, a system title, its own keys and a push
  counter.
- A push whose system title belongs to a profile **under a DCU** never identifies the connection. It is logged
  (`connector.identification.behind-gateway`) and skipped, and the listener waits for the next push. Without this, a
  forwarded meter push would make the DCU's socket look like that meter.
- So a registered meter is reached only through its DCU, never directly.
- After identification, meter pushes forwarded by the DCU are never taken as answers. They have no consumer and are ignored.

### First contact

- **The DCU itself**: clock and serial number, then firmware, then the object list when due. Not active energy: a DCU has
  none, and today a failed energy read would skip the firmware and the object list. The reading's energy becomes optional.
- **Its meters**: after the DCU's own read, the Connector reads clock, serial, energy, firmware and due object lists of its
  Ready meters that were never read or not read in the last 24 hours (`Sergin:Connector:GatewayMeterReadAgeHours`).
- While the DCU stays connected, the check repeats every 15 minutes (`GatewayMeterCheckMinutes`). This picks up newly
  registered meters.
- A meter that fails is not tried again on the same DCU connection until `GatewayMeterReadAgeHours` (24) have passed, unless
  its address changes (changed 2026-12-25 during the build, approved by the user). Operator requests are not affected by
  this.
- Operator requests go before these reads. A read that has started is finished first.

### Sending a request

1. **Claim.** A pending request can be claimed when its meter is under no DCU and is connected here, or when its DCU is
   connected here. The query follows the live link in `cn.device_profile`, so a change of the link applies to the next
   request with no restart.
2. **Slots.** Each connected DCU has `MaxParallelAssociations` slots. A request to the DCU itself also takes one. The
   Connector claims for a DCU only as many requests as it has free slots, so no request is claimed and then left waiting.
3. **Endpoint.** The meter's keys, connection profile and address are read when the request is sent. If the meter is no
   longer Ready, or its link changed since the claim, the request fails with a text that says so.
4. **Send.** One association, under the meter's lock, on the meter's view of the DCU's socket.

If the DCU's socket closes before the send starts, the request goes back to pending. If it closes during the send, the
request fails. A request is never sent twice, as today.

### Waiting behind a busy DCU

Two time limits are wrong behind a DCU today:

- A pending request expires after 30 s as "The meter is not connected."
- A claimed request fails after the response timeout plus 30 s as "The Connector stopped answering." One association takes
  about six round trips, and a DCU's own network can be slow.

The fix is a sign of life. `cn.cosem_request` gets `last_seen_at_utc`. Every 5 seconds the Connector sets it to the
database's `now()` for:

- pending requests to a DCU connected here, or to a meter behind one,
- claimed requests it is working on.

Both limits then count from the latest of the existing start time and `last_seen_at_utc`. The claim, the task runner and the
sweep of stale rows use the same rule.

| Case | What the operator sees |
|---|---|
| DCU not connected | "The gateway of this meter is not connected." after 30 s |
| DCU busy | "Waiting for the gateway" until its turn; the operator can cancel |
| Connector stops | The same messages as today, 30 s after the last sign of life |
| Meter does not answer the DCU | The request fails at the meter's response timeout; the DCU stays connected |

### Live connection sign

- Table `cn.device_presence`, one row per device whose own socket is open: device profile id (key), Connector instance,
  `connected_at_utc`, `last_seen_at_utc`. A plain table, so a heartbeat never changes the profile's row version.
- The Connector writes the row when a device is identified. Every 15 seconds it renews the rows of its connected devices and
  deletes its other rows. It deletes all its rows when it stops.
- A device is connected when `last_seen_at_utc` is less than 45 seconds old, on the database's clock. A crashed Connector
  therefore stops counting after 45 seconds.
- The Connection panel shows **Connected** (with the start time) or **Not connected**, for DCUs and directly connected meters.
  A meter behind a DCU shows **Gateway connected** or **Gateway not connected**: nothing tells us whether the DCU can
  reach the meter. The panel reads it again every 15 seconds while it is open.
- It is a sign only. Requests are still routed by the Connector's own list of open sockets.

### COSEM page

- The page works for a meter behind a DCU as for any other, and names the DCU in its header.
- A DCU's page offers the clock commands, Discover and free-form. It does not offer remote disconnect and reconnect.

## Simulator and dev data

- `Simulator:Gateways`: `Count` (default 0; Development 1), `MetersPerGateway` (5), `ResponseDelayMilliseconds`, `SilentMeters`.
- A simulated DCU has one socket, its own identity, clock, serial number, firmware and object list. It removes the prefix,
  hands the APDU to the existing `SimulatedMeterServer`, and prefixes the answer.
- Meters behind a DCU are extra meters, so the 100 direct meters stay as they are. A meter's address is its serial number as
  4 bytes.
- `dev-seed.sql` adds a gateway model, the DCU, its meters and the links. The Connector's dev seeder sets their addresses.

## Testing

- **DLMS library**: the tests listed above.
- **Connector, no Docker** (loopback with the simulator):
  - a read, a write and an action through a DCU
  - limit 1 never overlaps two associations; limit 3 overlaps, and every answer reaches the right meter
  - a silent meter fails alone, and the next meter is served
  - a forwarded meter push neither identifies nor disturbs the connection
- **Integration, Docker**:
  - every row of the DeviceManagement table above
  - the link reaches the Connector, clears the address and changes readiness; an older event changes nothing; Sync agrees
  - the address is unique per DCU and network
  - the claim respects free slots, and a request behind a busy DCU outlives the 30 s limit
- **By hand** in the running app: register, see the warning, set the address, read a meter, unregister.

## Order of work

1. DLMS library, PR in its own repo, then the submodule pointer.
2. DeviceManagement: kind, link, events, pages.
3. Connector data: copies, address, readiness, panel, parallel limit.
4. Simulator DCU, needed to test step 5.
5. Connector listener, requests and the live connection sign.

Steps 1 and 2 can each merge alone: until the Connector follows the link, registering changes no routing. Steps 3 to 5 merge
together, so that no released version knows the link but cannot send through it.

## Calls checked and approved

1. The device type is fixed when the model is added.
2. A registered meter must be unregistered before it moves to another DCU, and the address is then cleared.
3. A registered meter that dials in directly is not accepted.
4. The Connector reads the DCU's meters by itself about once a day.
5. The DCU identifies itself with a FID2 push.

## Risks

- **No real DCU has been tested.** The simulator follows the Green Book. A DCU that answers without the `E7` prefix, or
  announces itself in another way, will not work until its behaviour is added.
- **Interleaving depends on the DCU.** Raise the limit only for a model that is known to support it.
- **One slow meter delays the others** at limit 1, by up to its response timeout per attempt.

## Left to the builder

Class and file names, the exact texts and their Persian translations, icons, log event names, and how slots are
implemented.
