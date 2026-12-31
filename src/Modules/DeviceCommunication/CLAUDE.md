# Device Communication module

Schema `dc`, routes `/dc/`, permissions `permission.dc.*`, own nav group "Device Communication".
What the HES knows about each device it talks to. In this repo, not a submodule.
The module was named Connector (schema `cn`) until 2026-12-31. "The Connector" now means the worker host that meters dial into; `ConnectorListener*`, `ConnectorDevSeed*`, `Sergin:Connector` and `DevicePresence.Connector` belong to it. The specs and plans keep the old names.

- `Hosts.All` composes it for the pages, the event consumers and the migrations.
- `Hosts.DeviceCommunication.Connector` composes it for the DLMS listener.
- Design: `docs/superpowers/specs/2026-12-03-connector-module-design.md`.
- Running the listener with the simulator: `src/Hosts/Sergin.MeterMinder.Hosts.DeviceCommunication.Connector/README.md`.

All three aggregates are `Audited().SoftDeletable().Versioned()` and unscoped.
`FirmwareObjectList` (below) is the fourth, `Audited().Versioned()`, hard-deleted and unscoped.

## Aggregates

### ConnectionProfile

`ConnectionProfiles/`, routes `/dc/connection-profiles`.

- Holds: name, client SAP, client system title (8 ASCII), security policy, response timeout, max PDU size, `IsDefault`, `MaxParallelAssociations`, `ClockTimeZone`.
- `MaxParallelAssociations` (1 to 16; a create that omits it gets 1, an update that omits it keeps the stored one) is how many meters behind a gateway may have an association open at once. A device that is no gateway ignores it, and so does a Goldcard DCU, which takes one request at a time.
- `ClockTimeZone` (optional time zone id): with one, "Set to HES time" and the limits of a "By date" read go as the meter's local time, deviation `0x8000`, clock status `0xFF`, the only form IDIS makes every meter take. Without one they go in UTC with deviation 0. Null or blank clears it in an update too: the generated form sends an emptied box as null.
  - `CosemRequestSender` converts as a request leaves. Stored requests stay in UTC, so the history does too. For a direct meter it looks the profile up again, so a corrected zone counts without a reconnect.
  - A meter behind a gateway goes by its own connection profile's zone. A zone the Connector's machine does not know sends nothing.
  - In a zone with daylight saving the repeated autumn hour is ambiguous: the meter goes by its own daylight saving state.
- Delete is refused while a live device profile or model profile uses it, as its own or as a firmware version's override.
- The **default** profile is also used implicitly by every device that names none on a model that names none. While any device inherits it, deleting it or clearing `IsDefault` is refused (`ConnectionProfileTexts.DefaultInherited`). To move the default, make another profile the default.
- The identification timeout is a listener option (`Sergin:Connector:IdentificationTimeoutSeconds`), not a profile field. Before the push names the meter there is no profile.

### DeviceModelProfile

`DeviceModelProfiles/`, table `dc.device_model_profile`, pages `/dc/device-model-profiles`.

- One live record per DeviceManagement device model.
- Holds: the device standard (`generic`, `fid2` or `goldcard-dcu`), the connection profile, default keys and a default password its devices inherit, and firmware overrides (`FirmwareConnections`: one connection profile per firmware version, an owned child table `dc.device_model_profile_firmware_connection`).
- `SetFirmwareConnectionCommand` and `ClearFirmwareConnectionCommand` are transitions on the profile (update right, row version). Set refuses a version that is not a live version of this very model (by the copy). A change raises `DeviceModelProfileChanged`.
- `dm.firmware-version.removed.v1` drops the version's override in the same save.
- Opened as Generic by `dm.device-model.added.v1` (or by Sync). Removed by `dm.device-model.removed.v1`.
- A change raises `DeviceModelProfileChanged`. The fan-out handler updates the model's devices in the same save (below).

### DeviceProfile

`DeviceProfiles/`, routes `/dc/device-profiles`, permissions `permission.dc.devices.*`.

