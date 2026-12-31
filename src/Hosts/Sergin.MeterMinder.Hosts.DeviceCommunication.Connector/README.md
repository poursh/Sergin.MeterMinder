# Sergin.MeterMinder.Hosts.DeviceCommunication.Connector

The Connector host: the listener that FAHAM FID2 meters dial into. It composes the Device Communication module (schema `dc`) with
`AddConnectorWorker()` (`AddSerginWorker([new DeviceCommunicationModule()], "connector")` without the task hosted services:
`Hosts.All` runs the tasks), so everything it saves runs as the `connector` system identity
(audit stamps carry `SystemActor.Id`, the same id the outbox relay stamps; the name `connector` is not stored), and adds
the listener with `AddConnectorListener(listeners => listeners.AddGoldcard())`. The second listener, which `AddGoldcard()` adds, takes Goldcard DCUs
(see "Goldcard DCUs"). For each FID2 meter that connects it:

1. waits for the connectivity push and looks up the **Ready** device profile whose system title the push carries in
   clear; no such profile (unknown, Pending, retired, or keys this host's key ring cannot read) refuses the connection
   (`device-communication.identification.unknown-title`, `device-communication.keys.unreadable`). An installation push sent before it is
   logged and skipped. So is a push of a meter registered under a gateway (DCU), Ready or Pending: it is not verified, its
   counter is not stored (`device-communication.identification.behind-gateway`), and the next push must arrive within the same timeout;
2. verifies the push's AES-GCM tag with the profile's effective keys (its own, else its device model profile's), checks that it names that same profile, and accepts the push
   counter only if the profile's `HighestPushCounter` is none yet or below it, saving the new value before going on
   (one conditional `UPDATE`, so a replay is refused even across restarts and between connections);
3. logs in as the management client with the profile's effective connection profile (its own, else its device model profile's, else the default one; client SAP, client system title, security
   policy, response timeout, max PDU size), reads the clock (`0-0:1.0.0.255`), device ID 1 (`0-0:96.1.0.255`) and
   active energy import (`1-0:1.8.0.255`, not asked of a gateway, which has none), and records the read on the profile, which writes `dc.device.read.v1` to the
   outbox in the same save;
4. keeps the TCP connection open and counts the meter as online (`device-communication.devices.online` gauge, meter
   `Sergin.MeterMinder.DeviceCommunication`).
5. sends the operator's COSEM requests (`dc.cosem_request`) to the meters connected here, one at a time per meter
   (below), and to the meters under a gateway (DCU) connected here, through it, as many at once as its connection profile's
   `MaxParallelAssociations`;
6. reads the meters under a gateway connected here as in step 3, about once a day each, when no request needs the gateway.

Settings and keys are read per connection, so an edit on the `/dc/` pages applies on the meter's next dial-in. The keys
are protected with ASP.NET Core Data Protection; the key ring is in `dc.data_protection_keys`, shared with `Hosts.All`.
Module details: `src/Modules/DeviceCommunication/CLAUDE.md`. Design: `docs/superpowers/specs/2026-12-03-connector-module-design.md`.

## The database

The host needs `Sergin:ConnectionStrings:Database` (environment `Sergin__ConnectionStrings__Database`, or user secrets)
pointing at the same database as `Hosts.All`. **It never migrates**: `Hosts.All` applies the `dc` migrations in
Development. Its first start step is a schema check that stops start with

> The dc schema is missing or out of date: start Hosts.All in Development once, or apply the Device Communication migrations.

when `dc.device_profile`, or its `password` column, does not exist. `Sergin:Connector:SchemaWaitSeconds` (default 0, Development 120) makes it
wait that long for the migrations first, polling every 2 s; a database that does not exist yet counts as not migrated
yet. That wait is what lets Visual Studio's Compose launch start both hosts at once: under the debugger no restart
policy applies.

The next start step checks the device standards that the device models use. It stops start with

> Device models use device standards that this host does not load: acme. Add their integrations to DeviceCommunicationIntegrations.

when a stored standard belongs to no loaded integration. That usually means this host is older than the `Hosts.All` that
stored it: deploy both from the same version. A standard's integration is a project in `src/Modules/DeviceCommunication/Integrations/`,
listed in `DeviceCommunicationIntegrations.Assemblies`.

## Configuration (`Sergin:Connector`)

| Key | Default | |
|---|---|---|
| `ListenAddress` | 127.0.0.1 | The local IP address to listen on. The default takes connections from this machine only. **A Connector that runs outside a container and serves real meters must set it**: the address of the interface they dial, or `0.0.0.0` for all. The container image sets `0.0.0.0`. |
| `Port` | 4056 | Listener port. |
| `IdentificationTimeoutSeconds` | 10 | A connection with no connectivity push by then is closed. A listener option, not a connection setting: until the push names the meter there are no settings. |
| `ReceiveTimeoutSeconds` | 30 | How long to wait for a meter's reply. An idle connection is never closed for inactivity. |
| `GatewayMeterReadAgeHours` | 24 | A meter under a gateway is read when it was never read, or last read longer ago than this. At most 8760. |
| `GatewayMeterCheckMinutes` | 15 | How often the meters of a connected gateway are checked for that. At most 1440. |
| `Goldcard:Enabled`, `Goldcard:ListenAddress`, `Goldcard:Port` | false, 127.0.0.1, 4059 | The listener for Goldcard DCUs; see "Goldcard DCUs". |
| `Cosem:UnclaimedSeconds` | 30 | How long an operator's request waits for a Connector before it expires. At least 10. Set it the same in `Hosts.All`. |

A bad value stops start and names the key. Keys and the client system title are no longer configuration: they are a
device profile's (or its model profile's) and its connection profile's.

