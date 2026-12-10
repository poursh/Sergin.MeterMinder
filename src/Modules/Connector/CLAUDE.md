# Connector module

What the HES knows about each device it talks to. Schema `cn`, routes `/cn/`, permissions `permission.cn.*`
(`settings.read`, `settings.manage`, `devices.read`, `devices.update`, `devices.keys`, `device-model-profiles.read`,
`device-model-profiles.update`, `device-model-profiles.keys`), its own nav group "Connector".
Projects `Sergin.MeterMinder.Connector.*` under `src/Modules/Connector/`, in this repo (not a submodule). Composed by
`Hosts.All` (the pages, the event consumers, the migrations) and by the worker `Hosts.Connector` (the listener). Design and
what changed while building it: `docs/superpowers/specs/2026-12-03-connector-module-design.md`. Running the listener with
the simulator: `src/Hosts/Sergin.MeterMinder.Hosts.Connector/README.md`.

## Aggregates

- **`ConnectionProfile`** (`ConnectionProfiles/`, routes `/cn/connection-profiles`, permissions
  `permission.cn.connection-profiles.*`; named `ConnectionSettings` in a `ConnectionSettingsAggregate/` folder until
  migration `RenameConnectionSettingsToConnectionProfile`, renamed because a plural-named type cannot follow the plural
  folder convention without its namespace colliding with the type): name, client SAP, client system title (8 ASCII),
  security policy, response timeout, max PDU size and `IsDefault`. `Audited().SoftDeletable().Versioned()`,
  unscoped. No `IdentificationTimeout`: before the push names the meter there is no profile to read, so it is the listener option `Sergin:Connector:IdentificationTimeoutSeconds`.
  A delete is refused while a live device profile or device model profile uses the record. The **default** record is also
  used implicitly, by every live device profile that names no connection profile on a model whose profile names none (or
  with no model profile): while one does, deleting the default and clearing its `IsDefault` are both refused
  (`ConnectionProfileTexts.DefaultInherited`, `IDeviceProfileRepository.AnyInheritingTheDefaultConnectionProfileAsync`), so
  the listener never meets a Ready device with no connection profile. Making another record the default is the way to move
  it.
- **`DeviceModelProfile`** (`DeviceModelProfiles/`, table `cn.device_model_profile`; permissions
  `permission.cn.device-model-profiles.{read,update,keys}`): per DeviceManagement device model, the device standard
  (`generic` or `fid2`), the connection profile its devices take and default keys they inherit. One live record per model;
  `Audited().SoftDeletable().Versioned()`, unscoped. Replaced the model defaults on connection profiles (migration
  `AddDeviceModelProfiles`, which also backfilled the stored status and model id of the device profiles). Opened Generic
  by `dm.device-model.added.v1` (and by Sync for a model with none), removed by `dm.device-model.removed.v1`. Slices:
  Update (standard and connection profile), Set default keys and Clear default key (a transition each, the keys write-only
  and `NotShown`), list, GetOne (versioned) and audit; pages at `/cn/device-model-profiles` (list), `/{id}` (detail with the
  keys slot and `SetDefaultKeysDialog`) and `/{id}/edit`, nav entry "Device model profiles" under the Connector group.
  `Update` and the key changes raise `DeviceModelProfileChanged`, which `FanOutOnDeviceModelProfileChanged` handles in the
  same save (below).
- **`DeviceProfile`** (`DeviceProfiles/`): the DeviceManagement device id, the FID2 logical device name and the system title
  derived from it (the lookup key; each unique among live rows), the device model it is on (`DeviceModelId`, filled when the
  device is opened, on a model move and by Sync), an own connection profile and own keys (all optional: a device inherits
  what it leaves unset), `HighestPushCounter`, `LastReadAtUtc`. `Status` and `PendingReason` are **stored**, not derived in
  SQL: see "Device standards and inheritance"; retired = soft deleted.
  `Audited().SoftDeletable().Versioned()`, unscoped. Routes `/cn/device-profiles`, permissions `permission.cn.devices.*`.
  Named `MeterProfile` (table `cn.meter_profile`, permissions `permission.cn.meters.*`, event `cn.meter.read.v1`) until
  migration `RenameMeterProfileToDeviceProfile`; the Data Protection purpose kept its name, `Sergin.Connector.MeterKeys`,
  so stored keys stay readable (`DeviceKeyProtectionTests.Purpose_KeepsItsOriginalName_SoStoredKeysStayReadable`).
  The list and detail show the device's id text, model and manufacturer from the copy below, and both show what the device
  uses: the effective connection profile with where it comes from, and each key as Own, From model or Not set: both reads `LEFT JOIN`
  `cn.device`, `cn.device_model` and `cn.manufacturer`, so a profile whose device or model the copy lacks is still read,
  with DM's id (`p.device_id::text`) as the text and no model. The list searches the id text, the name, the model and the
  system title, and sorts by id text, model or name; the id text is the list's link column and the detail's title.