- Holds: DM device id, FID2 logical device name, system title (the lookup key, unique among live rows), `DeviceModelId`, own connection profile, own keys and own password (optional), `ExpectedFirmwareId` (DM's expected firmware, with its own source time), `ReportedFirmware` and `ReportedFirmwareAtUtc` (what the meter answered, see "Reported firmware"), `HighestPushCounter`, `LastReadAtUtc`.
- Under a gateway (DCU): `GatewayDeviceId` (DM's id of the gateway, copied, with its own source time), and the meter's address there, `GatewayNetworkId` (one byte) and `GatewayPhysicalAddress` (1 to 32 bytes, hex to people), which the Connector owns.
  - `SetGatewayAddressCommand` sets both: a transition with the update right, checked again on the device's scope. Refused for a device under no gateway.
  - The address is unique per gateway and network id among live profiles (`ix_device_profile_gateway_address`). The handler turns that index's refusal into the validator's own error, which names the address.
  - Any change of the gateway, unregistering included, clears the address (`ApplyGateway`). The same gateway again keeps it.
  - The gateway may be deleted in DM or have no profile here. Nothing looks it up when the link is written.
- `Status` and `PendingReason` are **stored**, computed by one C# rule (below).
- Retired means soft deleted.
- The list and the Connection panel show the effective values and where each comes from (Own, From firmware, From model, Default). The panel's response also carries `ExpectedFirmwareVersion` and `ExpectedFirmwareCopied` (false while a firmware is expected and its copy has not arrived), `ConnectionProfileFirmwareVersion`, `ReportedFirmware` and `ReportedFirmwareAtUtc`.
- They read the id text, model and manufacturer from the copy (below) with `LEFT JOIN`. A profile the copy lacks shows DM's id as text.

## Panels on DeviceManagement's pages

A profile is shown and edited where its device or model lives. `DeviceCommunicationPanels` (`IDetailPanelConfiguration`) adds a **Connection** panel to DM's device page (`DeviceManagementPanelKeys.Device`, `DeviceConnectionPanel`) and to the model page (`DeviceModel`, `DeviceModelConnectionPanel`). Presentation.Blazor references DM's Application.Contracts for the keys.

- On a gateway the device panel also shows the effective limit and `GatewayAddressList`: its meters with their addresses and status. On a meter under a gateway it shows the gateway and the address. Both set an address with `SetGatewayAddressDialog`, the command's only place in the UI (it is hidden in the generated view).
  - `GatewayDeviceIdText` in the panel's response is DM's answer for the caller, never Device Communication's copy: it is null for a deleted gateway and for one out of reach, and the panel then says "Cannot be seen from here". Only the read by device fills it.
  - `GetGatewayAddressesQueryCommand` asks DM for the gateway's meters the caller reaches, then reads their profiles. It never lists a profile DM did not name.
  - The dialog reads the profile again after a refusal no field explains. When the meter's gateway changed meanwhile, it closes unsaved: the address was typed for the other gateway.
- The panel reads by DM's id: `GetDeviceProfileByDeviceIdQueryCommand`, `GetDeviceModelProfileByModelIdQueryCommand`. Errors: `DeviceProfiles.NotOpened`, `DeviceProfiles.NotPermittedOnScope`, `DeviceModelProfiles.NotOpened`. NotOpened shows a "not opened yet" text with Reload; NotPermittedOnScope shows a text; a user with read on no scope sees no panel.
- Actions: Edit connection, Set keys, Clear key, Clear connection profile and History (a dialog). Each shows only with its right on the current scope. The panel holds the version it read and reads again after every write.
- **Model panel, "Connection profile per firmware"**: a `MudPaper` section under the model's settings, one row per **live** copy of a version of that model (`DeviceModelConnectionResponse.Firmwares`: version, the connection profile the model profile names for it, or "From model"). Set, Change and Clear need the model profile update right (any scope, the profile is global) and are sent at the version the panel read. `SetFirmwareConnectionDialog` picks the connection profile and keeps the pick on a 412 (it reads the version again and says so). A removed version (tombstone) is not listed, so its override can no longer be edited here; the removal consumer already drops it.
- **Device panel, Firmware strip**: a `MudPaper` section with the **expected** firmware (its text, "None expected", or a "Not copied yet" chip while its copy has not arrived), the **reported** text with its read time ("Not read yet" before any read) and **Read now**. The connection profile's source reads "From firmware {version}" (`DeviceProfileUiTexts.FromFirmware`, a placeholder text; the version is `ConnectionProfileFirmwareVersion`). The reported text is display only; it never picks a connection profile.
- **Read now** shows only with `DeviceProfilePermissions.CosemRead` on the device's scope (`permission.dc.devices.cosem-read`). The panel starts `ReadDeviceFirmwareCommand` through `StartTaskAsync` (the id travels in the target), polls the run's item (`GetTaskRunItemsQuery`, 1 second, at most 75 seconds) until it is final, says why in a snackbar when it did not succeed (`Cosem.NotConnected` for a meter that is not connected), and reads the profile again. An unchanged text still moves the read time here but publishes nothing, so DeviceManagement keeps the time of the last change.
- After the first Connector start, run `dev-seed.sql` again (`reset-dev-data.ps1` does) or Sync: profiles opened before the copies existed have no expected firmware until one of them runs.
- **The device profile scope check**: device profiles are unscoped, so the pipeline passes any scope. `Update`, `SetKeys`, `ClearKey`, `SetPassword`, `ClearPassword`, `ClearConnectionProfile` and `SetGatewayAddress` validators, and the by-id, by-device and audit read handlers, check the right again on the **device's scope** (reached through DM) and refuse with `DeviceProfiles.NotPermittedOnScope`.
- **List links**: `/dc/device-profiles?firmware={guid}` opens the list filtered to the profiles expecting that firmware version, and `&differs=true` keeps those whose object list differs (`DeviceProfileListLink`, which builds the link and the filters; `DeviceProfileListPage` hands them to the generated list as `InitialFilters`). `firmware` is read as text: one that is not a Guid is ignored and the whole list shows; a Guid with no live version is sent, with the id as its chip, so no rows show. The firmware filter's options come from `GetFirmwareVersionOptionsQueryCommand` (read right, live copies by model then version). Blazor keeps `DeviceProfileListPage` for a navigation to the same route (the menu entry, a link to another firmware), so it works the filters out again when `firmware` or `differs` change and rebuilds the list with them (`@key` on a generation counter); a render with the same values leaves the list, and any filter the person removed, alone.
- **The firmware object list page** (`FirmwareObjectLists/`): `/dc/firmware-versions/{id}/objects`, the id being DeviceManagement's id of the version (the list's id). Header (model, version, source, last change), the counts as links built by `DeviceProfileListLink`, then a `MudTable` of the objects (class id and name, OBIS, version; a filter box; the list is already sorted by class then OBIS). The reader needs `permission.dc.device-model-profiles.read`; Add object, Change version, Remove, Clear list, Delete list, Create list and Create from the standard's list (shown when the standard lists objects) need `permission.dc.firmware-object-lists.update` on any scope. One dialog (`FirmwareObjectDialog`) serves Add and Change version and keeps what was typed on a refusal, as `SetFirmwareConnectionDialog` does; an empty Class or Version is refused under its field and nothing is sent. Every edit is sent at the version the page read, then the page reads again however it ended. The model page's firmware table has an Object list column (`FirmwareConnectionItem.ObjectCount` and `ObjectListSource`; Open, or Create for a holder of the update right, both linking here) and the device panel's firmware strip an Object list chip (`Color.Success` Matches, `Color.Warning` Differs, neutral otherwise) that links to the COSEM page only with `permission.dc.devices.cosem-read`.
- **Redirects**: `DeviceProfileDetailPage` serves `/dc/device-profiles/{id}` and `/edit`; `DeviceModelProfileDetailPage` the model equivalents. They redirect (`replace: true`, a 302 on prerender) to `/dm/devices/{DeviceId}` or `/dm/manufacturers/{ManufacturerId}/models/{DeviceModelId}`. A profile not found shows the problem panel, no redirect. A model profile whose `dc.device_model` row is missing (no manufacturer id) goes to `/dc/device-model-profiles?model-unknown=true`; the list shows `ModelUnknown` as an alert (a snackbar would not survive).
- The routes stay declared in the view configurations: the list rows link to the detail route and `AggregateViewGuard` needs a routable component for every declared route (the edit route also needs the update form). The keys slots (`DeviceProfileKeysSlot`, `DeviceModelProfileKeysSlot`) are gone; their open and clear logic lives only in the panels.

## Standards, inheritance, readiness

- **A standard is an `IDeviceStandard`**. `GenericStandard` is in `Domain/DeviceStandards/`. Every other one is in an integration assembly, one per manufacturer or national standard, under `Integrations/`: `Integrations.Fid2` and `Integrations.Goldcard`.
  - Its code is a text value, `DeviceStandardCode` (lower-case words joined by dashes), stored in `dc.device_model_profile.standard`. Core code names only `Generic`; the others are `Fid2Standard.StandardCode` and `GoldcardDcuStandard.StandardCode`.
  - `DeviceStandardRegistry` (singleton) holds the loaded ones, found by reading the assemblies in `DeviceCommunicationIntegrations.Assemblies`. Inject it. `GetOrGeneric(null)` is Generic. An unknown code throws and is named; it never falls back to Generic.
  - Two standards with one code, or one that cannot be created, stop start.
  - `DeviceStandardsCheck` runs at start in both hosts. It stops start when a loaded standard has no name text or names an undeclared help text, or when a live model profile stores a code that is not loaded. A database it cannot read is a warning only.
  - The name a person sees is the text under `IDeviceStandard.NameKey`: `TextCatalog.NameOf(standard)`.
  - The help texts of the edit dialogs are the standard's own: `DescriptionKey` (`TextCatalog.DescriptionOf`, under the standard picked in the model's dialog) and `LogicalNameHintKey` (`TextCatalog.LogicalNameHintOf`, under the name in the device's dialog). Each may be null. Shared texts name no manufacturer or national standard.
  - `Fid2Standard`: the name must have the FID2 shape; the system title is **derived** from the name.
  - `GenericStandard`: name of 1-16 printable ASCII characters; the title is entered (8 bytes, hex).
  - `GoldcardDcuStandard`: the name is the DCU number, 1-16 printable ASCII characters. It signs in with a password and has no use for keys or a title. Only a gateway model can take it.
- **Add a manufacturer**:
  1. Add the project `Integrations/Sergin.MeterMinder.DeviceCommunication.Integrations.<Name>`. It references `.Domain` and `.Application.Configurations`, never another integration. One with a listener of its own references `.Infrastructure` too (see "A listener of an integration").
  2. Add a public `IDeviceStandard` class with a parameterless constructor and a static `StandardCode`.
  3. Declare its name with `DeviceStandardTexts.Category.Text(...)`, point `NameKey` at that key, and do the same for `DescriptionKey` and `LogicalNameHintKey` (or return null). Add the keys to `catalog-keys.txt` and their Persian rows to `dev-seed.sql`.
  4. Reference the project from `Sergin.MeterMinder.DeviceCommunication` and add its assembly to `DeviceCommunicationIntegrations.Assemblies`.
  5. Add the project to `Sergin.MeterMinder.slnx`, under `/src/Modules/DeviceCommunication/Integrations/`.
- **Effective values**:
  - Connection profile: own, else the model's override for the device's expected firmware, else the model profile's, else the default. One C# rule, `DeviceProfile.ResolveConnection(model, expectedFirmwareCopy)`, used by the listener (`EfDeviceDirectory`) and `CosemLimitsReader`; the SQL of `DeviceProfileQueryRepository` (`EffectiveJoins`) mirrors it, and `FirmwareConnectionTests` asserts the three agree. An expected firmware with no live copy (not arrived, or removed) counts as none, so the device falls through to the model. The firmware a meter reports is never read here.
  - Each key, and the password: own, else the model profile's.
  - Clear key and Clear connection profile return a device to inheriting.
- **Readiness is one rule**: `DeviceProfileReadiness.Evaluate`. C# only, never repeated in SQL.
  - Generic is Ready with a name, an entered title and three effective keys.
  - FID2 is Ready with a valid name, a derived title no other live profile holds, and three effective keys.
  - A Goldcard DCU is Ready with a valid name and an effective password.
  - A meter under a Goldcard DCU is Ready with a valid name and its address there. The DCU signs in for it, so it needs no keys and no title.
  - Otherwise Pending with a reason: `NoName`, `NameInvalidForStandard`, `NoSystemTitle`, `SystemTitleInUse`, `KeyMissing`, `PasswordMissing`, `NoGatewayAddress`.
  - `NoGatewayAddress` is the last check, for FID2 and Generic: a meter under a gateway with no address there.
  - Every change raises `DeviceProfileChanged`. `ReassessOnDeviceProfileChanged` re-runs the rule in the same save. Reassessment raises nothing, so it cannot loop.
- **A released title frees the waiting profile in the same save.** When a profile gives up a title (change or retirement), profiles Pending `SystemTitleInUse` for that title are judged again (`DeviceProfileReassessor.ReleaseAsync`).
  - A retired profile's title is cleared as it retires (`ReleaseSystemTitle`). Without this, the save fails with 23505 when the waiting row is older.
- **Batches ask once.** `ReassessAllAsync` gets all title holders with one query and keeps the answer current, so two profiles in one batch never take one title.
- **Unnamed FID2 devices are named** by the fan-out and Sync, from the device id text, when the name is free. A set name is never rewritten.
- **The fan-out**: a model profile change re-runs the counter rule and readiness for each live device on the model. A device whose keys cannot be decrypted is skipped and logged (`device-communication.keys.unreadable`). The save does not fail.
- **The push counter rule**: `HighestPushCounter` becomes null when the **effective** encryption or authentication key changes. That covers: an own key set to a new value, an own key cleared when it differs from the model's, a model default changed while the device inherits, a move to a model with other defaults.
- **Update validation**: under FID2, an entered `SystemTitleHex` is refused (`SystemTitleDerived`) only when it differs from the stored title. The edit form prefills the stored title, so an unchanged echo passes.

## The copy of DeviceManagement's names

The module shows device id text, model and manufacturer without reading `dm`. It keeps its own copy from DM's events.

- Tables (`Domain/Devices/`, plain, not aggregates): `dc.device`, `dc.device_model` (with `removed_at_utc`), `dc.firmware_version` (model id, version text, `removed_at_utc`), `dc.manufacturer`. Each keyed by DM's id and each has `source_occurred_at_utc`.
- The expected firmware lives on the device profile (`expected_firmware_id`, `expected_firmware_source_at_utc`, the concurrency token), written by the device created/updated events, `dm.device.expected-firmware-set.v1` and Sync, each only when strictly newer. A set event for a device with no live profile is dropped; the nightly Sync catches it up.
- The link to a gateway lives on the device profile in the same way (`gateway_device_id`, `gateway_source_at_utc`, a concurrency token), written by `dm.device.gateway-set.v1` and Sync. Sync reads the list item's `GatewayId`, never `GatewayDeviceId`: that text is null also for a deleted or hidden gateway.
- `dc.device_model.kind` (`meter` or `gateway`, the Connector's own `DeviceKind`) comes from the added event and Sync. An unknown text is an error. A kind never changes in DM, so it is taken whatever the source time: a rename that overtook the add opens the row as a meter.
- **Newest source time wins.** Events arrive at least once and unordered. A row takes only a strictly newer event. Times go through `SourceTime.Of` (whole microseconds, as Postgres stores them).
- `source_occurred_at_utc` is also the EF concurrency token. A stale save fails: a consumer retries; a Sync attempt fails with `DeviceProfiles.ChangedMeanwhile`, which the task retries.
- `dm.device.deleted.v1` drops the device row and writes a tombstone, so a late create copies nothing.
- A removed model is kept as a tombstone. A late add or rename changes nothing.
- Sync fills rows that predate the events or were lost.

## Things that are easy to break

- **One default, by a hand-written constraint.** `ex_connection_profile_one_default` is an `EXCLUDE ... DEFERRABLE INITIALLY DEFERRED`, checked at commit. It is a `migrationBuilder.Sql` in `InitialCreate`. The EF snapshot does not know it. A re-scaffolded migration would lose it.
- **Retired device tombstones** (`dc.retired_device`) stay forever. A delete can arrive before its create; the tombstone stops the late create. Do not purge it.
- **Key protection.** Keys are protected with ASP.NET Core Data Protection, purpose `Sergin.DeviceCommunication.MeterKeys`. Do not rename the purpose: stored keys would become unreadable.
  - Both hosts share application name `Sergin.MeterMinder` and the key ring in `dc.data_protection_keys`.
  - **Known gap**: the key ring is stored unencrypted in the same database.
  - Raw SQL never selects key columns. Pages show "set"/"not set". `ToString` prints no bytes.
- **Push counter is nullable.** Null means no push accepted, so a new meter's first push (counter 0) passes. The listener accepts a push with one conditional UPDATE (`highest_push_counter IS NULL OR < @counter`), so only one of two equal pushes wins.
  - Resetting the simulator's state volume restarts its counters from 0. Clear the stored counters too (reseed, or set new keys).
- **`SetDeviceKeysCommand` is a transition, not an update.** A generated view takes one update per root, and keys are write-only. Its keys are `NotShown`. The panel's Set keys dialog sends it. It requires `devices.keys`.
- **Set keys expects a 412.** Every accepted push bumps `row_version`. The dialog reads the version again and keeps what was typed.
- **`SyncFromDeviceManagementCommand` is a collection task** (`ITaskCommand<DeviceProfile>`, no fields), task name `dc.device-profile.sync-from-device-management`. It is the device profiles list's header action, with Schedule… and Schedules beside it; there is no page and no create route. Sent inline it is refused (`Tasks.MustRunAsTask`).
  - `Schedulable()` (a nightly run catches lost event deliveries) and `InactivityTimeout` 15 minutes: progress is reported per page (models 0 to 15%, firmware versions 15 to 20%, devices 20 to 90%; it never goes backwards), but the one save at the end reports nothing.
  - It runs as the user who started it, in the run's scope, at most once at a time per scope (`Tasks.AlreadyRunning`).
  - It calls DM's Contracts queries in process, so only `Hosts.All` can run it, and the user needs DM's read permissions. A refused query fails the run.
  - It copies all live models, then all live firmware versions (DM's `GetAllFirmwareVersionsQueryCommand`, read right), then the devices in the run's scope (with their expected firmware), and opens a Pending profile for each device without one. One save.
  - A race with a consumer is `DeviceProfiles.ChangedMeanwhile` as an `Unexpected` error, so the task retries it (`Sergin:Tasks` `MaxAttempts`, `RetryIntervalsSeconds`). Any other error is final.
  - A task answers no response: what a run copied and opened is logged (`device-communication.sync.completed`).
- **The module opts into tasks** (`DeviceCommunicationDbContext : ITasksDbContext`, `ApplyTasks()`, migration `AddTasks`): the four task tables live in `dc`. `AddTasks` also ensures the `ltree` extension; its `Down` leaves it, since `dm` and `ua` use it.
  - **Only `Hosts.All` runs the tasks.** `Hosts.DeviceCommunication.Connector` composes the module through `AddConnectorWorker()`, which removes the three task hosted services `AddSerginCore` adds (trigger rebuild, purge, run item recovery). Without that the worker refuses start ("no ITaskEngine is registered"), and the recovery would hand `dc` run items to a host that cannot run them.
- **Only `Hosts.All` relays the `dc` outbox.** The worker writes outbox rows in the saves that raise events (`dc.device.read.v1`, `dc.device.firmware-reported.v1`) and relays none: `AddConnectorWorker()` removes `OutboxRelayService`, as it removes the task services. `Hosts.All` composes `DeviceCommunicationModule` too, so its relay reads the same `dc.outbox_messages` and delivers to DM's consumer; the reported firmware reaches DM only while `Hosts.All` runs, and readings wait in the outbox meanwhile. A relay in the worker would mark rows processed with no handler. The worker also names `DeviceFirmwareReportedIntegrationEvent` to its event registry (`TypesIntegrationEventSource`): that record lives in DM's Contracts, a module the worker does not compose, and without it the outbox row cannot be written. Do not add the same source in `Hosts.All`: a duplicate name stops its start. The outbox purge also runs in `Hosts.All` only.
- **`Hosts.All` needs `dc.data_protection_keys`.** The whole host's Data Protection ring lives there (cookies, antiforgery). Outside Development, apply the `dc` migration before starting `Hosts.All`.

## The listener (`DeviceCommunication.Infrastructure/Dlms/`)

`AddConnectorListener()` binds `Sergin:Connector` (`Port`, `ReceiveTimeoutSeconds`, `IdentificationTimeoutSeconds`, `GatewayMeterReadAgeHours`, `GatewayMeterCheckMinutes`) and opens the meters' listener. An integration's own listener is added in the callback: `AddConnectorListener(listeners => listeners.AddGoldcard())`. Start order:

1. `ConnectorSchemaCheck`: stops start when `dc.device_profile` or its `password` column is missing.
2. `DeviceStandardsCheck`: stops start when a stored device standard is not loaded. The module registers it too; `AddConnectorWorker` removes that one, so it runs once, after the schema is there.
3. `ConnectorDevSeeder`: Development only, when `DevSeed:Count` > 0. It needs the FID2 standard, and the Goldcard one with `DevSeed:Goldcard`.
4. The `Sergin.Dlms.Server` service.

Steps 1 to 3 are skipped when an `IDeviceDirectory` was registered earlier (the loopback tests bring an in-memory one).

- `EfDeviceDirectory` (singleton) opens a scope per call.
- `FindReadyAsync` finds a push's system title among **stored** Ready profiles, then resolves effective keys and connection profile. Missing key: refused. No connection profile: refused and logged `device-communication.connection-profile.missing`.
- `FindByProfileAsync` answers by the profile id with the same rules. `DeviceEndpoint.Route` says how to reach a meter under a gateway: the gateway's logical device name, the network id and the address. When the gateway is deleted or has no live profile here, the route stays with an empty name (`IsGatewayKnown` false), so the meter is never taken for a direct one.
- **A push must carry the name of the profile its title found.** The listener does not check the shape of a name or whether the title follows from it: that is the standard's rule, applied when the profile becomes Ready. So a Generic device with any name and title is identified.
- **A push of a device under a gateway never identifies a connection.** `ConnectivityPushIdentifierProvider` skips it, Ready or Pending (`IsBehindGatewayAsync`), without verifying it or storing its counter (`device-communication.identification.behind-gateway`), and waits for the next push within the same deadline. So a registered meter that dials in itself is closed at the timeout.
- `MeterReader` holds the reading steps and takes the device's `MeterSessions` lock itself. For a meter with a route, pass it the **gateway's** connection: it opens the meter's view (`OpenGatewayView`). `FirstContactReader` only registers the connection and calls it.
- A read is saved through the repository, stamped with `SystemActor.Id`, and published as `dc.device.read.v1`. Nothing consumes it yet. Its energy is null for a gateway (by the kind of its model's copy), never zero. A `Hosts.All` older than that cannot relay such a row, so update it before the Connector.
- `RecordFirmwareAsync(profileId, raw, readAtUtc)` records the firmware text (see "Reported firmware"); `DeviceEndpoint.FirmwareObis` is the standard's code, resolved with the keys.

### A listener of an integration

A device that identifies itself in another way than a push needs a listener of its own. It lives in the integration's project:

1. Reference `.Infrastructure` from the project. `Sergin.Dlms` comes through it.
2. Write an `IDeviceIdentifierProvider`. It finds the profile through `IDeviceDirectory`, and calls `IdentifiedDevices.Remember` before it returns the logical device name.
3. Write an options class under `Sergin:Connector:<Name>` with a validator, off by default. Its port must differ from the other listeners' ports.
4. Write an extension of `ConnectorListenerBuilder` that binds the options with `ValidateOnStart` and calls `AddListener<TIdentifier>`.
5. Call it in `Program.cs` of `Hosts.DeviceCommunication.Connector`. A listener that no host adds opens no port, whatever its settings say, and nothing warns about it.

`GoldcardListenerExtensions.AddGoldcard` is the example.

### The Goldcard listener

It is in `Integrations.Goldcard`. A Goldcard DCU dials a listener of its own: `Sergin:Connector:Goldcard` (`Enabled` false, `ListenAddress`, `Port` 4059). It is a second `AddServer` in the same process, so what comes after identification is shared. Usage and security: the host's README. Design: `docs/superpowers/specs/2026-12-25-goldcard-dcu-listener-design.md`.

- **Identifier**: `GoldcardLoginIdentifierProvider`. The first frame must be a login, and its DCU number the name of a Ready profile that signs in with a password (`FindReadyByNameAsync`). Anything else is refused without an answer. A login proves nothing.
- **Link**: `GoldcardLink` handles the frames nobody asked for, until the connection closes. It answers heartbeats and repeated logins, also while a request runs. Another DCU number closes the connection.
- **Pushes are dropped and not confirmed**, because nothing here stores them. The first one of a connection is logged (`device-communication.goldcard.push-dropped`), never its content.
- **One sign-in for the DCU and its meters** (LLS, not encrypted), so one request at a time per DCU: its limit is always 1. A request to a meter signs in at the DCU, with the DCU's password and client SAP, and only the request itself has the meter's prefix. The sign-in is released after a failed request too (`ReleaseAfterFailure`, set for every endpoint with a password).
- **Client SAP 1 is assumed.** `SkipToNextFrame` looks for frames from source 1 to destination 1, so another SAP on the DCU's connection profile does not work.
- **Late answers**: the DCU's answers have no prefix. So the operator's requests to the DCU carry changing invoke ids too (`GatewayInvokeIds`; the DCU's first read uses `C1`, which those never use), and the library's `MatchAnswers` gives a request only a frame that can be its answer. A DCU must echo the invoke id. One that does not lets its requests time out.
- **Short lengths**: a login or heartbeat may declare fewer bytes than it carries. The library's `SkipToNextFrame` drops the rest.
- `MatchAnswers` and `SkipToNextFrame` are on for this listener only. Leave them off for `meters`.
- **The endpoint is read again for each request** (`ConnectorDeviceConfigurationProvider`), so a corrected password works without a reconnect.
- **The sign-in and the release wait at most `ReceiveTimeoutSeconds`**, also for a meter whose connection profile allows a longer response timeout.
- After the first read the DCU's object list is not read: the vendor's document names no such object.

### Who is connected

`dc.device_presence` (`Dlms/Presence/`): one row per device profile whose own socket is open, so the pages can show it. A sign only: requests are routed by `OnlineDevices`.

- `DevicePresenceWriter` (registered by `AddConnectorListener()`, so never in `Hosts.All`) renews the rows at start, when a device connects (at once, but renewals are at least 1 s apart, as each writes every row) and every 15 s, and clears them on stop (3 s at most). A failing or hanging store is logged and disturbs nothing else.
- A device is connected while `last_seen_at_utc` is less than 45 s old on the **database's** clock. A new query over the table needs that condition (`PresenceJoins` in `DeviceProfileQueryRepository`).
- **The newest connection wins.** A device that dialled another Connector leaves its old socket open for up to two minutes: the old Connector neither deletes nor takes over the row, and `DevicePresenceStore` remembers the connection that lost, so it does not come back after the winner hangs up. Start times are sent as ages, measured with a `Stopwatch` timestamp taken when the device connects. So a host's clock changes nothing, neither when it is wrong nor when it is set while a device is connected.
- Two renewals can deadlock (the upsert locks in id order, the delete in no order). The store tries once more after SQLSTATE 40P01.
- No foreign key and nothing on the profile: a renewal never moves its row version. A retired profile gets no row, and readers join live profiles only.
- The Connection panel reads it with the record and the COSEM page's header on its own, then both read it alone every 15 s (`GetDevicePresenceQueryCommand`; the texts and the poll are `DevicePresenceSign`'s). A refused poll (`Forbidden`, `NotFound`) clears the sign; any other failure keeps the last state. A meter under a gateway shows its gateway's state; a reader who may not see the gateway gets none (`GatewayConnected` null), and the read by id never tells it.
- A Connector on a database without the table logs a warning every 15 s and works otherwise. The deploy order is in the host's README.

### Reported firmware

- **Which object**: class 1, attribute 2, `IDeviceStandard.FirmwareObis` (`1-0:0.2.0.255` for FID2 and Generic, `0-0:96.1.9.255` for a Goldcard DCU).
- **On every accepted connection** `MeterReader` reads it in a **second association, after** clock, serial and energy are read and recorded. Its own step `read-firmware`: a meter that refuses or lacks the object, or an answer that is not an octet or visible string, is logged and shown in `OnlineDevices.Failures` at that step, and the first read stands. Nothing about firmware is stored then.
- **`DeviceProfile.ReportFirmware(raw, readAtUtc)`** trims spaces and NULs from both ends, cuts at 200 characters, and always moves `ReportedFirmwareAtUtc`. It raises `DeviceFirmwareReportedDomainEvent` only when the text is new or differs, so a meter that connects every few minutes publishes once. The translator maps it to DM's `DeviceFirmwareReportedIntegrationEvent` (`dc.device.firmware-reported.v1`; `DeviceId` is DM's id). A text with nothing in it is no answer and changes nothing.
- **Read now** is `ReadDeviceFirmwareCommand` (`dc.device-profile.read-device-firmware`, `cosem-read`, one unfinished run per profile, not schedulable; the shared `CosemRequestCheck` rules). It queues the Get through the COSEM request path, waits, parses the stored `result_xml`, and calls `ReportFirmware` in one save. An unconnected meter fails with `Cosem.NotConnected`. An unchanged text moves the read time on the profile and **publishes nothing**, so DM's read time is the time of the last change (the spec's "published only when the text changes").
- The firmware a meter reports never picks the connection profile (the expected firmware does).

### Dev seed

`ConnectorDevSeeder`, in order:

1. Ensure the default connection profile.
2. For each model in `DevSeed:ModelNames` (Development: the 7 seeded FID2 models), open or switch its model profile to FID2 and give it the test keys if it has none. Save.
3. Open a profile for each seeded name on its device's model. Devices inherit the keys and the default connection profile.
4. On older profiles, clear own keys **only where they equal the test keys**. Hand-set keys and push counters survive.
5. Open the profiles of `DevSeed:Gateways` (the DCU and the meters behind it), only for devices the copy knows. Save.
6. Put each of these meters under its DCU, unless DeviceManagement already said something about its gateway, and give it its address (the serial, 4 bytes, network 0) when it has none and no other meter holds it. An address set by hand stays. A meter unregistered by hand stays so only once the Connector has opened its profile: a profile that the seed itself opens knows nothing of its gateway yet, so the seed links it again. Save.
7. With `DevSeed:Goldcard`: set up the model profile of `GC-DCU-100` (standard, the connection profile "Goldcard LLS", the password), only while it is missing or still as Sync opens it (never modified, `modified_at_utc` null). What someone changes or clears there stays. The meter model `GC-1P-100` stays Generic. Then open the profiles of the DCU and its meters as in steps 5 and 6; a meter's address is the ASCII bytes of its number.
8. With `DevSeed:LocalTime` (it runs right after step 5): create the connection profile "FID2 local time" with a `ClockTimeZone` and give it to those direct meters, the simulator's demanding ones. Once: while a profile of that name is live, nothing is touched.

The first two saves are two on purpose. One save would make the fan-out see cleared keys as a change and forget the counter.
It writes no firmware data (DM's tables are not its to write): `dev-seed.sql` adds versions `1.0.0` and `1.1.0` to the models, expects `1.0.0` on the simulator's FID2 devices, and writes their `dc` copies. A profile the DevSeed opens after the script has no expected firmware yet: run the script again after the first Connector start, or run Sync.
`dev-seed.sql` writes the copy rows first. It cannot write protected keys, so run it, then start the Connector. Until then the simulator's DCUs are refused as unknown and dial again.

## COSEM requests

An operator sends a GET, SET or ACTION to one meter from `/dc/devices/{dmDeviceId}/cosem` (DM's device detail links to it as
"COSEM commands"). `Hosts.All` runs the request as a task; `Hosts.DeviceCommunication.Connector` sends it on the meter's open socket, or on its
gateway's (see "Through a gateway").
Design: `docs/superpowers/specs/2026-12-13-cosem-object-commands-design.md`.

- **Tasks** (one record each, `ITaskCommand<DeviceProfile, …>`): `dc.device-profile.read-cosem-object` (a guided GET),
  `dc.device-profile.write-cosem-object` (a guided SET or ACTION), `dc.device-profile.send-cosem-request` (free-form),
  `dc.device-profile.read-cosem-object-list` (Discover, see "Discover and `dc.cosem_object`").
  Hidden in the generated device profile view; the COSEM page starts them.
- **Permissions**: `permission.dc.devices.cosem-read` (guided GET, and the page and its history), `permission.dc.devices.cosem-write` (guided SET and
  ACTION), `permission.dc.devices.cosem-free-form` (free-form, any operation). Four segments on purpose: the permission
  catalog keys labels on the last segment, so `cosem.read` would collide with `devices.read`. The dev seed grants read and
  write to the roles that hold `permission.dm.devices.update`; free-form is not seeded.
  The pipeline checks them on the unscoped profile (any scope passes), so `CosemRequestCheck` checks the command's right
  again on the **current scope**, the one DM's device read reaches the device through: a right held only in another scope
  is refused with `Cosem.NotPermittedOnScope`.
- **Catalog**: a device standard's `Catalog` (types in `Domain/DeviceStandards/Cosem/`; the clock requests that standards share are `ClockCosem`). FID2 offers the clock (read, set to HES
  time, set to a value) and disconnect control (read output and control state, remote disconnect, remote reconnect).
  Generic offers none. A Goldcard DCU offers the clock and everything in its vendor document (`GoldcardCosem`, see "The Goldcard objects"). Ask `DeviceStandardRegistry.CatalogOf` and `ObjectsOf` with the device's kind: a gateway has the clock only, unless its standard is `ForGatewaysOnly`, whose catalog is offered whole. Clock writes send a COSEM `date-time` with clock status `0x00` and the day of week from the date; HES
  time is UTC, deviation 0, or local time with a `ClockTimeZone`; an entered deviation is −720…+840 or `0x8000` (not specified, which sends clock status `0xFF` too), Blue Book sign (UTC = local +
  deviation). Disconnect methods send `integer 0`.
- **An object is (class id, OBIS)**, in the standard's list, the tree, the page's address and every lookup: two classes may share a code (a Goldcard DCU has a log and an image object on one).
- **Own rows**: an object of a standard may list its own `Attributes` and `Methods`, which stand in place of its class's. A standard names its objects, methods and classes by text keys (`NameKey`, `HelpKey`, `ClassNameKeys`); `CosemNames` finds them, then falls back to the page's own.
- **Shapes** (`Domain/DeviceStandards/Cosem/Shapes/`): a catalog entry of kind `Shaped`, or an own attribute, says what its value is made of. `CosemShapeWriter` makes the XML from JSON and checks every limit, `CosemShapeReader` makes a table from an answer, `CosemShapeSecrets` hides. They are in Application.Contracts because the page and the handler use the same rules. The writer refuses an empty list: a device may take it for "all". `DeviceStandardsCheck` checks the texts a shape names, too.
- **Known limit**: the DLMS library does not escape `&` and `<` in an answer's text, so a setting that holds one can be written but not read back. The fix belongs in the Dlms repo.
- **A connection lost before the answer** reads "The connection closed before the answer came. The device may have carried the request out." (`ConnectionLost`), as after a restart of a DCU.
- **A request larger than the PDU is refused** before anything is sent (`CosemRequestTooLarge`), for a device that signs in with a password: this path sends no blocks.

### The Goldcard objects

`GoldcardCosem` lists the objects and commands of "Data Concentrator API with HES" V1.21, `GoldcardShapes` what their values are made of, `GoldcardTexts` and `GoldcardValueTexts` their texts.

**Add an object or a command to an integration**:

1. Add a `CosemObjectDefinition` with its own `Attributes` and `Methods`: only the rows the device has. Give an attribute a `Shape` when its answer should show as a table, and `ByMeter` when it is read by meter and date alone.
2. Add a `CosemCatalogEntry` for each Set and Run, kind `Shaped` with a shape, or `ActionZero` for a method that takes `integer 0`. Use `Strong` when the request can cut the device off or lose what it keeps.
3. Mark a password or a key `Secret` in the shape **of the attribute and of the command**. The first hides answers, the second protects what is sent.
4. Name a class the page has no name for in `ClassNameKeys`.
5. Declare every text, add its key to `catalog-keys.txt` and its Persian row to `dev-seed.sql`. A key that is not declared stops start.
6. Add it to the lists in `GoldcardCosemTests`, its bytes to `GoldcardCosemBytesTests`, and answer it in the simulator (`GoldcardObjects`).

What a firmware version lacks is not said in code: it is removed from that version's object list.

**Where text and bytes of the document differ, the bytes are followed**: the task group is unsigned, the phase is `unsigned`, a delete takes a structure and not an array.

**Assumed, not confirmed on a real DCU**:

- Whether writing the meter list adds to the present one or replaces it. The confirmation says so. The simulator adds.
- The unit of the heartbeat.
- That the event, billing and other load profile buffers are read as load profile 1 is, the only one with an example.
- That stored events have the form of pushed ones: four values side by side. Only a push of grid events has an example.
- The element type of the two lists of the image targets (`visible-string`).
- What a reboot answers, and that it takes null-data.

**Left out**: deleting all meters by communication type. The document gives it two method numbers, and the same object holds the reboot. Do not add it before Goldcard or a DCU confirms the number. Sending a firmware file (image method 2) is shown and not offered: it takes thousands of requests.

### Secrets in requests

A value whose shape has a `Secret` part is a secret as a whole.

- The page protects it (`ICosemValueProtector`, Data Protection) before it starts the task: a task is stored with its command. `ValueIsProtected` says so, and the handler refuses a secret that comes in clear.
- `dc.cosem_request.value_protected` marks a protected `value_xml`. Only the Connector opens it, just before it sends (`CosemWorkSecrets`). One it cannot open fails the request (`RequestNotSent`), and nothing is sent. Both hosts need the same key ring. Do not rename the purpose, `Sergin.DeviceCommunication.CosemValues`.
- An answer is hidden before it is stored: each secret becomes `<Hidden />`. Any single value at a secret's place is hidden, whatever its type. An answer of another structure is not stored (`CosemSecretUnreadable`).
- A free-form Set or Run is refused where a ready-made command has a secret.
- The DLMS library logs every frame. A device whose standard has any secret is therefore served through a view of its connection without a logger, for all its requests.
- **Deploy order**: migrate with `Hosts.All` (`AddCosemRequestValueProtected`) before a Connector of this version starts: `ConnectorSchemaCheck` stops one that finds no such column. Stop the old Connectors first. An old one hides nothing: a Get of a secret would be stored and logged in clear. It cannot send a protected value.

### The table `dc.cosem_request`

One row per request, written by the task handler for its run item (`task_run_id`, `task_run_item_id`). A retried run item
finds its row and waits for it again: a request is queued and sent once. At most one pending or claimed request per profile
(`Cosem.RequestInProgress`). `requested_at_utc` is the database's `now()` at insert, never a host's clock.

- **Stale rows are swept** (`ICosemRequestStore.QueueAsync` and `AnyUnfinishedAsync`, so the start's check too): before
  looking for an unfinished request, the profile's pending rows older than `UnclaimedSeconds` become `expired` ("The meter
  is not connected.") and its claimed rows older than the response timeout + `ClaimedGraceSeconds` since the claim become
  `failed` ("The Connector stopped answering."), on the database clock, each notifying `dc_cosem_result`. Without it a row
  whose runner is gone (run cancelled or settled by recovery, Connector killed, the 5 s shutdown write failed) would block
  the meter for good. The windows come from `CosemLimitsReader` (`CosemLimits`).
- `last_seen_at_utc` (NULL on an older row, and always on a request of a direct meter) is the Connector's last sign of life for
  the request, on the database clock. Every window counts from the later of it and its own stamp: `GREATEST`, which ignores
  NULL. That holds for the claim, both runner windows and the sweep: a new query over these windows needs it too.
- `status` and `operation` are stored **lower case** (`pending`, `claimed`, `succeeded`, `failed`, `expired`, `cancelled`;
  `get`, `set`, `action`). Raw SQL compares lower-case text.
- `value_xml` holds the value as Gurux XML (free-form: at most 4096 characters); a "set to HES time" request stores the
  marker `hes-time-now` and the Connector stamps the time as it sends.
- **Result shape**: on success `result_code` is NULL and `result_xml` is the bare Gurux XML data element the meter returned
  (none for a SET or an ACTION with no return value), not a response wrapper.
  A meter's refusal is `failed` with `result_code` named (e.g. `ReadWriteDenied`). Any other failure is `failed` with
  `error` text. A transition never clears `error`.
- No FK on `device_profile_id`.

### Channels

`LISTEN`/`NOTIFY`, payload the request id as text:

- `dc_cosem_request`: a request was queued. Wakes the Connector worker.
- `dc_cosem_result`: a row changed status. `CosemResultListener` (registered with the module, so it runs in both hosts)
  raises `ICosemResultSignal`; the task and the page re-read the row. Callbacks run on the listener's thread: do not block.
  The task also re-reads every `PollSeconds`, so a lost notification only delays.

### The task side (`CosemRequestRunner`, in `Hosts.All`)

1. Queue the row and notify `dc_cosem_request`.
2. Wait on the result signal or `PollSeconds`, keeping the task alive.
3. Pending longer than `UnclaimedSeconds` since queued, measured in SQL on the database clock: `pending → expired`,
   `Cosem.NotConnected`, "The meter is not connected.", or `Cosem.GatewayNotConnected` when the profile is under a gateway
   (the store decides, in the same update). Nothing waits for the next dial-in.
4. Claimed longer than the connection profile's response timeout + `ClaimedGraceSeconds` since `claimed_at_utc`, measured
   in SQL on the database clock: `claimed → failed`, `Cosem.ConnectorSilent`, "The Connector stopped answering." A late
   Connector write expects `claimed` and changes nothing.
5. Succeeded is a success. Failed or expired is a final `Failure` (never `Unexpected`, so the engine does not retry).
6. Cancelling the run: `pending → cancelled`. A claimed request cannot be called back.

`CosemOptions`, section `Sergin:Connector:Cosem`, validated on start:

| Key | Default |
|---|---|
| `UnclaimedSeconds` | 30 |
| `PollSeconds` | 5 |
| `ClaimedGraceSeconds` | 30 |

### The Connector side (`CosemRequestWorker`, in `Hosts.DeviceCommunication.Connector`)

- **Claim**: up to 32 pending rows for direct meters connected here and not busy here, oldest first, on start, on
  `dc_cosem_request`, when a meter here is free again, when a gateway here has been read, and every 5 s. The pick is a
  `MATERIALIZED` CTE with
  `FOR UPDATE SKIP LOCKED` (as `IN (subquery)` the planner may re-run it and claim more than the limit). The update sets
  `claimed_at_utc = now()`: the database clock, never the host's, since the task measures silence on it.
- **Never a stale row**: the claim skips a pending row queued more than `UnclaimedSeconds` ago (database clock). The
  Connector reads `Sergin:Connector:Cosem:UnclaimedSeconds` itself: set it the same in both hosts.
- **Start**: once the meter's lock is held, `StartAsync` restamps `claimed_at_utc = now()` only while the row is still
  `claimed` by this worker. If the task side failed or expired it meanwhile, it is not sent. The silence window then counts
  from the start of the send.
- `CompleteAsync` and `ReleaseAsync` also require `claimed_by` to be this worker.
- **One association per meter at a time**: `MeterSessions` holds one lock per meter. The first-contact read and every
  request take it for the whole association. It is not re-entrant: take it once per request. Different meters run in
  parallel; one meter's requests run in queue order.
- A meter that hung up between claim and send: the row goes back to `pending`, to be claimed elsewhere or to expire.
- Never retried here. Any exception of a send fails the row with its message; a profile that cannot be read before it fails the row
  with `RequestNotSent`, and the exception goes to the log.
- **Shutdown**: a request whose send has not started (waiting for the lock or its turn) goes back to `pending`. One whose
  send has started, of any operation, is `failed` with "Connector stopped while the request was in flight; the meter may
  have carried it out." (`StoppedInFlight`, written within 5 s). A write is never sent twice. If that write fails, the row
  stays `claimed` until the task side fails it as silent or the next request for the meter sweeps it.

#### Through a gateway

- **The live link decides, never the socket.** The claim joins the profile: a meter under a gateway is picked for the gateway's
  name only, whatever connection it still has of its own. Once the meter's lock is held the worker reads the link again.
  When it changed, the request **fails** with a text that says so (`GatewayLinkChanged`, `GatewayUnknown`, `MeterNotReady`):
  handed back, it would be claimed and refused in a loop. Nothing was sent.
- **Slots** (`GatewaySlots`): `MaxParallelAssociations` of the gateway's connection profile, one set per open connection, opened
  when the gateway's own first read ends. The worker takes slots **before** it claims, asks for no more rows than it took, and
  returns the unused ones. A gateway's own request takes one too. A changed limit applies from the gateway's next connection.
- One run per request, each with its own slot, so a silent gateway holds up neither direct meters nor another gateway. The
  runs of one meter still queue on its `MeterSessions` lock, in claim order, each holding its slot.
- A gateway that hung up **or redialled** before the send: the row goes back to `pending`. After the send started, it fails.
- **Sign of life**: every 5 s, on a timer of its own, the worker touches the pending rows of the gateways connected here and
  the rows it runs through them (`TouchAsync`), so a wait for a slot does not expire. A finished or already stale row is never
  touched. `UnclaimedSeconds` below 10 stops start.
- **Late answers**: the gateway's connection survives a timeout, so an answer may come during the next request. Another meter's
  is dropped by its address (`Sergin.Dlms`). For the same meter each request carries another invoke id (C2 to CF), which the
  library repeats when it asks for the next block, and an answer with a different one in any block fails the request
  (`AnswerToEarlierRequest`). A late answer met while associating fails it too (`AnswerUnreadable`), and its own answers are
  then late for the next one: requests sent back to back can keep failing until the meter has been quiet for a moment. A direct
  meter keeps C1. `GatewayInvokeIds` gives the ids and checks the answers, for the requests and for `MeterReader`'s reads alike.
- **Stored errors never name the gateway**: the reader may not see it. On this path a request that cannot be
  built or encoded is `RequestNotSent` (tried before the association), a timeout is `MeterTimedOut`, and any later exception that
  is no `IOException` is `AnswerUnreadable`; the original of the last two goes to the log.
- **The Connector's own reads** (`GatewayMeterReads`): a meter under a gateway never connects, so the Connector that holds the
  gateway's connection reads it. Due: Ready, and never read or `last_read_at_utc` older than `GatewayMeterReadAgeHours` (24, on
  the database's clock), oldest first. The due meters are listed when the gateway's slots open and every
  `GatewayMeterCheckMinutes` (15), never on another wake-up.
  - Only the worker's loop hands out slots. It claims first, then gives each slot left over to the next due meter; when the claim
    itself fails, to none. A finished read wakes the loop, so a request waits for no more than the reads already running.
  - One read is one slot, whatever it reads: clock, serial and energy, then firmware (about 14 answers together), then the object
    list when due (about 7 more, and one per block). Each answer may take up to the meter's response timeout, and nothing limits
    the whole, so a slow meter with a long list can hold the slot for minutes, once per firmware. A silent one holds it for one
    timeout.
  - A meter that did not answer is not tried again on the same connection of the gateway for `GatewayMeterReadAgeHours`,
    unless its address changes. A read that could not be recorded counts the same. A later step that fails (firmware, object list) does not.
  - The link, the address and the keys are read once the meter's lock is held. A meter that moved, or is not Ready, is left for the next check.
  - A meter with a request running through the gateway keeps its place in the list and takes no slot.
  - Two Connectors that both hold a connection of one gateway may both read a meter: `MeterSessions` and the list are per process.
- **Deploy order**: migrate with `Hosts.All` first. A Connector on an older database identifies no device at all, direct meters
  included, until `Hosts.All` has migrated: `EfDeviceDirectory` reads the profile's gateway columns too. Without
  `last_seen_at_utc` it cannot claim either. It logs and tries again. An older Connector beside a new one claims by name alone, so stop it before meters go under gateways.

- **Known limit**: the task engine in `Hosts.All` runs at most `Sergin:Tasks:MaxConcurrentItems` (64) run items at once, of
  every module together, and a COSEM task that waits for a busy gateway keeps its place. With that many waiting requests, every
  other task waits too, and so do the requests to direct meters. The cure is a higher value
  (connection limits: `docs/architecture/tasks.md`, "Engine").

- A multi-block GET answer is joined into one (`Sergin.Dlms` `GetResponseBlocks.ToNormal`), so `object_list` works. A Data array of more than one element still fails the request.
- `Sergin.Dlms` `ClientConnection` joins a wrapper frame split across socket reads. A frame that never completes is dropped after the receive timeout.
- **First-contact clock**: read as `CosemDateTime` (UTC = local + deviation). Deviation `0x8000` (not specified) is not
  UTC: the read event still needs an instant, so the meter's wall time is recorded at offset zero and a warning is logged. With a `ClockTimeZone` on the connection profile it is converted from that zone, without the warning.

### Discover and `dc.cosem_object`

`ReadCosemObjectListCommand` (`cosem-read`, one unfinished run per profile, not schedulable) queues a Get of `15/0-0:40.0.0.255/2`.
`CosemRequestQueue.CompleteAsync` parses a succeeded answer (`CosemObjectListParser`) and replaces the profile's rows in
`dc.cosem_object` in the same transaction as the completion. An empty list clears the rows. A malformed answer keeps the old rows.
A duplicate (class, OBIS) is kept once. `GetCosemObjectListQueryCommand` reads the rows (class id, OBIS, version, per-attribute and
per-method access modes) for the page.

### Firmware object lists

`FirmwareObjectLists/`, tables `dc.firmware_object_list` and its owned rows `dc.firmware_cosem_object`. The reference list of COSEM objects a firmware version offers; a meter's own list is compared with it. Design: `docs/superpowers/specs/2026-12-21-firmware-object-lists-design.md`.

- **One list per firmware version.** Its id is DeviceManagement's id of the version (`dc.firmware_version.firmware_version_id`); there is no foreign key, since that table is a copy that may arrive late or be removed. A list whose copy is missing or has `removed_at_utc` is absent for every reader and cannot be edited or deleted; its rows stay.
- An object is (class id, OBIS); a row is an object plus the class version. Access modes are never stored or compared. Bounds: class id 0 to 65535, OBIS six groups of 0 to 255, version 0 to 255.
- `Source` is `Promoted` (taken from a meter, with the device and the time of that read) or `Manual`; any hand edit makes it `Manual` and forgets the meter. `Revision` is a persisted counter raised by every change: the audit stamp is row-level, and an edit of only the rows would leave who and when unrecorded. Do not remove it.
- Create (an empty list, from the objects the model's device standard lists, or from a device) and Replace (Promote) are two commands: a replace names the version it replaces, a list that does not exist has none. Create is refused when a list exists. Every edit is a guarded command at the version the page read; `permission.dc.firmware-object-lists.update`, on any scope.
- **The read record**: `dc.device_object_list_read`, one row per device profile (no foreign key, not on the profile, so a read never bumps the profile's row version). `read_at_utc` and `object_count` of the last good read, the `firmware` it is stamped with, and `failed_firmware` and `failed_at_utc` of the last failed automatic read. `read_at_utc` NULL with a failure set means a failure with no good read before it. **Stamp rule**: the list is stamped with the reported firmware only when the meter reported it on the connection that read the list (`reported_firmware_at_utc >= connected_at_utc`); otherwise the stamp is NULL, since the meter may have been updated since. The operator's Discover (`CosemRequestQueue.CompleteAsync`) and the automatic read (`ObjectListStore.StoreAsync`) write the same rows and record.
- **State**, never stored: `NoFirmwareList`, `NotDiscovered`, `Matches`, `Differs` (only `Differs` is flagged). One rule in two places: `ObjectListStateSql` for the list, its count, the filter and the by-device detail, and `ObjectListComparison` in Domain for the COSEM page's Differences panel. `ObjectListStateTests` and `ObjectListComparisonTests` run the same cases (`ObjectListCases`). The comparison always uses the **expected** firmware's list; only Promote looks at the reported firmware.
- **Fingerprints**: the SQL compares two stored values, `objects_fingerprint` on `dc.firmware_object_list` and on `dc.device_object_list_read`, so the list, its count, the filter and the firmware page counts read no object row. `dc.object_list_fingerprint(class_ids, obises, versions)` is the rule (md5 of the sorted `class:obis:version` set; the empty set has one too). Triggers (migration `AddObjectListFingerprints`) keep both columns equal to it after every insert, update or delete of an object, and recompute them whenever an owner row is inserted or updated (an `ON CONFLICT DO UPDATE` included; the per-owner functions are `VOLATILE`, so a write that waited on a lock hashes what the other transaction committed), so every writer stays right: EF, `ObjectListStore`, `dev-seed.sql`, tests, a hand fix. The columns are not in the EF model. A change to the rule is a new migration that replaces the function and refills both columns. The C# comparison reads the objects, since it shows which ones differ.
- **Automatic read**: after `read-firmware`, `MeterReader` asks `IObjectListStore.FindDueAsync`; when a read is due it Gets `15/0-0:40.0.0.255/2` in an association of its own, under the same meter lock, and stores the answer (step `discover-objects`). Due: the meter reported a firmware on this connection and either no list was read under it, or the last failure under it is 24 hours old or more. A failure is recorded beside the last good read and never undoes the first read of the connection. A firmware change reads again at once; a reconnect under the same firmware does not.
- **Counts and the `differs` filter are not limited by scope**: device profiles are unscoped and `dc` holds no scope for a device, so the counts on the firmware page and the list filter see exactly the rows `/dc/device-profiles` lists.
- **Rights**: a holder of `permission.dc.devices.cosem-read` sees the expected firmware's list and the comparison on the COSEM page, without `permission.dc.device-model-profiles.read` (which the firmware page and Promote need). The tree and the Differences panel sort by class id, then OBIS, ordinal, and keep one tree object per class and OBIS.
- **Deploy order**: migrate with `Hosts.All` before a Connector of this version starts. The migration adds the three tables and backfills a read record for every profile that already has `dc.cosem_object` rows (firmware NULL); `ConnectorSchemaCheck` stops a Connector started first, because the column it looks for came with a later migration.
- Dev: `dev-seed.sql` seeds a `Manual` list for firmware `1.0.0` of every model with an `SRG00107%` device (see `docker-compose/CLAUDE.md`). The simulator's `Simulator:ObjectListMismatchShare` makes the last share of its meters differ from it by one object and one version.
- Demanding meters: `Simulator:DemandingShare`, the first meters after the `MismatchShare`. Their buffers take by-range only (by-entry answers `AccessViolated`), their load profile leaves out what follows from the row before, and Reconnect only arms them (control mode 1). Nobody pushes their button, so they stay disconnected. They are at UTC+03:30 and take any date and time as local, whatever deviation comes with it. `DemandingMeterTests` covers them end to end. No list of theirs differs: selectors are not part of the fingerprint.

### The page

Route `/dc/devices/{deviceId}/cosem`; `?obis=` selects an object, with `&class=` where two share the code (`CosemPage`, `Presentation.Blazor/DeviceProfiles/Cosem/`).

- **Header**: the live sign of the Connection panel (see "Who is connected"), on a poll of its own, since the page's other poll runs only while a request is unfinished. The page needs `cosem-read`, the sign the profile's read right: without it the page shows no sign and works otherwise. For a meter under a gateway, the gateway with a link, or "Cannot be seen from here" when DM does not name it to the caller; a pending request then reads "Waiting for the gateway".
- **Left, `CosemObjectTree`**: the object list of a successful read (caption "From the meter, read yyyy-MM-dd HH:mm"; a read that listed nothing is an empty tree, "No guided commands" shows only when no read happened), else the list of the expected firmware ("From firmware 1.1.0 list", every Get kept, `CosemTreeSource.FirmwareVersion`), else the standard's `CosemObjectList` ("FID2 standard list"; FID2 lists 11 objects, Generic none, only "Any object"), grouped by interface class. `CosemTreeSource` picks which.
- **Differences and promote**: `CosemDifferences` (a `MudPaper` above the tree) shows the `ObjectListComparison` of the query: open on `Differs`, closed on `Matches`, a line saying why for the other two states. The button `data-command="promote"` ("Use as firmware {Version} list") sits beside Discover for a user holding `permission.dc.firmware-object-lists.update` and `permission.dc.device-model-profiles.read`; while `PromoteBlock` is not `None` it is disabled and the reason shows under it. A click reads the list with `GetFirmwareObjectListQueryCommand` (its version, its object count), confirms, then sends `PromoteCosemObjectListCommand` at that version, or `CreateFirmwareObjectListCommand` when there is no list. A stale version or a conflict never retries: the page says the list was changed and reads the state again.
- **Right, `CosemObjectPanel`**: the object's attribute rows and method rows, with the latest value per attribute (`GetCosemObjectValuesQueryCommand`).
  - Attribute row: Get, Set, and extras (Sync to HES, Get scaled). Method row: Run. "Get all" reads every attribute of the object.
  - `CosemRowEditor` opens under a row for a value (clock, typed value, XML) or a confirm.
  - A large value (such as `object_list`) shows a View link that opens `CosemResultDialog` (Table / Raw XML).
- **Discover**: the object list panel has Discover on top (`data-command="discover"`, `CosemDiscoverButton`); when the page shows "No guided commands" instead of the list, the button sits under that alert. Reload stays in the header. The Association object_list row has a "Refresh tree" extra (`0-0:40.0.0.255:a2:discover`). Both start `ReadCosemObjectListCommand`. The page reloads the stored list once per newly succeeded object_list request, and drops the reload if the device changed meanwhile.
- **Access-mode rule** (stored list only): an attribute the meter marks no-read loses its Get (`CosemAccess`: Association LN v0 to 2 enumeration, v3 bit set). An index the meter did not list keeps its Get. Write rows come only from a catalog match, never from the meter's modes.
- **Fallback class**: an object whose class is not in `CosemInterfaceClasses` shows numbered attributes up to the highest the meter listed, with Get only, plus a free-form Set for a free-form holder, and no method rows (`CosemInterfaceClasses.Fallback`).
- **Below, `CosemHistory`** (full width): the requests, with a Result button that opens the same dialog.
  It is a `MudTable` with `ServerData` and `MudTablePager` (10 rows a page; 10, 25, 50). The page owns the rows: another page asks `CosemPage` through `LoadPage`, and rows the page re-reads on its own reload the table. The table reads after its first render, so a prerender shows no history rows: history tests use `LiveCosemPage`.
- **Which right and command** (`CosemRowCommands`): Get is `cosem-read` (`ReadCosemAttributeCommand`, open to any object). A Set or Run on a catalog entry is
  `cosem-write` (`WriteCosemObjectCommand`, which also carries a `TypedValue`). Any other Set or Run is `cosem-free-form` (`SendCosemRequestCommand`).
  The catalog entry wins. A free-form row always confirms. A method that the standard lists itself has no free-form Run (it would send `integer 0`, a guess), and an attribute that is secret, or whose own command is strong, has no free-form Set.
- **Shaped values** (`CosemShapeEditor`, inside `CosemRowEditor`): one field per part of the shape, a select for named numbers, a password field for a secret, a block per item of a list, one text area for a list of plain values. It edits the JSON `CosemShapeWriter` takes. A part whose shape depends on another is emptied when that one changes. An untouched field is no value; one typed and emptied again is an empty text.
- **Strong confirmation**: an entry with `Strong` shows a red alert, and Send waits until the device's own name (`logical_device_name`) is typed. The command carries it as `ConfirmedName` and the validator compares it again.
- **Results with a shape**: `CosemValueFormatter` shows a table under the shape's names, or one text. An answer that does not fit shows as a plain value, unless its shape has a secret: then it reads "Hidden" and has no raw XML.
- **Class table** (`CosemInterfaceClasses`): each class's attributes and methods, by class id. A class with a `Version` serves that version alone (17, 40, 41, 42 and 64, of which 64 has versions 0 and 1); the others serve every version (FID2 lists Disconnect control 1, the Blue Book 0). A version the table lacks shows numbered attributes: the names of another version could be wrong. A method marked `NeedsData` takes data of its own and has no free-form Run (integer 0 to `security_activate` asks for no security); "Any object…" still sends it.
- **Reconnect** (class 70, method 2) is two requests: the method, then, when it succeeded, a Get of `control_state`, and the page says what the meter reports. In control modes 1, 3, 5 and 6 the method only arms the meter and a person must push its button, so "succeeded" does not mean that the supply is back.
- **Buffer rule**: the Profile generic buffer (class 7, attribute 2) has no plain Get (`NeedsSelectiveAccess` in the class table, today only 7/2). Its row offers "By date" and "Last rows" (`by-date`, `last-rows`), and Set for a free-form holder. A selection on any other attribute is refused. Only `ReadCosemAttributeCommand` carries a selection; the sender throws if one ever reaches a Set or Action. A free-form holder can still send a full Get through "Any object…".
- **Cells the meter left out** (`CosemProfileRows` in Application.Contracts): a meter may send null-data (`<None />`) in a buffer's row for a cell that follows from the row before.
  - A value is copied from the row before. The clock's time is the one before plus `capture_period`. `CosemProfileLayout` says which column is the clock (class 8, attribute 2 in `capture_objects`) and the period. The page takes both from the object's latest values, so they must have been read ("Get all" reads them).
  - Without the layout a time is never guessed: the cell reads "not sent" and the row's note says what to read. The first row's empty cells, and times in a profile with period 0, stay "not sent".
  - The history's result dialog has no layout, because the profile may have been changed since. The raw XML is always what the meter sent. An answer that fits a standard's shape is not touched: there null can mean "not set".
  - It takes rows as oldest first (sort methods fifo and smallest). `sort_method` is not checked.
- **Selective access** (`ReadCosemAttributeCommand` with a `CosemSelection`, built by `CosemAccessSelection` in Application.Contracts; same task `dc.device-profile.read-cosem-attribute`, `cosem-read`):
  - **By date**: selector 1. The range restricting object is always the clock `{8, 0-0:1.0.0.255, attribute 2, data_index 0}` (FID2's load profile and event log capture the clock first). Bounds are COSEM date-time in UTC, deviation 0, clock status `00` (the form "Set to HES time" sends), or local time when the connection profile has a `ClockTimeZone`; `selected_values` is empty, so all columns. The operator types `yyyy-MM-dd HH:mm` in the page's UI time zone and the page converts to UTC. The range is inclusive at both ends.
  - **By entry**: selector 2, `from_entry`, `to_entry` (UInt32, 1-based, oldest first), `from_selected_value` 1, `to_selected_value` 0 (all columns).
  - **Last rows N** is two reads, like "Get scaled": a Get of attribute 7 (`entries_in_use`) = n, then an entry read from `max(1, n − N + 1)` to `n`. n = 0 sends no second read and the page says "The profile has no rows." A row captured between the two reads shifts the window by one. The Connector needs nothing new for it. It is not offered when the meter's object list names the buffer's selectors without 2 (`CosemTreeSource.MeterReadsByEntry`; IDIS makes only by-range mandatory). The selectors are kept as `selectors` in `dc.cosem_object.attribute_access`. Not known, so still offered: no key (null-data, or a list stored before 2026-12-28, until the next Discover), and a list with 0, which a meter built on the Gurux DLMS server sends by default (`0, 1` for range and entry).
  - **Limits** (`CosemAccessSelection`): `MaxRangeDays` 31, `MaxEntries` 1000, `DefaultLastRows` 96 (a day of 15-minute rows). "By date" opens on yesterday 00:00 to today 00:00 in the UI time zone. The validator enforces the limits too.
  - **Storage**: `dc.cosem_request` has `access_selector smallint NULL` and `access_xml text NULL` (the parameters element). NULL, on every older row, means a plain Get. The Connector adds `<AccessSelection><AccessSelector Value="01" /><AccessParameters>…</AccessParameters></AccessSelection>` after `<AttributeDescriptor>` in the `GetRequestNormal`. A selection only ever builds a Get: a Get must never write. Deploy order: run the migration (`Hosts.All`) before starting a Connector of this version. An older Connector against the new schema would send a plain buffer Get for a selective row; a newer one against an old schema fails its claim.
  - **History** shows the selection after the attribute: "by date 2026-12-13 09:30 – 2026-12-13 11:30" (UI time zone) or "rows 93–96". The attribute row's latest value is the newest succeeded Get of that attribute, a selective read included, so it shows the rows of the last selection, not the whole buffer.
  - **By meter and date**: an attribute with `ByMeter` in the standard's own rows holds rows of many meters. It offers only this read (`by-meter`), with a `CosemMeterSelection`: selector 3, a meter number (at most 32 printable ASCII characters) and two times (at most 31 days). The times are the gateway's own clock times: they are sent and shown in the history as typed, never converted. Any other read of it is refused with `Cosem.NeedsMeterSelection`.
  - A simulated meter's buffers end at yesterday in **UTC**, so around local midnight the page's "yesterday" can lie after the data.
- **One run at a time per meter**: every button is disabled while a run is active, and the spinner follows the current run (the page follows only the run it started).
- A run item that failed before writing a row shows the item's error.

## Tests

- Postgres: `tests/Sergin.MeterMinder.IntegrationTests.All/DeviceCommunication/`. `DeviceStandardTests`, `DeviceStandardRegistryTests` and `DeviceProfileReadinessTests` need no database. `TestStandards` holds the standards the product ships.
- Loopback, no Docker (listener, simulator, COSEM worker with an in-memory queue, worker bootstrap): `tests/Sergin.MeterMinder.DeviceCommunication.IntegrationTests`.
- COSEM over Postgres (store, runner, page queries, end to end with the worker): `tests/Sergin.MeterMinder.IntegrationTests.All/DeviceCommunication/`. That project shortens `CosemOptions` through environment variables (`CosemTestTimings`).
