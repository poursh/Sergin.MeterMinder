# Connector Module Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Turn the Connector into a module (schema `cn`) that stores meter keys, shared connection settings and push counters, composed by `Hosts.All` for its pages and by a thin `Hosts.Connector` for the listener.

**Architecture:** A standard Sergin module under `src/Modules/Connector/` with two aggregates, `ConnectionSettings` and `MeterProfile`. DeviceManagement publishes `dm.device.created.v1`/`dm.device.deleted.v1`; the Connector consumes them to open and retire profiles. The DLMS code moves from the host into the module's Infrastructure behind one seam, `IMeterDirectory`, so the loopback tests keep running without Docker. A new SharedKernel worker bootstrap lets a host with no UI compose modules.

**Tech Stack:** .NET 10, EF Core 10 + Npgsql, MediatR, FluentValidation, MudBlazor generated views, ASP.NET Core Data Protection (EF key store), Sergin.Dlms, xUnit, Testcontainers.

**Spec:** `docs/superpowers/specs/2026-12-03-connector-module-design.md`

## Global Constraints

- `TreatWarningsAsErrors`, `AnalysisMode=All`, SonarAnalyzer: the build must be warning-free.
- Central Package Management: `PackageReference` without `Version`; add `<PackageVersion>` to `Directory.Packages.props`, alphabetical.
- New ids with `Guid.CreateVersion7()`. Aggregates: private constructor, `static Create(...)` with object-initializer, value objects as trailing `sealed record ... : IValueObject<T>` in the aggregate's file.
- A scaffolded migration is converted to a file-scoped namespace before building.
- `.razor` files hold markup only; code in `.razor.cs`.
- Module identity: schema `cn`, routes `/cn/`, texts `connector.*`, permissions `permission.cn.*`, nav group "Connector" Order 110.
- Keys are never logged, never in an event, never in a response record; pages show "set"/"not set" only.
- The Connector never reads `dm` tables; DeviceManagement data reaches it through events or DeviceManagement's Contracts queries.
- Commits: no `Co-Authored-By` trailer (project CLAUDE.md rule).
- SharedKernel changes are committed in the `src/SharedKernel` submodule on branch `worker-host`; the root commits the pointer.

## Review Focus

1. A redelivered `dm.device.created.v1` opens exactly one profile (inbox dedup plus the unique index on `device_id` among live rows). Test in Task 4.
2. Two connections of one meter racing with the same push counter: exactly one is accepted (`TryAcceptPushCounterAsync` is a single conditional `UPDATE`). Test in Task 6.
3. A key that cannot be unprotected (key ring missing or different) refuses that meter's identification with a logged reason; the listener and other meters keep running. Test in Task 6.
4. A device deleted, then a new device created with the same `DeviceId` text: the old profile is Retired and the new one opens (uniques are partial over live rows). Test in Task 4.
5. A profile's settings record deleted while in use is refused, so a Ready profile never loses its settings. Test in Task 2.

---

### Task 1: Worker bootstrap in SharedKernel

**Files:**
- Create: `src/SharedKernel/Sergin.SharedKernel.Hosts.Worker/Sergin.SharedKernel.Hosts.Worker.csproj`
- Create: `src/SharedKernel/Sergin.SharedKernel.Hosts.Worker/SerginWorkerExtensions.cs`
- Create: `src/SharedKernel/Sergin.SharedKernel.Hosts.Worker/WorkerUserContext.cs`
- Modify: `Sergin.MeterMinder.slnx` (add the project under `/src/SharedKernel/`)
- Test: `tests/Sergin.MeterMinder.Connector.IntegrationTests/Hosting/WorkerHostTests.cs`

**Interfaces:**
- Produces: `public static IConfigurationSection AddSerginWorker(this HostApplicationBuilder builder, IReadOnlyCollection<ISerginModule> modules, string actorName)` in namespace `Microsoft.Extensions.Hosting`. Registers `IUserContextFactory` → a factory returning one `WorkerUserContext : ISystemUserContext` (id `SystemActor.Id`, `UserName = actorName`), then calls `AddSerginCore(modules)`.

