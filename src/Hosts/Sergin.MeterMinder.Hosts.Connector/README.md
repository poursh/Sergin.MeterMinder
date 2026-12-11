# Sergin.MeterMinder.Hosts.Connector

The Connector host: the listener that FAHAM FID2 meters dial into. It composes the Connector module (schema `cn`) with
`AddSerginWorker([new ConnectorModule()], "connector")`, so everything it saves runs as the `connector` system identity
(audit stamps carry `SystemActor.Id`, the same id the outbox relay stamps; the name `connector` is not stored), and adds
the listener with `AddConnectorListener()`. For each meter that connects it:

1. waits for the connectivity push and looks up the **Ready** device profile whose system title the push carries in
   clear; no such profile (unknown, Pending, retired, or keys this host's key ring cannot read) refuses the connection
   (`connector.identification.unknown-title`, `connector.keys.unreadable`). An installation push sent before it is
   logged and skipped;
2. verifies the push's AES-GCM tag with the profile's effective keys (its own, else its device model profile's), checks the title against the name, and accepts the push
   counter only if the profile's `HighestPushCounter` is none yet or below it, saving the new value before going on
   (one conditional `UPDATE`, so a replay is refused even across restarts and between connections);
3. logs in as the management client with the profile's effective connection profile (its own, else its device model profile's, else the default one; client SAP, client system title, security
   policy, response timeout, max PDU size), reads the clock (`0-0:1.0.0.255`), device ID 1 (`0-0:96.1.0.255`) and
   active energy import (`1-0:1.8.0.255`), and records the read on the profile, which writes `cn.device.read.v1` to the
   outbox in the same save;
4. keeps the TCP connection open and counts the meter as online (`connector.devices.online` gauge, meter
   `Sergin.MeterMinder.Connector`).

Settings and keys are read per connection, so an edit on the `/cn/` pages applies on the meter's next dial-in. The keys
are protected with ASP.NET Core Data Protection; the key ring is in `cn.data_protection_keys`, shared with `Hosts.All`.
Module details: `src/Modules/Connector/CLAUDE.md`. Design: `docs/superpowers/specs/2026-12-03-connector-module-design.md`.

## The database

The host needs `Sergin:ConnectionStrings:Database` (environment `Sergin__ConnectionStrings__Database`, or user secrets)
pointing at the same database as `Hosts.All`. **It never migrates**: `Hosts.All` applies the `cn` migrations in
Development. Its first start step is a schema check that stops start with

> The cn schema is missing: start Hosts.All in Development once, or apply the Connector migrations.

when `cn.device_profile` does not exist. `Sergin:Connector:SchemaWaitSeconds` (default 0, Development 120) makes it
wait that long for the migrations first, polling every 2 s; a database that does not exist yet counts as not migrated
yet. That wait is what lets Visual Studio's Compose launch start both hosts at once: under the debugger no restart
policy applies.

## Configuration (`Sergin:Connector`)

| Key | Default | |
|---|---|---|
| `Port` | 4056 | Listener port. |
| `IdentificationTimeoutSeconds` | 10 | A connection with no connectivity push by then is closed. A listener option, not a connection setting: until the push names the meter there are no settings. |
| `ReceiveTimeoutSeconds` | 30 | How long to wait for a meter's reply. An idle connection is never closed for inactivity. |

A bad value stops start and names the key. Keys and the client system title are no longer configuration: they are a
device profile's (or its model profile's) and its connection profile's.

### Development seed (`Sergin:Connector:DevSeed`)

In Development only, and only with `Count` above 0, the host makes sure before the listener opens that a live default
connection profile exists (it creates **FID2 development**: client SAP 1, policy 3, title `ClientSystemTitle`,
when no record is the default); that each copied DeviceManagement model (`cn.device_model`) named in `ModelNames`
(default `ITF-1P-100`, `ITF-3P-200`, the simulator's Iran Transfo models) has a live model profile, FID2, holding the
three keys below as its defaults when it holds none; and that each name `NamePrefix` + serial `FirstSerial` ..
`FirstSerial + Count - 1` (eight digits) has a profile. Each seeded profile names the device id derived from its name
(the first 16 bytes of SHA-256 over the name). A device the copy knows (`cn.device`) is opened on its model and holds no
key or connection profile of its own: it inherits the keys, takes the default connection profile, and its title is
derived from its name, so it is Ready. A profile seeded earlier with its own keys is attached to its model and its keys
are cleared (the same keys, so its push counter stays). A device the copy does not know is opened with no model, holding
the keys and the connection profile itself, with its FID2 title entered. It is idempotent.

`docker-compose/.files/seed/dev-seed.sql` gives the simulator's 100 DeviceManagement devices the same id, spread over
the 4 regions and 12 areas, and, once the `cn` migrations have run, writes the copy rows of the Iran Transfo
manufacturer, its models and those devices. SQL cannot write protected keys, so the model profiles are this seed's: run
`dev-seed.sql`, then (re)start the Connector (or run Sync from Device Management in the UI).

`appsettings.Development.json` matches the simulator's defaults and the FID2 interoperability test keys (Package 1
§17.2):