When a listener cannot open its port, the whole Connector stops, the other listener included. It logs the error and exits with
code 1, so a restart policy such as Compose's `on-failure` starts it again. A normal stop exits with 0.

### Goldcard DCUs (`Sergin:Connector:Goldcard`)

A Goldcard data concentrator (DCU) logs in with its number and signs in with a password, so it has a listener of its own.

> **The login proves nothing.** Whoever reaches this port and knows a DCU number can take that DCU's place. The Connector then
> sends the DCU's password to it, **in clear**, and also every request and written value for the DCU and its meters. It can answer
> with false readings, which are stored. Open the port only on a private network or a VPN, never on the internet.

| Key | Default | |
|---|---|---|
| `Enabled` | false, Development true | Turns the listener on. |
| `ListenAddress` | 127.0.0.1 | As `ListenAddress` above. The container image sets `0.0.0.0`. |
| `Port` | 4059 | Must differ from `Sergin:Connector:Port`. |

The two timeouts above, `IdentificationTimeoutSeconds` and `ReceiveTimeoutSeconds`, apply here too. The sign-in waits at most
`ReceiveTimeoutSeconds`, also when a connection profile allows a longer response.

To connect a DCU:

1. In Device Management, add a model of type Gateway/DCU, the DCU as a device, and its meters registered under it.
2. On the model's Connection panel, choose the standard **Goldcard DCU**, a connection profile with client SAP 1, and a password.
   A DCU with another password gets its own on the device's Connection panel.
3. On the DCU's Connection panel, set the name to its number (such as `GCED90000005`), exactly as it logs in.
4. On each meter's Connection panel, set the name, and the address to the meter number. A meter needs no keys: the DCU signs in to it.
5. Set up the meter list on the DCU itself. The Connector does not send it.

A DCU with an unknown number, or whose profile is not Ready, is refused (`device-communication.identification.unknown-dcu`). A corrected
password works at the next request, without a reconnect. One request runs at a time per DCU, its meters included.

What to know before a site uses this:

