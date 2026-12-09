# Connector module

What the HES knows about each device it talks to. Schema `cn`, routes `/cn/`, permissions `permission.cn.*`
(`settings.read`, `settings.manage`, `devices.read`, `devices.update`, `devices.keys`), its own nav group "Connector".
Projects `Sergin.MeterMinder.Connector.*` under `src/Modules/Connector/`, in this repo (not a submodule). Composed by
`Hosts.All` (the pages, the event consumers, the migrations) and by the worker `Hosts.Connector` (the listener). Design and
what changed while building it: `docs/superpowers/specs/2026-12-03-connector-module-design.md`. Running the listener with
the simulator: `src/Hosts/Sergin.MeterMinder.Hosts.Connector/README.md`.

## Aggregates

- **`ConnectionProfile`** (`ConnectionProfiles/`, routes `/cn/connection-profiles`, permissions
  `permission.cn.connection-profiles.*`; named `ConnectionSettings` in a `ConnectionSettingsAggregate/` folder until
  migration `RenameConnectionSettingsToConnectionProfile`, renamed because a plural-named type cannot follow the plural
  folder convention without its namespace colliding with the type): name, client SAP, client system title (8 ASCII),
  security policy, response timeout, max PDU size, `IsDefault`, and the device models it is the default for
  (`cn.connection_profile_model`, a value list edited on the profile's page). `Audited().SoftDeletable().Versioned()`,
  unscoped. No `IdentificationTimeout`: before the push names the meter there is no profile to read, so it is the listener option `Sergin:Connector:IdentificationTimeoutSeconds`.
  A delete is refused while a live profile uses the record, and clears its model defaults first (a soft delete keeps
  owned rows, and the model's unique index would otherwise hold the model for a record no one sees).
- **`DeviceProfile`** (`DeviceProfiles/`): the DeviceManagement device id, the FID2 logical device name and the system title
  derived from it (the lookup key; each unique among live rows), the connection profile it uses, three keys, `HighestPushCounter`,
  `LastReadAtUtc`. `Status` is derived: Ready with a name and all three keys, else Pending; retired = soft deleted.
  `Audited().SoftDeletable().Versioned()`, unscoped. Routes `/cn/device-profiles`, permissions `permission.cn.devices.*`.
  Named `MeterProfile` (table `cn.meter_profile`, permissions `permission.cn.meters.*`, event `cn.meter.read.v1`) until
  migration `RenameMeterProfileToDeviceProfile`; the Data Protection purpose kept its name, `Sergin.Connector.MeterKeys`,
  so stored keys stay readable (`DeviceKeyProtectionTests.Purpose_KeepsItsOriginalName_SoStoredKeysStayReadable`).

## Things that are easy to break

- **One default, guaranteed by a hand-written constraint.** `ConnectionProfile.MarkDefault` raises
  `ConnectionProfileMadeDefault`; `ClearPreviousDefaultHandler` clears the previous default on the same `DbContext`, so
  both rows change in one save. The guarantee is `ex_connection_profile_one_default`, an `EXCLUDE USING btree
  (is_default WITH =) WHERE (is_default AND deleted_at_utc IS NULL) DEFERRABLE INITIALLY DEFERRED`, checked at commit so
  the order of the two UPDATEs does not matter. EF cannot model it: it is written by hand in `InitialCreate` (a
  `migrationBuilder.Sql`), the model snapshot does not know it, and a re-scaffolded migration would lose it.
  `ConnectionProfileTests.TwoLiveDefaults_AreRefusedAtCommit_ByTheDeferredExclusionConstraint` pins it.
- **The tombstone.** Device events are delivered at least once and unordered, so `dm.device.deleted.v1` can arrive before
  its `dm.device.created.v1`. `DeviceDeletedConsumer` retires the profile and always writes a `cn.retired_device` row
  (`RetiredDevice`, kept for good: device ids are Guid v7, never reused); `DeviceCreatedConsumer` and Open missing open
  nothing for a device that has one (`IDeviceProfileRepository.WithProfileOrRetiredAsync`). Do not purge it.
- **Key protection, and its gap.** The three keys are protected with ASP.NET Core Data Protection, purpose
  `Sergin.Connector.MeterKeys` (`DeviceKeyProtector`, applied by `DeviceKeyConverter` while a row is written and
  materialized). Every host shares application name `Sergin.MeterMinder` and the key ring in `cn.data_protection_keys`
  (`ConnectorDbContext : IDataProtectionKeyContext`), so `Hosts.All` protects and `Hosts.Connector` unprotects. **Known
  gap: the key ring itself is stored unencrypted in the same database**, so a dump of the database holds both the
  protected keys and what unprotects them. Encrypting the ring at rest (a certificate, a KMS) is not built. Raw-SQL
  reads never select key columns; pages show "set"/"not set"; `DeviceKey.ToString` and `SetDeviceKeysCommand.ToString`
  print no bytes. A row whose keys the ring cannot read refuses that meter alone (`connector.keys.unreadable`).
- **The push counter is nullable.** `HighestPushCounter` is `uint?`: null means no push accepted yet, so a new meter's
  first push, which carries 0, is accepted. `SetKeys` with an encryption or authentication key that differs from the
  stored one sets it back to null, since the meter's counter restarts with its keys. The listener accepts a push with one
  conditional UPDATE (`EfDeviceDirectory.TryAcceptPushCounterAsync`: `highest_push_counter IS NULL OR < @counter`), so of
  two connections presenting the same counter exactly one wins. The Compose simulator keeps its counters on the
  `simulator-state` volume; `docker compose down -v`, or deleting that volume, restarts them from 0, and the stored
  counters must then be cleared too (re-seed after resetting the database, or set new keys on the profiles).
- **`SetDeviceKeysCommand` is a transition, not an update.** A generated view takes exactly one `IUpdateCommand` per root
  (`UpdateDeviceProfileCommand`'s edit form), and the keys are write-only, which no generated form draws. The three keys are
  `NotShown` in its configuration, so the type guard sees a transition with only its id; the view hides it, and the
  detail page's Set keys dialog (`SetKeysDialog`) sends it. It requires `devices.keys`, not `devices.update`.
- **`OpenMissingDeviceProfilesCommand` is an `ICreateCommand` with no fields**, typed as a creation over the profiles'
  collection, run inline (not a task). It pages DeviceManagement's device list in process through its Contracts query (so
  only `Hosts.All` can run it) and opens a Pending profile for each device without one. A race with a consumer opening the
  same profile is a retryable conflict (`IConnectorUnitOfWork.TrySaveDeviceProfilesAsync` catches the profile indexes'
  23505), not a 500.

- **Known constraint: both hosts run the `cn` outbox relay.** `Hosts.All` and the `Hosts.Connector` worker both compose
  `ConnectorModule`, so `AddSerginCore` starts a `cn` `OutboxRelayService` in each process, each with the in-process
  dispatcher. Harmless today: `cn.device.read.v1` has no consumer. **Before the first module in `Hosts.All` consumes it**,
  the worker must stop running the `cn` relay (an `AddSerginWorker` option to skip it, or only the worker's own relay
  sources) or a broker-backed `IIntegrationEventDispatcher` must be used; otherwise the worker claims some rows, finds no
  handler and marks them processed, and those readings are lost silently.
- **Deployment: `Hosts.All` depends on `cn.data_protection_keys`.** `DeviceProfileInstallationExtensions` points the host's
  whole Data Protection key ring there, so cookies and antiforgery use it too. Outside Development the `cn` migration must
  be applied before `Hosts.All` starts; with the table missing every page fails, sign-in included.
- **Set keys and stale versions.** Every accepted push bumps `row_version`, so `SetKeysDialog` expects a 412: it reads the
  version again, keeps what was typed and shows a notice, and `DeviceProfileKeysSlot` reloads its context however the dialog
  closes. `SetKeysDialogTests` pins it.

## The listener (`Connector.Infrastructure/Dlms/`)

`AddConnectorListener()` binds `Sergin:Connector` (`Port`, `ReceiveTimeoutSeconds`, `IdentificationTimeoutSeconds`) and
registers, in start order: `ConnectorSchemaCheck` (stops start when `cn.device_profile` is missing: the worker never
migrates), `ConnectorDevSeeder` (Development only, with `Sergin:Connector:DevSeed:Count` above 0), then the
`Sergin.Dlms.Server` service. Both start steps are registered only when no `IDeviceDirectory` was registered before the
call: the loopback tests in `tests/Sergin.MeterMinder.Connector.IntegrationTests` bring an in-memory directory and no
database. `EfDeviceDirectory` (a singleton) opens a scope per call. A read is recorded through the repository, so it is
audit-stamped with the scope's `IUserContext`: under `Hosts.Connector` that is the worker identity, whose id is
`SystemActor.Id` (the outbox relay's too; the name `connector` is not stored), pinned by
`EfDeviceDirectoryTests.RecordRead_UnderTheConnectorWorker_StampsTheSystemActor`. Readings leave as `cn.device.read.v1`
(`DeviceReadTranslator`); nothing consumes them yet.

## Tests

Postgres-backed: `tests/Sergin.MeterMinder.IntegrationTests.All/Connector/`. Loopback, no Docker (listener, simulator,
worker bootstrap): `tests/Sergin.MeterMinder.Connector.IntegrationTests`.