## Device standards and inheritance

- **A standard is a rule set, `IDeviceStandard`** (`Domain/DeviceStandards/`, `DeviceStandards` looks one up by its code).
  Two exist and their stored codes are exactly `generic` and `fid2` (`DeviceStandardCode`; the EF converter refuses an
  unknown stored code naming it, it never becomes Generic). `Fid2Standard` is the only home of the FID2 rules: a name of
  the FID2 shape (`LogicalDeviceName.IsValid` as it was) and the system title **derived** from it. `GenericStandard` takes
  1-16 printable ASCII characters (0x20-0x7E) as a name and has no derivation, so its title is entered (8 bytes, hex).
  `LogicalDeviceName` itself is only 1-16 characters; the standard decides whether a name is valid.
- **Effective values.** Connection profile: the device's own, else its model profile's, else the live default connection
  profile. Each key: the device's own, else the model profile's (`DeviceProfile.EffectiveKey`,
  `EffectiveConnectionProfileId`). The device's own value is stored only when someone set it; **Clear key** and **Clear
  connection profile** (`ClearDeviceKeyCommand`, `ClearDeviceConnectionProfileCommand`, transitions, because the generated
  picker cannot unset a chosen value) return a device to inheriting.
- **Readiness is one rule, `DeviceProfileReadiness.Evaluate`, in C# only, never repeated in SQL.** Generic is Ready with a
  name, an entered system title and the three effective keys; FID2 with a name valid for FID2, a derived title that no
  other live profile holds and the three effective keys. Otherwise Pending with a `PendingReason` (`NoName`,
  `NameInvalidForStandard`, `NoSystemTitle`, `SystemTitleInUse`, `KeyMissing`). `ApplyReadiness` stores the status, the
  reason and the title. Every save that changes a profile raises `DeviceProfileChanged`, and
  `ReassessOnDeviceProfileChanged` (`DeviceProfileReassessor`) re-runs the rule in that same save. The reassessment raises
  nothing itself, so it cannot loop. Names are never rewritten by a standard change.
- **A released title frees whoever waits for it, in the same save.** When a profile lets go of a system title (its entered
  title changes, its standard or name gives it another or none, or it is retired by `dm.device.deleted.v1`), every live
  profile Pending `SystemTitleInUse` whose derived title that is gets judged again in the save
  (`DeviceProfileReassessor.ReleaseAsync`; the handler compares the title stored before the save,
  `IDeviceProfileRepository.StoredSystemTitleOf`, with the one the profile now holds). A retired profile's title is cleared
  as it is retired (`DeviceProfile.ReleaseSystemTitle`): the title's unique index covers live rows only, and only a changed
  title makes EF write the retirement before the waiting profile takes the title; without it the save fails with 23505
  when the waiting row is the older one (`DeviceProfileTitleReleaseTests`).
- **Title holders are asked for once per batch.** `DeviceProfileReassessor.ReassessAllAsync` judges many profiles (the
  fan-out, Sync, a model removed) with one `SystemTitleHoldersAsync` query, which answers as the unit of work holds the
  profiles (a tracked profile by its in-memory title, a removed one not at all), and keeps that answer current while it
  settles each profile, so two profiles of one batch never take one title. The single-profile path is a batch of one.
- **Unnamed devices are named when their model derives titles.** The fan-out and Sync give a live profile with no name, on
  a model whose standard derives the title (FID2), the name the standard reads from its device id text in the copy
  (`DeviceProfileNameFiller`, as `DeviceCreatedConsumer` pre-fills a new device), when that name is free; a set name is never
  rewritten (`DeviceProfile.PrefillName` raises nothing, and the batch is judged next).