- **No real DCU has been tested**, only the simulated one. Both sides were written from the vendor's document. Capture the traffic of a
  real DCU first, and check the frame lengths, the sign-in, the meter requests, and that answers repeat the request's invoke id.
- **Readings and events that the DCU pushes are not stored and not confirmed.** The DCU keeps sending them. The log says so once
  per connection (`device-communication.goldcard.push-dropped`), without their content.

**What an operator can do with a DCU.** The COSEM page of a DCU offers the settings, meter list, network topology, stored readings and
events, log upload, firmware steps and restart of the vendor document. Before you use it, know this:

- **Secrets cross the network in clear.** The meter list carries the password or the keys of every meter, and the DCU's connection is not
  encrypted. They are protected in the database and never logged, but not on the way to the DCU. Use a private network or a VPN.
- **Log upload needs a web server of yours.** The DCU sends its log files by HTTP to the address set on the page: it first calls
  `/api/login`, then posts the file to `/api/dcu/log_upload`. This system has no such server. It only sets the address and sends the command.
- **A firmware file cannot be sent from here.** The page can start, verify and activate an upgrade, not transfer the file.
- **A new HES address or a restart ends the connection**, so the request may end as failed although the DCU carried it out. Check the DCU afterwards.
- Nothing here was tested with a real DCU yet. The module guide lists what is assumed.

### Development seed (`Sergin:Connector:DevSeed`)