- [ ] **Step 1: Write the failing test** `AddSerginWorker_ResolvesASystemIdentity`: build a `HostApplicationBuilder` with in-memory config `Sergin:ConnectionStrings:Database = "Host=localhost"` and `Sergin:ApplicationName = "test"`, call `AddSerginWorker([], "connector")`, build, resolve `IUserContext` from a scope; assert it is `ISystemUserContext` and `UserName == "connector"`.
- [ ] **Step 2: Run** `dotnet test tests/Sergin.MeterMinder.Connector.IntegrationTests --filter WorkerHostTests` — Expected: FAIL (does not compile: no `AddSerginWorker`).
- [ ] **Step 3: Implement** the project (`Microsoft.NET.Sdk`, references `Sergin.SharedKernel.Hosts`, `Sergin.SharedKernel.Modules`), `WorkerUserContext` (internal sealed record like `RelayUserContext`), `SerginWorkerExtensions`. Add the project reference to the test project.
- [ ] **Step 4: Run** the same filter — Expected: PASS. Then `dotnet build Sergin.MeterMinder.slnx` — Expected: 0 warnings.
- [ ] **Step 5: Commit** in `src/SharedKernel` (branch `worker-host`): "Add a worker host bootstrap"; in the root: the pointer, slnx and test.

### Task 2: Connector module skeleton and ConnectionSettings

**Files:**
- Create: the nine projects under `src/Modules/Connector/` per the `/add-module` skill (`Sergin.MeterMinder.Connector.{Domain,Application.Contracts,Application.Configurations,Application,Infrastructure,Infrastructure.Data,Presentation.WebApi,Presentation.Blazor}` and `Sergin.MeterMinder.Connector` with `ConnectorModule`).
- Create: `Domain/ConnectionSettingsAggregate/ConnectionSettings.cs` (folder named so it does not clash with the type), its repository interface.
- Create: Contracts/Configurations/Application slices `Create`, `Update`, `Delete`, `GetOne`, `GetList`, `GetAudit` for `ConnectionSettings`; `ConnectionSettingsPermissions`, `ConnectionSettingsTexts`, `ConnectionSettingsAggregateFeatureConfiguration` (`Audited().SoftDeletable().Versioned()`), `ConnectionSettingsViewConfiguration`.
- Create: `Infrastructure.Data` `ConnectorDbContext` (`IOutboxDbContext`, `ApplyOutbox()`), entity configuration, `InitialCreate` migration.
- Modify: `src/Hosts/Sergin.MeterMinder.Hosts.All/Program.cs` and its csproj (composition root + RCL references), `Sergin.MeterMinder.slnx`.
- Test: `tests/Sergin.MeterMinder.IntegrationTests.All/Connector/ConnectionSettingsTests.cs`; add `connector.*` keys to `Localization/PseudoLocaleSweepTests` routes and `Commands/Types/MigrationPinTests` (`catalog-keys.txt`, guarded-command set).

**Interfaces:**
- Produces:
  - `ConnectionSettings.Create(ConnectionSettingsName name, ClientSap clientSap, ClientSystemTitle clientSystemTitle, SecurityPolicy policy, TimeoutSeconds identificationTimeout, TimeoutSeconds responseTimeout, MaxPduSize maxPduSize, bool isDefault)`; `Update(...)` same parameters; `MarkDefault()`/`ClearDefault()`.
  - Value objects: `ConnectionSettingsId(Guid)`, `ConnectionSettingsName(string)` (MaxLength 100), `ClientSap(ushort)`, `ClientSystemTitle(string)` (8 ASCII), `SecurityPolicy(byte)` (0–3), `TimeoutSeconds(int)` (1–600), `MaxPduSize(ushort)` (64–65535).
  - `IConnectionSettingsRepository : IRepository<ConnectionSettings, ConnectionSettingsId>, IUniqueKeyRepository<ConnectionSettingsName>` with `Task<ConnectionSettings?> GetDefaultAsync(CancellationToken)`.
  - Permissions `ConnectionSettingsPermissions.Read` (`permission.cn.settings.read`), `.Manage` (`permission.cn.settings.manage`).
  - Table `cn.connection_settings`; unique partial index on `name` and a partial unique index on `is_default` where `is_default AND deleted_at_utc IS NULL`.
  - Creating a default record clears the previous default in the same save (handler).