- **The fan-out.** A model profile's standard, connection profile or default key change raises `DeviceModelProfileChanged`;
  the handler runs the counter rule and `DeviceProfileReassessor` for every live device profile on that model, all in the
  save. A device on an unreadable key (the Data Protection ring cannot decrypt it) is left out and logged
  (`connector.keys.unreadable`, naming the profile id) instead of failing the save; it misses that change's counter reset
  and judging until its keys can be read and the next Sync judges it.
- **The push counter rule.** `HighestPushCounter` becomes null when the **effective** encryption or authentication key
  changes: an own key set to a value different from the effective one, an own encryption or authentication key cleared whose value differs from the model's default (clearing one equal to it changes nothing effective, and the dev seeder relies on that), a model default changed while
  the device inherits it, or a move to a model with other defaults while the device inherits. (`ForgetPushCounterIfInheriting`
  and `SetKeys`/`ClearKey`/`MoveToModel`.)
- **Update validation.** Under a standard that derives the title (FID2) an entered `SystemTitleHex` is refused
  (`SystemTitleDerived`) only when it differs from the stored title: the generated edit form prefills the stored one, and
  an unchanged echo chooses nothing, so it is accepted and ignored. The error code is the property name, `SystemTitleHex`.
  The name is checked against the model's standard. A title another live profile holds is refused.
- **A text key segment may hold digits** after its first letter (`device-standard-code.fid2`): a SharedKernel change
  (`SerginStringKey`, branch `text-keys-allow-digits`) this module needs, so it must be merged before this branch.

## The copy of DeviceManagement's names (`Domain/Devices/`)

The Connector shows a device's id text, model and manufacturer without reading `dm`: it keeps its own copy, written from
DM's integration events. Three plain tables, not aggregates (`Device`, `DeviceModel`, `Manufacturer` in
`Connector.Domain.Devices`, read and written through `IDeviceRepository`; no audit, scope or version), each keyed by DM's
id: `cn.device` (`device_id_text`, `device_model_id`), `cn.device_model` (`name`, `manufacturer_id`, `removed_at_utc`) and
`cn.manufacturer` (`name`), each with `source_occurred_at_utc`. The manufacturer's name has its own row rather than a
copy on every model row, so a rename touches one row. Migration `AddDeviceManagementCopy`.