In Development only, and only with `Count` above 0, the host makes sure before the listener opens that a live default
connection profile exists (it creates **FID2 development**: client SAP 1, policy 3, title `ClientSystemTitle`,
when no record is the default); that each copied DeviceManagement model (`dc.device_model`) named in `ModelNames`
(default `ITF-1P-100`, `ITF-3P-200`, `ITF-DCU-50`, the simulator's Iran Transfo models) has a live model profile, FID2, holding the
three keys below as its defaults when it holds none; and that each name `NamePrefix` + serial `FirstSerial` ..
`FirstSerial + Count - 1` (eight digits) has a profile. Each seeded profile names the device id derived from its name
(the first 16 bytes of SHA-256 over the name). A device the copy knows (`dc.device`) is opened on its model and holds no
key or connection profile of its own: it inherits the keys, takes the default connection profile, and its title is
derived from its name, so it is Ready. A profile seeded earlier with its own keys is attached to its model and its keys
are cleared (the same keys, so its push counter stays). A device the copy does not know is opened with no model, holding
the keys and the connection profile itself, with its FID2 title entered. It is idempotent.

With `Gateways:Count` above 0 it also opens the profiles of the simulator's gateways (DCUs) and of the meters behind them, puts
each meter under its gateway and gives it the address the simulated DCU knows it by: its serial as 4 bytes, on network 0
(`SRG0010710001001` is `00989A69`). Only for devices the copy knows, so run `dev-seed.sql` first. An address set by hand
stays as it is, and so does a meter unregistered by hand once the Connector has opened its profile; one unregistered before that
is put under its gateway again.

With `Goldcard:Count` above 0 it also sets up the simulator's Goldcard DCUs, for models and devices the copy knows. The model
`DcuModelName` gets the standard Goldcard DCU, the connection profile **Goldcard LLS** (created when there is none of that name:
client SAP 1, not the default) and the password, once: a model profile that someone has set up or changed is left alone. The
model `MeterModelName` stays Generic. The DCUs and their meters get profiles, and each meter the address the DCU knows it by: the
ASCII bytes of its number, on network 0. As above, an address set by hand stays. `Count` at the top must be above 0 too.

`docker-compose/.files/seed/dev-seed.sql` gives the DeviceManagement devices of the simulated fleet the same ids and, once the `dc`
migrations have run, writes Device Communication's copy rows. SQL cannot write protected keys, so the model profiles are this seed's: run
`dev-seed.sql`, then (re)start the Connector. `docker-compose/reset-dev-data.ps1` does all of it on a new database.
`docker-compose/CLAUDE.md` lists the devices, and which are offline or faulty on purpose.

`appsettings.Development.json` names the fleet of the simulator's own Development file, offline devices included
(`DevelopmentSettingsTests` compares the two), and the FID2 interoperability test keys (Package 1
§17.2):

| Key | Value |
|---|---|
| `Count` | 200 (default 0) |
| `NamePrefix` | `SRG00107` (manufacturer `SRG`, device type 001 single phase, function type 07) |
| `FirstSerial` | 10000001 |
| `Gateways:Count` | 4 (default 0) |
| `Gateways:NamePrefix` | `SRG20007` (device type 200, a gateway) |
| `Gateways:FirstSerial`, `Gateways:MetersPerGateway`, `Gateways:FirstMeterSerial` | 1, 40 (default 5), 10001001; as in `Simulator:Gateways`. The meters' names start with `NamePrefix` above. |
| `Goldcard:Count` | 16 (default 0) |
| `Goldcard:FirstNumber`, `Goldcard:MetersPerGateway`, `Goldcard:FirstMeterNumber`, `Goldcard:Password` | 90000005, 40 (default 3), 175800006421, unset: `12345678`; as in `Simulator:GoldcardGateways` |
| `Goldcard:DcuModelName`, `Goldcard:MeterModelName` | unset: `GC-DCU-100`, `GC-1P-100` |
| `ClientSystemTitle` | `SRGHES01` |
| `EncryptionKeyHex`, `AuthenticationKeyHex`, `MasterKeyHex` | the test keys |
| `ModelNames` | the 7 seeded FID2 models (default `ITF-1P-100`, `ITF-3P-200`, `ITF-DCU-50`; an empty list opens no model profile) |

A malformed value stops start and names the key. Never point a seeded host at a real environment.

## Running it with the simulator

```bash
# The database only
docker compose -f docker-compose/docker-compose.yml up -d sergin.database

# Once, to migrate (Development), then stop it
export Sergin__ConnectionStrings__Database="Host=localhost;Port=5432;Database=Sergin_DB;Username=postgres;Password=<pwd>"
dotnet run --project src/Hosts/Sergin.MeterMinder.Hosts.All

# Terminal 1: the Connector (seeds the FID2 model profiles and the fleet's Ready profiles)
dotnet run --project src/Hosts/Sergin.MeterMinder.Hosts.DeviceCommunication.Connector

# Terminal 2: the simulated fleet (tools/Sergin.MeterMinder.DeviceSimulator, section "Simulator")
dotnet run --project tools/Sergin.MeterMinder.DeviceSimulator
```

Both launch profiles set `DOTNET_ENVIRONMENT=Development`. The simulator keeps each meter's frame counters in
`simulator-state.json` (gitignored). Deleting it simulates brand-new meters, whose counters restart from 0 while the
profiles keep their `HighestPushCounter`: each meter's first pushes are refused as replays (`repeats invocation counter`)
until its counter passes the stored one. Setting new keys on a profile resets its counter.

### Simulated gateways (`Simulator:Gateways`)

| Key | Default | |
|---|---|---|
| `Count` | 0, Development 3 | Gateways, each with one socket and its own identity, clock, serial number and firmware. |
| `FirstSerial` | 1 | The first gateway is `SRG2000700000001`. |
| `MetersPerGateway` | 5, Development 40 | Extra meters behind each gateway. The `Meters` still dial in themselves; with a gateway `Meters:Count` may be 0. |
| `FirstMeterSerial` | 10001001 | |
| `ResponseDelayMilliseconds` | 0 | How long each frame to a meter behind a gateway takes. |
| `SilentMeters` | 0, Development 2 | The first n meters of each gateway never answer. |
| `PushMetersFirst` | false | On each connection the gateway forwards a push of its first meter before its own. |
| `PushMetersDuringReads` | false | It forwards one before each answer about itself. |

The gateway drops, without an answer, a request for an address it does not know or a network id other than 0.

### Simulated Goldcard DCUs (`Simulator:GoldcardGateways`)

| Key | Default | |
|---|---|---|
| `Count` | 0, Development 12 | DCUs, each with one socket. |
| `ConnectorPort` | 4059 | The Goldcard listener, at `Simulator:ConnectorHost`. |
| `FirstNumber` | 90000005 | The first DCU is `GCED90000005`. |
| `MetersPerGateway` | 3, Development 40 | Meters behind each DCU. |
| `FirstMeterNumber` | 175800006421 | |
| `Password` | `12345678` | The vendor document's example. A test value only. |
| `HeartbeatSeconds` | 30 | |
| `ShortLengths` | true | The login and the heartbeat declare fewer bytes than they carry, as in the vendor document. |
| `HeartbeatDuringReads`, `PushDuringReads` | false | Sends one before each answer. |
| `SilentMeters` | 0, Development 2 | The first n meters of each DCU never answer. |
| `ResponseDelayMilliseconds` | 0 | How long each answer takes, except to a sign-in or release. |

Each DCU answers the objects of its vendor document:

- The meter list starts with the meters behind the DCU. A write adds to it or changes it, a delete removes from it. The meters it starts with have no sign-in.
- The topology is always the three nodes of the document's example.
- Stored readings and events are made up for the meters behind the DCU: 12 rows a meter in each buffer.
- A restart closes the connection and the DCU dials again. A log upload is counted and sends nothing. A firmware image is never applied.

The state of these DCUs and their meters is not kept across a restart.

In Docker Compose both start with the rest of the stack (no profile, so Visual Studio's Compose launch finds them):

```bash
docker compose -f docker-compose/docker-compose.yml up --build
```

The simulator keeps its state file on the `simulator-state` volume, so a recreated container carries on from its counters. `docker compose down -v`, or deleting that volume, restarts the counters from 0, and the stored counters must then be cleared too (re-seed after resetting the database, or set new keys on the profiles). The Connector container starts after the app container and restarts on failure until the app has migrated `dc`. It
publishes ports 4056 and 4059 on `127.0.0.1` and sends telemetry to the Aspire dashboard at http://localhost:18888.

## Trying a COSEM request with the simulator

With `Hosts.All`, this host and the simulator running as above:

1. In `Hosts.All` (http://localhost:5002 under `dotnet run`), open Device Management, Devices, a device
   `SRG00107100000nn`, then **COSEM commands** (`/dc/devices/{deviceId}/cosem`). The header says Connected while
   the meter is.
2. Guided tab: pick **Clock — read time** and Send. The current request goes Queued, then Succeeded, with the meter's
   date, deviation and status, and its UTC.
3. **Disconnect control — disconnect** (confirm), then **read output state**: Disconnected. **Reconnect** to undo.
4. **Clock — set to a value**: enter `yyyy-MM-dd HH:mm:ss` and a deviation (−720…+840 minutes, Blue Book sign: UTC =
   local + deviation, so −210 is UTC+03:30), or tick "not specified". A read shows the same value. **Clock — set to HES
   time** puts it back (UTC, deviation 0).
5. Stop the simulator and read again: after `Sergin:Connector:Cosem:UnclaimedSeconds` (30 s) the request is Expired,
   "The meter is not connected."

The simulator keeps each meter's output state, control state and clock offset and deviation in its state file. The rights
are `permission.dc.devices.cosem-read`, `-write` and `-free-form` (the dev user is an administrator). What this host does
with a request: `src/Modules/DeviceCommunication/CLAUDE.md`, "COSEM requests".

## Checks

### Goldcard DCU commands, 2026-12-27

In Docker Compose with the simulator, on the COSEM page of `GCED90000005`:

- Read and wrote the meter list (Send stayed off until the DCU number was typed), read the topology, load profile 1 and the grid events of one meter, restarted the DCU and read it again after it dialled in. The heartbeat was changed on `GCED90000006`.
- The typed meter password was in no table of the database and in no container's log, neither as text nor as hex.
- A firmware list made from the standard's list, without the topology, took the topology out of the tree.
- A FID2 meter and a FID2 gateway kept their rows and commands.

### COSEM requests, 2026-12-13

`dotnet run` (Development) of `Hosts.All` on :5555, this host and the simulator (100 meters), Postgres from Compose, driven
by a headless browser on `SRG0010710000001`. **Passed:** clock read (Succeeded, deviation 0); remote disconnect, output
state Disconnected; reconnect, output state Connected; clock set to `2026-12-14 01:30:00` deviation −210, read back the same
(UTC 22:00:00 the day before); clock set to HES time; with the simulator stopped, a read Expired after 30.0 s, "The meter
is not connected." Each answered request took under 0.1 s at the meter.

### Development seed, 2026-12-06

`dotnet run` (Development) on one Windows 11 machine, Postgres from Compose: Hosts.All once (migrated `dc`), then the
Connector (log: `created the default connection profile "FID2 development"`, `added 100 of 100 Ready device profiles,
SRG0010710000001 to SRG0010710000100`), then the simulator with 100 meters. **Passed:** 100 `read:` log lines,
`Devices online: 100`, `dc.device_profile.highest_push_counter` = 1 and `last_read_at_utc` set on all 100, 100
`dc.device.read.v1` outbox rows, every profile's `created_by` and `modified_by` = `SystemActor.Id`. A second simulator run
with a deleted state file: each meter's push at counter 0 refused as a replay, then read at counter 2.

### Load check, 2026-12-02 (before the module)

100 single-phase meters, `StartupSpreadSeconds=10`: all identified and read 21 seconds after the simulator started,
0 read failures, `Devices online: 100` after 30 minutes; working set Connector 57 MB, simulator 52 MB.

## Known limitations

- After each read, Sergin.Dlms logs `Release request is not completed by device.`: its HLS-GMAC `Release` does not
  accept the RLRE the Gurux-based simulator returns. The association is closed either way and the reads are unaffected.
- The Data Protection key ring is stored unencrypted in the same database as the protected keys: a database dump
  holds both. Encrypting the ring at rest (a certificate or a KMS) is not built.
- Alarm push and profile reads are out of this version. Writes are the operator's COSEM SET and ACTION requests only.
- A COSEM answer in several blocks, or a Data array of more than one element, fails the request.
- **This worker relays no outbox.** It writes `dc.device.read.v1` and `dc.device.firmware-reported.v1` rows in the saves that
  record a read, and `Hosts.All` (same database) relays them to its consumers: DeviceManagement keeps the reported firmware.
  `AddConnectorWorker()` removes `OutboxRelayService`, so the worker cannot mark a row processed with no handler. The
  consequence: the reported firmware reaches DeviceManagement only while `Hosts.All` runs; until then the rows wait in
  `dc.outbox_messages`.
- **Deployment order with gateways.**
  1. `Hosts.All` first. It applies the migrations, and an older one cannot relay a `dc.device.read.v1` with no energy, which a
     gateway's read writes.
  2. Then every Connector.
  3. Stop the last older Connector before a meter is registered under a gateway. An older one knows neither the link nor the
     limit: it takes such a meter for a direct one.
- **Deployment order with device passwords**, also when the Goldcard listener is off: `Hosts.All` first, then every Connector. The
  migration `AddDevicePassword` adds a column that every Connector of this version reads; without it the Connector stops at start.
- **Deployment order.** `Hosts.All` persists ASP.NET Core Data Protection (cookies, antiforgery, and the device keys) to
  `dc.data_protection_keys`. Outside Development the `dc` migration must be applied before `Hosts.All` starts: with the
  table missing every page fails, sign-in included.