- [ ] **Step 1: Write the failing tests** in `ConnectionSettingsTests` (through `ISerginDispatcher` from a scope):
  - `Create_ThenGetOne_ReturnsTheSettings` (all fields round-trip).
  - `Create_ADuplicateName_IsAValidationErrorOnName`.
  - `Create_AsDefault_ClearsThePreviousDefault` (two defaults created; `GetList` shows exactly one `IsDefault`).
  - `Create_AClientSystemTitleNotEightAscii_IsAValidationErrorOnClientSystemTitle`.
  - `Delete_WithoutVersion_Is428` and `Delete_AtTheCurrentVersion_HidesIt`.
  - The in-use refusal comes in Task 4 (no profiles yet).
- [ ] **Step 2: Run** `dotnet test tests/Sergin.MeterMinder.IntegrationTests.All --filter ConnectionSettingsTests` (Docker running) — Expected: FAIL (does not compile).
- [ ] **Step 3: Implement** the skeleton by following `/add-module` exactly, then the aggregate and slices following the Manufacturer slices in DeviceManagement as reference; pages are the generated views (`@page "/cn/connection-settings"`, `/cn/connection-settings/{Id:guid}`, `/new`, `/{Id:guid}/edit`). Migration: `dotnet ef migrations add InitialCreate --project src/Modules/Connector/Sergin.MeterMinder.Connector.Infrastructure.Data --startup-project src/Hosts/Sergin.MeterMinder.Hosts.All`, then file-scoped namespace.
- [ ] **Step 4: Run** the filter — Expected: PASS. Run the whole `IntegrationTests.All` suite — Expected: all pass (the host-start guards, pseudo-locale sweep and pins include the new module).
- [ ] **Step 5: Commit** "Add the Connector module with connection settings".

### Task 3: DeviceManagement publishes device created and deleted

**Files:**
- Modify: `src/Modules/DeviceManagement/Sergin.MeterMinder.DeviceManagement.Domain/Devices/Device.cs` (`Create` takes `DateTime createdAtUtc` and raises `DeviceCreatedDomainEvent`; new `MarkDeleted(DateTime deletedAtUtc)` raises `DeviceDeletedDomainEvent`).
- Modify: `.Application/Devices/Commands/Create/CreateDeviceCommandHandler.cs`, `.Application/Devices/Commands/Delete/DeleteDeviceCommandHandler.cs` (inject `TimeProvider`, call `MarkDeleted` before `Remove`), and every other `Device.Create` caller.
- Create: `.Application.Contracts/Devices/Events/DeviceCreatedIntegrationEvent.cs`, `DeviceDeletedIntegrationEvent.cs`; `.Application/Devices/Events/DeviceCreatedTranslator.cs`, `DeviceDeletedTranslator.cs`.
- Test: `tests/Sergin.MeterMinder.IntegrationTests.All/Events/DeviceIntegrationEventTests.cs`.

**Interfaces:**
- Produces:
  - `[IntegrationEventName("dm.device.created.v1")] public sealed record DeviceCreatedIntegrationEvent(Guid Id, DateTime OccurredOnUtc, Guid DeviceId, string DeviceIdText, Guid DeviceModelId) : IIntegrationEvent;`
  - `[IntegrationEventName("dm.device.deleted.v1")] public sealed record DeviceDeletedIntegrationEvent(Guid Id, DateTime OccurredOnUtc, Guid DeviceId) : IIntegrationEvent;`
  - Domain events `DeviceCreatedDomainEvent(Guid Id, DateTime OccurredOnUtc, DeviceIntenralId DeviceId, DeviceId DeviceIdText, DeviceModelInternalId DeviceModelId)`, `DeviceDeletedDomainEvent(Guid Id, DateTime OccurredOnUtc, DeviceIntenralId DeviceId)`.

