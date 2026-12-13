# Connector module

Schema `cn`, routes `/cn/`, permissions `permission.cn.*`, own nav group "Connector".
What the HES knows about each device it talks to. In this repo, not a submodule.

- `Hosts.All` composes it for the pages, the event consumers and the migrations.
- `Hosts.Connector` composes it for the DLMS listener.
- Design: `docs/superpowers/specs/2026-12-03-connector-module-design.md`.
- Running the listener with the simulator: `src/Hosts/Sergin.MeterMinder.Hosts.Connector/README.md`.

All three aggregates are `Audited().SoftDeletable().Versioned()` and unscoped.

## Aggregates

### ConnectionProfile

`ConnectionProfiles/`, routes `/cn/connection-profiles`.

- Holds: name, client SAP, client system title (8 ASCII), security policy, response timeout, max PDU size, `IsDefault`.
- Delete is refused while a live device profile or model profile uses it.
- The **default** profile is also used implicitly by every device that names none on a model that names none. While any device inherits it, deleting it or clearing `IsDefault` is refused (`ConnectionProfileTexts.DefaultInherited`). To move the default, make another profile the default.
- The identification timeout is a listener option (`Sergin:Connector:IdentificationTimeoutSeconds`), not a profile field. Before the push names the meter there is no profile.

### DeviceModelProfile

`DeviceModelProfiles/`, table `cn.device_model_profile`, pages `/cn/device-model-profiles`.

- One live record per DeviceManagement device model.
- Holds: the device standard (`generic` or `fid2`), the connection profile, and default keys its devices inherit.
- Opened as Generic by `dm.device-model.added.v1` (or by Sync). Removed by `dm.device-model.removed.v1`.
- A change raises `DeviceModelProfileChanged`. The fan-out handler updates the model's devices in the same save (below).

### DeviceProfile

`DeviceProfiles/`, routes `/cn/device-profiles`, permissions `permission.cn.devices.*`.

- Holds: DM device id, FID2 logical device name, system title (the lookup key, unique among live rows), `DeviceModelId`, own connection profile and own keys (optional), `HighestPushCounter`, `LastReadAtUtc`.
- `Status` and `PendingReason` are **stored**, computed by one C# rule (below).
- Retired means soft deleted.
- List and detail show the effective values and where each comes from (Own, From model, Not set).
- They read the id text, model and manufacturer from the copy (below) with `LEFT JOIN`. A profile the copy lacks shows DM's id as text.

## Standards, inheritance, readiness

- **A standard is an `IDeviceStandard`** in `Domain/DeviceStandards/`. Stored codes: exactly `generic` and `fid2`. An unknown stored code fails; it never falls back to Generic.
  - `Fid2Standard`: the name must have the FID2 shape; the system title is **derived** from the name.
  - `GenericStandard`: name of 1-16 printable ASCII characters; the title is entered (8 bytes, hex).
- **Effective values**:
  - Connection profile: own, else the model profile's, else the default.
  - Each key: own, else the model profile's.
  - Clear key and Clear connection profile return a device to inheriting.
- **Readiness is one rule**: `DeviceProfileReadiness.Evaluate`. C# only, never repeated in SQL.
  - Generic is Ready with a name, an entered title and three effective keys.
  - FID2 is Ready with a valid name, a derived title no other live profile holds, and three effective keys.
  - Otherwise Pending with a reason: `NoName`, `NameInvalidForStandard`, `NoSystemTitle`, `SystemTitleInUse`, `KeyMissing`.
  - Every change raises `DeviceProfileChanged`. `ReassessOnDeviceProfileChanged` re-runs the rule in the same save. Reassessment raises nothing, so it cannot loop.
- **A released title frees the waiting profile in the same save.** When a profile gives up a title (change or retirement), profiles Pending `SystemTitleInUse` for that title are judged again (`DeviceProfileReassessor.ReleaseAsync`).
  - A retired profile's title is cleared as it retires (`ReleaseSystemTitle`). Without this, the save fails with 23505 when the waiting row is older.
- **Batches ask once.** `ReassessAllAsync` gets all title holders with one query and keeps the answer current, so two profiles in one batch never take one title.
- **Unnamed FID2 devices are named** by the fan-out and Sync, from the device id text, when the name is free. A set name is never rewritten.
- **The fan-out**: a model profile change re-runs the counter rule and readiness for each live device on the model. A device whose keys cannot be decrypted is skipped and logged (`connector.keys.unreadable`). The save does not fail.
- **The push counter rule**: `HighestPushCounter` becomes null when the **effective** encryption or authentication key changes. That covers: an own key set to a new value, an own key cleared when it differs from the model's, a model default changed while the device inherits, a move to a model with other defaults.
- **Update validation**: under FID2, an entered `SystemTitleHex` is refused (`SystemTitleDerived`) only when it differs from the stored title. The edit form prefills the stored title, so an unchanged echo passes.

## The copy of DeviceManagement's names

The Connector shows device id text, model and manufacturer without reading `dm`. It keeps its own copy from DM's events.

- Tables (`Domain/Devices/`, plain, not aggregates): `cn.device`, `cn.device_model` (with `removed_at_utc`), `cn.manufacturer`. Each keyed by DM's id and each has `source_occurred_at_utc`.
- **Newest source time wins.** Events arrive at least once and unordered. A row takes only a strictly newer event. Times go through `SourceTime.Of` (whole microseconds, as Postgres stores them).
- `source_occurred_at_utc` is also the EF concurrency token. A stale save fails: a consumer retries; a Sync attempt fails with `DeviceProfiles.ChangedMeanwhile`, which the task retries.
- `dm.device.deleted.v1` drops the device row and writes a tombstone, so a late create copies nothing.
- A removed model is kept as a tombstone. A late add or rename changes nothing.
- Sync fills rows that predate the events or were lost.