| Key | Value |
|---|---|
| `Count` | 100 |
| `NamePrefix` | `SRG00107` (manufacturer `SRG`, device type 001 single phase, function type 07) |
| `FirstSerial` | 10000001 |
| `ClientSystemTitle` | `SRGHES01` |
| `EncryptionKeyHex`, `AuthenticationKeyHex`, `MasterKeyHex` | the test keys |
| `ModelNames` | unset: `ITF-1P-100`, `ITF-3P-200` (an empty list opens no model profile) |

A malformed value stops start and names the key. Never point a seeded host at a real environment.

## Running it with the simulator

```bash
# The database only
docker compose -f docker-compose/docker-compose.yml up -d sergin.database

# Once, to migrate (Development), then stop it
export Sergin__ConnectionStrings__Database="Host=localhost;Port=5432;Database=Sergin_DB;Username=postgres;Password=<pwd>"
dotnet run --project src/Hosts/Sergin.MeterMinder.Hosts.All

# Terminal 1: the Connector (seeds FID2 model profiles and 100 Ready profiles)
dotnet run --project src/Hosts/Sergin.MeterMinder.Hosts.Connector

# Terminal 2: 100 simulated meters (tools/Sergin.MeterMinder.DeviceSimulator, section "Simulator")
dotnet run --project tools/Sergin.MeterMinder.DeviceSimulator
```

Both launch profiles set `DOTNET_ENVIRONMENT=Development`. The simulator keeps each meter's frame counters in
`simulator-state.json` (gitignored). Deleting it simulates brand-new meters, whose counters restart from 0 while the
profiles keep their `HighestPushCounter`: each meter's first pushes are refused as replays (`repeats invocation counter`)
until its counter passes the stored one. Setting new keys on a profile resets its counter.

In Docker Compose both start with the rest of the stack (no profile, so Visual Studio's Compose launch finds them):

```bash
docker compose -f docker-compose/docker-compose.yml up --build
```

The simulator keeps its state file on the `simulator-state` volume, so a recreated container carries on from its counters. `docker compose down -v`, or deleting that volume, restarts the counters from 0, and the stored counters must then be cleared too (re-seed after resetting the database, or set new keys on the profiles). The Connector container starts after the app container and restarts on failure until the app has migrated `cn`. It
exposes port 4056 and sends telemetry to the Aspire dashboard at http://localhost:18888.

## Checks

### Development seed, 2026-12-06

`dotnet run` (Development) on one Windows 11 machine, Postgres from Compose: Hosts.All once (migrated `cn`), then the
Connector (log: `created the default connection profile "FID2 development"`, `added 100 of 100 Ready device profiles,
SRG0010710000001 to SRG0010710000100`), then the simulator with 100 meters. **Passed:** 100 `read:` log lines,
`Devices online: 100`, `cn.device_profile.highest_push_counter` = 1 and `last_read_at_utc` set on all 100, 100
`cn.device.read.v1` outbox rows, every profile's `created_by` and `modified_by` = `SystemActor.Id`. A second simulator run
with a deleted state file: each meter's push at counter 0 refused as a replay, then read at counter 2.

### Load check, 2026-12-02 (before the module)

100 single-phase meters, `StartupSpreadSeconds=10`: all identified and read 21 seconds after the simulator started,
0 read failures, `Devices online: 100` after 30 minutes; working set Connector 57 MB, simulator 52 MB.

## Known limitations

- After each read, Sergin.Dlms logs `Release request is not completed by device.`: its HLS-GMAC `Release` does not
  accept the RLRE the Gurux-based simulator returns. The association is closed either way and the reads are unaffected.
- The Data Protection key ring is stored unencrypted in the same database as the protected keys: a database dump
  holds both. Encrypting the ring at rest (a certificate or a KMS) is not built.
- Alarm push, profile reads and every write are out of this version.
- **Known constraint, fix before the first consumer: both hosts run the `cn` outbox relay.** `Hosts.All` and this worker
  both compose `ConnectorModule`, so `AddSerginCore` starts a `cn` `OutboxRelayService` in each, with the in-process
  dispatcher. It has no effect today, because `cn.device.read.v1` has no consumer. Once a module in `Hosts.All` consumes it,
  this worker will claim some of the rows, find no handler and mark them processed: readings are lost silently. Before the
  first consumer exists, the worker must not run the `cn` relay (an `AddSerginWorker` option to skip it, or relaying only
  the worker's own sources), or a broker-backed `IIntegrationEventDispatcher` must be registered.
- **Deployment order.** `Hosts.All` persists ASP.NET Core Data Protection (cookies, antiforgery, and the device keys) to
  `cn.data_protection_keys`. Outside Development the `cn` migration must be applied before `Hosts.All` starts: with the
  table missing every page fails, sign-in included.