- [ ] **Step 1: Write the failing tests:** `CreateDevice_WritesADeviceCreatedOutboxRow` (row type `dm.device.created.v1`, content carries the device id and model id) and `DeleteDevice_WritesADeviceDeletedOutboxRow`; read `dm.outbox_messages` with raw SQL by the device id in `content`.
- [ ] **Step 2: Run** `--filter DeviceIntegrationEventTests` — Expected: FAIL (no rows / does not compile).
- [ ] **Step 3: Implement** the events, translators and the two handler changes.
- [ ] **Step 4: Run** the filter, then the whole `IntegrationTests.All` — Expected: PASS (existing outbox, soft-delete and device tests unaffected).
- [ ] **Step 5: Commit** "Publish device created and deleted from DeviceManagement".

### Task 4: MeterProfile, key protection, and the event consumers

**Files:**
- Create: `Domain/MeterProfiles/MeterProfile.cs`, `IMeterProfileRepository.cs`.
- Create: `Infrastructure.Data` entity configuration, `MeterKeyProtector` (Data Protection, purpose `Sergin.Connector.MeterKeys`), value converter for `MeterKeys`, `DataProtectionKeys` set on `ConnectorDbContext` (`IDataProtectionKeyContext`), migration `AddMeterProfiles`.
- Create: `Application/MeterProfiles/Events/DeviceCreatedConsumer.cs`, `DeviceDeletedConsumer.cs` (both `InboxIntegrationEventHandler<..., IConnectorUnitOfWork>`).
- Create: `Application/ConnectionSettingsAggregate/Commands/Delete` validator rule: refused while a live profile uses the record.
- Modify: `ConnectorModule.AddServices` (`AddDataProtection().SetApplicationName("Sergin.MeterMinder").PersistKeysToDbContext<ConnectorDbContext>()`); `Directory.Packages.props` (`Microsoft.AspNetCore.DataProtection.EntityFrameworkCore` 10.0.14).
- Test: `tests/Sergin.MeterMinder.IntegrationTests.All/Connector/MeterProfileLifecycleTests.cs`, `MeterKeyProtectionTests.cs`.

**Interfaces:**
- Produces:
  - `MeterProfile.Open(DeviceReference deviceId, ConnectionSettingsId settingsId, LogicalDeviceName? name)`; `Rename(LogicalDeviceName name)` (also sets `SystemTitle` from the name); `UseSettings(ConnectionSettingsId)`; `SetKeys(MeterKey? encryption, MeterKey? authentication, MeterKey? master)` (a null keeps the stored key); `MeterProfileStatus Status` (`Pending`/`Ready`; Retired = soft-deleted); `uint HighestPushCounter`; `DateTime? LastReadAtUtc`.
  - Value objects: `MeterProfileId(Guid)`, `DeviceReference(Guid)`, `LogicalDeviceName(string)` (16 chars, FID2 §4.2; `static bool IsValid(string)`), `SystemTitle(byte[])` derived by `SystemTitle.From(LogicalDeviceName)` (FID2 §4.1, the inverse of `PushAuthenticator.TitleMatchesName`), `MeterKey(byte[])` (16 bytes).
  - Table `cn.meter_profile`: `device_id`, `logical_device_name`, `system_title` (`bytea`) each unique among live rows; key columns hold protected bytes.
  - Created consumer: settings = `GetDefaultAsync` (model mapping arrives in Task 5); name pre-filled when `LogicalDeviceName.IsValid(DeviceIdText)`; no settings record at all → profile not opened and a warning logged (redelivery after a default exists then opens it, since the inbox row is not recorded when the handler throws: throw `InvalidOperationException` to make the relay retry).
  - Deleted consumer: `Remove` (soft delete) the profile with that `DeviceReference`; none → no-op.

- [ ] **Step 1: Write the failing tests:**
  - `MeterProfileLifecycleTests`: `DeviceCreated_OpensAPendingProfile_WithTheDefaultSettings`; `DeviceCreated_WithAnFid2DeviceId_PrefillsTheName`; `DeviceCreated_DeliveredTwice_OpensOneProfile` (deliver the same envelope twice through `InProcessIntegrationEventDispatcher`); `DeviceDeleted_RetiresTheProfile`; `ADeviceRecreatedWithTheSameDeviceId_OpensANewProfile`; `DeleteConnectionSettings_InUse_IsAValidationError`. Drive with real `CreateDevice`/`DeleteDevice` sends plus a manual relay pass (`OutboxRelayTests` shape).
  - `MeterKeyProtectionTests`: `SetKeys_StoresProtectedBytes` (raw `SELECT` of the key column is not the 16 key bytes and is longer); `SetKeys_RoundTripsThroughAFreshContext`; `Status_IsReady_OnlyWithNameAndAllThreeKeys`.