## Things that are easy to break

- **One default, by a hand-written constraint.** `ex_connection_profile_one_default` is an `EXCLUDE ... DEFERRABLE INITIALLY DEFERRED`, checked at commit. It is a `migrationBuilder.Sql` in `InitialCreate`. The EF snapshot does not know it. A re-scaffolded migration would lose it.
- **Retired device tombstones** (`cn.retired_device`) stay forever. A delete can arrive before its create; the tombstone stops the late create. Do not purge it.
- **Key protection.** Keys are protected with ASP.NET Core Data Protection, purpose `Sergin.Connector.MeterKeys`. Do not rename the purpose: stored keys would become unreadable.
  - Both hosts share application name `Sergin.MeterMinder` and the key ring in `cn.data_protection_keys`.
  - **Known gap**: the key ring is stored unencrypted in the same database.
  - Raw SQL never selects key columns. Pages show "set"/"not set". `ToString` prints no bytes.
- **Push counter is nullable.** Null means no push accepted, so a new meter's first push (counter 0) passes. The listener accepts a push with one conditional UPDATE (`highest_push_counter IS NULL OR < @counter`), so only one of two equal pushes wins.
  - Resetting the simulator's state volume restarts its counters from 0. Clear the stored counters too (reseed, or set new keys).
- **`SetDeviceKeysCommand` is a transition, not an update.** A generated view takes one update per root, and keys are write-only. Its keys are `NotShown`. The Set keys dialog sends it. It requires `devices.keys`.
- **Set keys expects a 412.** Every accepted push bumps `row_version`. The dialog reads the version again and keeps what was typed.
- **`SyncFromDeviceManagementCommand` is a collection task** (`ITaskCommand<DeviceProfile>`, no fields), task name `cn.device-profile.sync-from-device-management`. It is the device profiles list's header action, with Schedule… and Schedules beside it; there is no page and no create route. Sent inline it is refused (`Tasks.MustRunAsTask`).
  - `Schedulable()` (a nightly run catches lost event deliveries) and `InactivityTimeout` 15 minutes: progress is reported per page (models to 20%, devices to 90%), but the one save at the end reports nothing.
  - It runs as the user who started it, in the run's scope, at most once at a time per scope (`Tasks.AlreadyRunning`).
  - It calls DM's Contracts queries in process, so only `Hosts.All` can run it, and the user needs DM's read permissions. A refused query fails the run.
  - It copies all live models, then the devices in the run's scope, and opens a Pending profile for each device without one. One save.
  - A race with a consumer is `DeviceProfiles.ChangedMeanwhile` as an `Unexpected` error, so the task retries it (`Sergin:Tasks` `MaxAttempts`, `RetryIntervalsSeconds`). Any other error is final.
  - A task answers no response: what a run copied and opened is logged (`connector.sync.completed`).
- **The Connector opts into tasks** (`ConnectorDbContext : ITasksDbContext`, `ApplyTasks()`, migration `AddTasks`): the four task tables live in `cn`. `AddTasks` also ensures the `ltree` extension; its `Down` leaves it, since `dm` and `ua` use it.
- **Both hosts run the `cn` outbox relay.** Harmless while nothing consumes `cn.device.read.v1`. Before any module in `Hosts.All` consumes it, stop the worker's `cn` relay or use a broker. Otherwise the worker marks rows processed with no handler and readings are lost.
- **`Hosts.All` needs `cn.data_protection_keys`.** The whole host's Data Protection ring lives there (cookies, antiforgery). Outside Development, apply the `cn` migration before starting `Hosts.All`.

## The listener (`Connector.Infrastructure/Dlms/`)

`AddConnectorListener()` binds `Sergin:Connector` (`Port`, `ReceiveTimeoutSeconds`, `IdentificationTimeoutSeconds`). Start order:

1. `ConnectorSchemaCheck`: stops start when `cn.device_profile` is missing.
2. `ConnectorDevSeeder`: Development only, when `DevSeed:Count` > 0.
3. The `Sergin.Dlms.Server` service.

Steps 1 and 2 are skipped when an `IDeviceDirectory` was registered earlier (the loopback tests bring an in-memory one).

- `EfDeviceDirectory` (singleton) opens a scope per call.
- `FindReadyAsync` finds a push's system title among **stored** Ready profiles, then resolves effective keys and connection profile. Missing key: refused. No connection profile: refused and logged `connector.connection-profile.missing`.
- A read is saved through the repository, stamped with `SystemActor.Id`, and published as `cn.device.read.v1`. Nothing consumes it yet.

### Dev seed

`ConnectorDevSeeder`, in order:

1. Ensure the default connection profile.
2. For each model in `DevSeed:ModelNames` (default `ITF-1P-100`, `ITF-3P-200`), open or switch its model profile to FID2 and give it the test keys if it has none. Save.
3. Open a profile for each seeded name on its device's model. Devices inherit the keys and the default connection profile.
4. On older profiles, clear own keys **only where they equal the test keys**. Hand-set keys and push counters survive. Save.

It saves twice. One save would make the fan-out see cleared keys as a change and forget the counter.
`dev-seed.sql` writes the copy rows first. It cannot write protected keys, so run it, then start the Connector.

## Tests

- Postgres: `tests/Sergin.MeterMinder.IntegrationTests.All/Connector/`. `DeviceStandardTests` and `DeviceProfileReadinessTests` need no database.
- Loopback, no Docker (listener, simulator, worker bootstrap): `tests/Sergin.MeterMinder.Connector.IntegrationTests`.