- **Last writer by source time wins.** Events are delivered at least once and unordered, so each row keeps the
  `OccurredOnUtc` of the event it was last written from and `Apply` takes only a strictly newer one. Every time goes
  through `SourceTime.Of` (truncated to whole microseconds, Postgres' precision), so a time read back compares equal to
  the event it came from. `DeviceCopyWriter` inserts a missing row or applies to the existing one.
  `source_occurred_at_utc` is also the rows' EF concurrency token: a writer that loaded a row which another then wrote or
  dropped is refused at save (a consumer throws and the relay retries; Sync answers `DeviceProfiles.ChangedMeanwhile`),
  so a stale save can neither overwrite a newer event nor move the time back.
- **The events**: `dm.device.created.v1`/`updated.v1` write the device (`DeviceCreatedConsumer` writes it in the same save
  as the profile, so a delivery retried for want of a default connection profile retries the copy too);
  `dm.device.deleted.v1` drops the row, and the `RetiredDevice` tombstone makes a late create or update copy nothing;
  `dm.device-model.added.v1`/`renamed.v1` write the model and, from the name the event carries, its manufacturer;
  `dm.device-model.removed.v1` marks the model removed; `dm.manufacturer.updated.v1` writes the manufacturer, inserting it
  when the copy has not seen it. Consumers are in `Connector.Application/Devices/Events/` and `DeviceProfiles/Events/`.
- **A removed model is a tombstone.** `MarkRemoved` applies whatever its time (a remove is final in DM) and the row is
  kept, so a late add or rename changes nothing and a device still on it shows its name. A remove that overtakes its add
  writes the tombstone named from the remove event. Device rows are dropped instead, since the profile is retired anyway.
- **Sync fills the gaps.** Rows that predate the events, or whose delivery was lost, are filled by Sync from Device
  Management (below), which writes at its own start time and so never overwrites a row an event wrote after it began.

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
  (`RetiredDevice`, kept for good: device ids are Guid v7, never reused); `DeviceCreatedConsumer` and Sync open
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
  stored one sets it back to null (and see the counter rule under "Device standards and inheritance": it follows the
  **effective** key, so a model's change reaches inheriting devices), since the meter's counter restarts with its keys. The listener accepts a push with one
  conditional UPDATE (`EfDeviceDirectory.TryAcceptPushCounterAsync`: `highest_push_counter IS NULL OR < @counter`), so of
  two connections presenting the same counter exactly one wins. The Compose simulator keeps its counters on the
  `simulator-state` volume; `docker compose down -v`, or deleting that volume, restarts them from 0, and the stored
  counters must then be cleared too (re-seed after resetting the database, or set new keys on the profiles).
- **`SetDeviceKeysCommand` is a transition, not an update.** A generated view takes exactly one `IUpdateCommand` per root
  (`UpdateDeviceProfileCommand`'s edit form), and the keys are write-only, which no generated form draws. The three keys are
  `NotShown` in its configuration, so the type guard sees a transition with only its id; the view hides it, and the
  detail page's Set keys dialog (`SetKeysDialog`) sends it. It requires `devices.keys`, not `devices.update`.
- **`SyncFromDeviceManagementCommand` is an `ICreateCommand` with no fields** (Sync from Device Management, page
  `/cn/device-profiles/sync`, `POST /cn/device-profiles/sync`), typed as a creation over the
  profiles' collection, run inline (not a task). It takes its own time first, then pages DeviceManagement's Contracts
  queries in process (so only `Hosts.All` can run it, and the caller needs DM's read permissions): every live model with
  its manufacturer's name (`GetAllDeviceModelsQueryCommand`, unscoped), then the devices in the current scope. It writes
  each into the copy at its own time (a newer row stays; nothing is removed or tombstoned) and opens a Pending profile
  for each listed device without one, all in one save. It answers `(DevicesCopied, ModelsCopied, ProfilesOpened)`. A race
  with a consumer opening a profile or inserting a copied row is a retryable conflict, `DeviceProfiles.ChangedMeanwhile`
  (`IConnectorUnitOfWork.TrySaveSyncAsync` catches 23505 on the profile indexes and on `pk_device`, `pk_device_model`,
  `pk_manufacturer`, compared by equality since `pk_device` is a prefix of the other two), not a 500.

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

`FindReadyAsync` looks a push's system title up among profiles whose **stored** status is Ready, then loads the live model
profile and resolves the effective values: encryption and authentication keys (own, else the model's) and the connection
profile (own, else the model's, else the live default). A missing effective key refuses the meter; no connection profile
anywhere logs `connector.connection-profile.missing` naming the profile id and refuses it; keys the ring cannot read log
`connector.keys.unreadable`.

**The dev seed** (`ConnectorDevSeeder`, Development, `DevSeed:Count` above 0) runs in this order: ensure the default
connection profile; open or switch to FID2 a model profile for each live `cn.device_model` named in `DevSeed:ModelNames`
(default `ITF-1P-100`, `ITF-3P-200`), giving it the test keys when it holds none; save; then for each seeded name, open the
profile on its copy device's model (a device the copy lacks keeps the old fallback: own keys, own connection profile and an
entered title). A device on a model holding the test keys inherits them and the default connection profile and has no title
entered. A profile seeded earlier has its own keys cleared **only where they equal the test keys**, so a key someone set by
hand, and the push counter, survive. It saves twice (model profiles first), or the fan-out would see the device's cleared
keys as a change and forget its counter. `dev-seed.sql` writes the copy rows (`cn.manufacturer`, `cn.device_model`,
`cn.device`) with `ON CONFLICT DO NOTHING`, since the seeder needs them; it cannot write protected keys, so run it first and
then start the Connector.

## Tests

Postgres-backed: `tests/Sergin.MeterMinder.IntegrationTests.All/Connector/` (among them `DeviceStandardTests` and
`DeviceProfileReadinessTests` with no database, `DeviceProfileInheritanceTests`, `DeviceModelProfile{Schema,Migration,Lifecycle,
Command,Page}Tests`). Loopback, no Docker (listener, simulator,
worker bootstrap): `tests/Sergin.MeterMinder.Connector.IntegrationTests`.