- [ ] **Step 2: Run** `--filter "MeterProfileLifecycleTests|MeterKeyProtectionTests"` — Expected: FAIL (does not compile).
- [ ] **Step 3: Implement** as listed; the migration adds both tables (`meter_profile`, `data_protection_keys`).
- [ ] **Step 4: Run** the filter, then the whole suite — Expected: PASS.
- [ ] **Step 5: Commit** "Open meter profiles from device events and protect their keys".

### Task 5: Meter profile pages, Set keys, model defaults, open missing profiles

**Files:**
- Create Contracts/Configurations/Application slices: `GetOne`, `GetList` (status filter; search by name; never selects key columns; `KeysSet` bools), `GetAudit`, `Update` (name + settings), `SetKeys`, `OpenMissing` (an `ISystemCommand`-free collection command: pages DeviceManagement's `GetDeviceListQueryCommand` through `ISender` and opens Pending profiles for devices with none); `MeterProfilePermissions` (`permission.cn.meters.read`, `.update`, `.keys`), `MeterProfileTexts`, `MeterProfileAggregateFeatureConfiguration`, `MeterProfileViewConfiguration`.
- Create: model defaults on `ConnectionSettings`: value list `DeviceModelIds` (`IAddValueCommand`/`IRemoveValueCommand` slices `AddModelDefault`, `RemoveModelDefault`), table `cn.connection_settings_model` with a unique `device_model_id` among live settings; `IConnectionSettingsRepository.GetForModelAsync(Guid deviceModelId, CancellationToken)`; created consumer uses it before the default. Migration `AddModelDefaults`.
- Create: `Presentation.Blazor/MeterProfiles/Components/SetKeysDialog.razor{,.cs}` (three write-only `InputType.Password` fields, blank keeps the key) if the generated form cannot render a write-only field.
- Test: `tests/Sergin.MeterMinder.IntegrationTests.All/Connector/MeterProfileCommandTests.cs`, `MeterProfilePageTests.cs`.

**Interfaces:**
- Consumes: Task 4's `MeterProfile` behaviours; DeviceManagement's `GetDeviceListQueryCommand`/`GetDeviceListItem(Guid Id, string DeviceId, Guid DeviceModelId, ...)`, `GetManufacturerListQueryCommand`, `GetDeviceModelListQueryCommand` for the model picker.
- Produces: `SetMeterKeysCommand(MeterProfileId Id, string? EncryptionKeyHex, string? AuthenticationKeyHex, string? MasterKeyHex)` requiring `permission.cn.meters.keys`; `MeterProfileQueryResponse(Guid Id, Guid DeviceId, string? LogicalDeviceName, string? SystemTitleHex, Guid ConnectionSettingsId, string ConnectionSettingsName, string Status, bool EncryptionKeySet, bool AuthenticationKeySet, bool MasterKeySet, long HighestPushCounter, DateTime? LastReadAtUtc)`.

- [ ] **Step 1: Write the failing tests:** `SetKeys_WithoutTheKeysPermission_IsForbidden` (a scenario user with `meters.update` only); `SetKeys_ABlankField_KeepsTheStoredKey`; `SetKeys_NotThirtyTwoHex_IsAValidationError`; `Rename_ATakenName_IsAValidationError`; `GetOne_NeverCarriesKeyBytes` (reflection over `MeterProfileQueryResponse`: no `byte[]` or key-named string property); `DeviceCreated_ForAMappedModel_UsesThatModelsSettings`; `OpenMissing_OpensOneProfilePerDeviceWithout_AndIsIdempotent`; `MeterProfilePageTests`: list and detail render, detail shows "set"/"not set".
- [ ] **Step 2: Run** `--filter "MeterProfileCommandTests|MeterProfilePageTests"` — Expected: FAIL.
- [ ] **Step 3: Implement** the slices and pages (`/cn/meter-profiles`, `/cn/meter-profiles/{Id:guid}`, `/{Id:guid}/edit`); add the routes to `PseudoLocaleSweepTests` and the new texts/commands to the pins.
- [ ] **Step 4: Run** the filter, then the whole suite — Expected: PASS.
- [ ] **Step 5: Commit** "Add meter profile pages, key entry and model defaults".

### Task 6: The listener moves into the module and reads profiles

**Files:**
- Move (git mv) from `src/Hosts/Sergin.MeterMinder.Hosts.Connector/{Identification,Reading,ConnectorFrames.cs}` to `src/Modules/Connector/Sergin.MeterMinder.Connector.Infrastructure/Dlms/` (namespace `Sergin.MeterMinder.Connector.Infrastructure.Dlms`); `PushCounters` is deleted.
- Create: `Infrastructure/Dlms/IMeterDirectory.cs`, `EfMeterDirectory.cs`, `ConnectorListenerExtensions.cs`, `ConnectorListenerOptions.cs` (+ validator: `Port`, `ReceiveTimeoutSeconds` only).
- Modify: `MeterProfile` gains `RecordRead(MeterReadValues values, DateTime readAtUtc)` raising `MeterReadDomainEvent`; Contracts gain `[IntegrationEventName("cn.meter.read.v1")] MeterReadIntegrationEvent(Guid Id, DateTime OccurredOnUtc, Guid DeviceId, string LogicalDeviceName, DateTimeOffset MeterClock, string SerialNumber, long ActiveEnergyImportWh)` and its translator.
- Modify: `src/Hosts/Sergin.MeterMinder.Hosts.Connector/Program.cs` (`AddServiceDefaults("connector")`, `AddSerginWorker([new ConnectorModule()], "connector")`, `AddConnectorListener()`), its csproj (reference the Connector composition root and `Hosts.Worker`, drop Sergin.Dlms), appsettings (drop keys and title; add connection string placeholder), `ConnectorOptions.cs` deleted.
- Modify tests: `tests/Sergin.MeterMinder.Connector.IntegrationTests` (`Support/InMemoryMeterDirectory.cs` new; `ConnectorAndFleet` builds the listener with it; existing tests keep their assertions).
- Test: `tests/Sergin.MeterMinder.IntegrationTests.All/Connector/EfMeterDirectoryTests.cs`; `tests/Sergin.MeterMinder.Connector.IntegrationTests/Connector/IdentificationTests.cs` additions.

**Interfaces:**
- Produces:
  ```csharp
  public interface IMeterDirectory
  {
      Task<MeterEndpoint?> FindReadyAsync(byte[] systemTitle, CancellationToken cancellationToken);
      Task<bool> TryAcceptPushCounterAsync(Guid profileId, uint counter, CancellationToken cancellationToken);
      Task RecordReadAsync(Guid profileId, MeterReading reading, CancellationToken cancellationToken);
  }
  public sealed record MeterEndpoint(Guid ProfileId, string LogicalDeviceName, byte[] EncryptionKey, byte[] AuthenticationKey,
      ushort ClientSap, string ClientSystemTitle, byte SecurityPolicy, TimeSpan IdentificationTimeout, TimeSpan ResponseTimeout, ushort MaxPduSize);
  public static IHostApplicationBuilder AddConnectorListener(this IHostApplicationBuilder builder); // section Sergin:Connector
  ```
  - `EfMeterDirectory` opens its own DI scope per call (singleton-safe). `TryAcceptPushCounterAsync` is one `ExecuteUpdateAsync` with `WHERE id = @id AND highest_push_counter < @counter`, true when one row changed. `FindReadyAsync` returns null when the profile is Pending, Retired, or a key fails to unprotect (log `connector.keys.unreadable` with the profile id).
  - Identification: read the title from the 0xDB header, `FindReadyAsync`, `PushAuthenticator.Open` with that endpoint's keys, title/name check, `TryAcceptPushCounterAsync`; refusals are `Result.Error` with the reason. The provider stores the endpoint per connection id so `IDeviceConfigurationProvider.GetConfig(name)` builds from it without a second lookup.
  - The identification timeout comes from the listener options' default until the title is known (a first frame cannot wait on settings it has not found yet): `ConnectorListenerOptions.IdentificationTimeoutSeconds` stays.

- [ ] **Step 1: Write the failing tests:**
  - Loopback (`IdentificationTests`): `UnknownSystemTitle_IsRefused`; `PendingProfile_IsRefused`; `KeysThatCannotBeRead_RefuseOnlyThatMeter` (directory returns null for one title; another meter on the same listener is read); `ReplayAfterRestart_IsRefused` (the in-memory directory survives a Connector restart, push replayed); existing `FirstContact`/`Restart` end-to-end tests pass with a seeded directory.
  - Postgres (`EfMeterDirectoryTests`): `FindReady_ReturnsTheEndpointWithUnprotectedKeys`; `FindReady_PendingOrRetired_ReturnsNull`; `TryAcceptPushCounter_TwoConcurrentCallsWithOneCounter_AcceptExactlyOne`; `TryAcceptPushCounter_ALowerCounter_IsRefused`; `RecordRead_WritesACnMeterReadOutboxRow`.
- [ ] **Step 2: Run** both projects' filters — Expected: FAIL (does not compile).
- [ ] **Step 3: Implement** the move and the seam. Run `dotnet build Sergin.MeterMinder.slnx` — Expected: 0 warnings.
- [ ] **Step 4: Run** `dotnet test tests/Sergin.MeterMinder.Connector.IntegrationTests`, `dotnet test src/Libraries/Dlms/Sergin.Dlms.Tests/Sergin.Dlms.Tests.csproj`, and `IntegrationTests.All` — Expected: all pass.
- [ ] **Step 5: Commit** "Move the listener into the Connector module and read meter profiles".

### Task 7: Development seeding, Compose, start check, docs

**Files:**
- Create: `Infrastructure/Dlms/ConnectorDevSeeder.cs` (Development only, when `Sergin:Connector:DevSeed:Count > 0`): one default settings record "FID2 development" (SAP 1, title from `DevSeed:ClientSystemTitle`, policy 3) if none, and Ready profiles for `DevSeed:NamePrefix` (8 chars, e.g. `SRG00107`) + serials `FirstSerial ..+Count`, keys from `DevSeed:*KeyHex`; idempotent by name.
- Create: `Infrastructure/Dlms/ConnectorSchemaCheck.cs` (`IHostedService` first in the listener: fails start with "The cn schema is missing: start Hosts.All in Development once, or apply the Connector migrations." when `cn.meter_profile` does not exist).
- Modify: `src/Hosts/Sergin.MeterMinder.Hosts.Connector/appsettings.Development.json` (DevSeed matching the simulator's defaults and `TestKeys`), `docker-compose/docker-compose.yml` (`sergin.connector`: connection string, depends on the app container), `src/Hosts/Sergin.MeterMinder.Hosts.Connector/README.md`, `.claude/CLAUDE.md` (module list, five modules, `cn`, worker host, test locations), `src/Modules/Connector/CLAUDE.md` (new).
- Test: `tests/Sergin.MeterMinder.IntegrationTests.All/Connector/ConnectorDevSeederTests.cs`; `tests/Sergin.MeterMinder.Connector.IntegrationTests/Hosting/SchemaCheckTests.cs` is not possible without Postgres, so the start check is tested in `IntegrationTests.All` (`SchemaCheck_PassesWhenMigrated`).

- [ ] **Step 1: Write the failing tests:** `DevSeed_CreatesReadyProfilesForTheSimulatorRange` (count, names, `Status == Ready`); `DevSeed_RunTwice_AddsNothing`; `SchemaCheck_PassesWhenMigrated`.
- [ ] **Step 2: Run** `--filter "ConnectorDevSeederTests|SchemaCheck"` — Expected: FAIL.
- [ ] **Step 3: Implement**, then update the docs and Compose.
- [ ] **Step 4: Run** all three test projects — Expected: all pass. Manual check: `docker compose ... up` for the database, `dotnet run` Hosts.All once (migrates), then the Connector host and the simulator with 100 meters: the Connector log shows 100 reads and `cn.meter_profile.highest_push_counter` > 0 for each.
- [ ] **Step 5: Commit** "Seed development meter profiles and document the Connector module".
