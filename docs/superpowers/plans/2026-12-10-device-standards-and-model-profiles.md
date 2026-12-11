# Device Standards and Device Model Profiles Implementation Plan (PR 3)

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Each DeviceManagement device model gets a Connector model profile. The profile holds the model's device standard (Generic or FID2), its default connection profile and its default keys. Device profiles inherit these values, and their Ready/Pending state is stored and computed in C# only.

**Architecture:** `IDeviceStandard` strategies (`GenericStandard`, `Fid2Standard`) in `Connector.Domain/DeviceStandards/` hold every naming and system-title rule. A new `DeviceModelProfile` aggregate replaces `cn.connection_profile_model`. `DeviceProfile` gets `DeviceModelId`, a nullable `ConnectionProfileId`, inherited keys, and stored `Status`/`PendingReason`. Two domain events do the work inside the same save:
- `DeviceProfileChanged` re-runs readiness for that profile.
- `DeviceModelProfileChanged` fans out to the model's device profiles. It resets push counters and re-runs readiness atomically with the model save.

The listener resolves the effective values.

**Tech Stack:** .NET 10, EF Core + Npgsql (snake_case), Dapper raw-SQL reads, MediatR, FluentValidation, MudBlazor generated views, xUnit + Testcontainers.

**Spec:** `docs/superpowers/specs/2026-12-09-device-standards-and-model-profiles-design.md`, section "PR 3". Read the whole section before Task 1. The spec says `cn.known_device`; PR 2 named that table `cn.device` (plus `cn.device_model` and `cn.manufacturer`). Use the PR 2 names.

**Base:** branch `model-profiles`, stacked on `dm-copy` (PR #84). Worktree `.claude/worktrees/model-profiles`, submodules initialized.

## Global Constraints

- Build: `TreatWarningsAsErrors`, `AnalysisMode=All`, SonarAnalyzer. Every task ends with `dotnet build Sergin.MeterMinder.slnx` clean.
- Scaffolded migration `.cs`: convert to a file-scoped namespace (IDE0161). Keep the BOM the migration files carry. New test files have no BOM. Every file uses CRLF.
- Ids are `Guid.CreateVersion7()`. Value objects implement `IValueObject` / `IValueObject<T>`.
- Stored standard codes are exactly `generic` and `fid2`. An unknown stored code is a load error naming the code. It never becomes Generic silently.
- `LogicalDeviceName` is 1–16 characters. `SystemTitle` is exactly 8 bytes. The FID2 rules live only in `Fid2Standard`.
- Generic name: 1–16 printable ASCII characters (0x20–0x7E). FID2 name: today's `LogicalDeviceName.IsValid` shape. FID2 title: today's `SystemTitle.From` (§4.1).
- Readiness:
  - Ready (Generic) = name, system title and the three effective keys.
  - Ready (FID2) = name valid for FID2, a derived title no other live profile holds, and the three effective keys.
  - The rule is computed in C# only and never repeated in SQL.
- Effective values: connection profile = own ?? model's ?? the default connection profile. Each key = own ?? model's.
- Counter rule: `HighestPushCounter` becomes null when the **effective** encryption or authentication key changes, in any of four cases:
  - an own key is set to a value different from the effective one;
  - an own key is cleared;
  - a model default changes while the profile inherits it;
  - the device moves to a model with different defaults while it inherits.
- Names are never rewritten by a standard change.
- Permissions:
  - `permission.cn.device-model-profiles.read` "View device model profiles"
  - `permission.cn.device-model-profiles.update` "Choose device models' standard and connection profile"
  - `permission.cn.device-model-profiles.keys` "Set device models' default keys"
- Route `/cn/device-model-profiles` (list), `/cn/device-model-profiles/{id}` (detail), `/cn/device-model-profiles/{id}/edit`.
- Keys never print: every command carrying key hex overrides `ToString`, as `SetDeviceKeysCommand` does.
- When a task's change breaks a pin, update the pin in that same task. The pins: `Commands/Types/MigrationPinTests`, `ModuleCommandConfigurationTests` count, `Localization/catalog-keys.txt` (LC_ALL=C sort, CRLF), the permission catalogue tests, and the `PseudoLocaleSweepTests` routes.
- Commits: plain messages. The repo's CLAUDE.md forbids a `Co-Authored-By: Claude` trailer, and it takes precedence.
- Test command for a task (needs Docker):
  `dotnet test tests/Sergin.MeterMinder.IntegrationTests.All/Sergin.MeterMinder.IntegrationTests.All.csproj --filter "FullyQualifiedName~Connector" > <workspace>/t.log; tail -5 <workspace>/t.log`

## Review Focus

1. **A model profile and a device profile added in the same save** (sync, dev seed). Readiness must see the model profile that is not yet in the database. Expected: the device is judged against that model's standard and keys. Test: `Reassess_SeesModelProfileAddedInTheSameSave` (Task 4).
2. **A FID2 derived title already held by a Generic profile's entered title.** Expected: the FID2 profile stays Pending `SystemTitleInUse`, its title stays null, and the save succeeds; it is not a 23505. Test: `StandardChange_DerivedTitleHeldElsewhere_PendingSystemTitleInUse` (Task 5).
3. **Rows that predate PR 3.** Their `device_model_id` is null and their status was computed once by the migration SQL. Expected: Sync fills `device_model_id` from the copy and re-runs readiness for every live device profile. Test: `Sync_FillsModelIdAndReassessesExistingProfiles` (Task 3).
4. **A model removed while device profiles inherit its keys.** Expected: those profiles are re-assessed in the same save and become Pending `KeyMissing`. A profile with all three own keys stays Ready. Test: `ModelRemoved_ReassessesItsDeviceProfiles` (Task 3).
5. **A system title entered on a device of a FID2 model.** Expected: refused with `DeviceProfiles.SystemTitleDerived`, nothing saved. A blank title is accepted. Test: `Update_EnteredTitleUnderFid2_Refused` (Task 4).

---

### Task 1: Device standards (domain, no database)

**Files:**
- Create: `src/Modules/Connector/Sergin.MeterMinder.Connector.Domain/DeviceStandards/{IDeviceStandard,DeviceStandardCode,DeviceStandards,GenericStandard,Fid2Standard,DeviceStandardErrorKeys}.cs`
- Modify: `Connector.Domain/DeviceProfiles/DeviceProfile.cs` (`LogicalDeviceName`, `SystemTitle` become plain; `Rename` derives the title through `DeviceStandards.Fid2` until Task 4)
- Modify: every caller of `LogicalDeviceName.IsValid` / `SystemTitle.From`. The known callers are `UpdateDeviceProfileCommandValidator`, `DeviceCreatedConsumer`, `ConnectorDevSeeder`, `ConnectorDevSeedOptions` and the `Connector.IntegrationTests` simulator. Switch each one to `Fid2Standard.IsFid2Name` / `Fid2Standard.Derive`; behaviour stays unchanged in this task.
- Modify: `Connector.Application.Configurations/DeviceProfiles/DeviceProfileTexts.cs`. Declare the error texts `NameInvalidForStandard` ("'{PropertyName}' is not a valid name for this device standard.") and `SystemTitleRequired` ("A system title is required for this device standard.").
- Test: `tests/Sergin.MeterMinder.IntegrationTests.All/Connector/DeviceStandardTests.cs` (no fixture, no collection attribute)

**Interfaces:**
- Produces:
  - `public enum DeviceStandardCode { Generic, Fid2 }`
  - `public static class DeviceStandardCodeText { string Of(DeviceStandardCode code); DeviceStandardCode Parse(string stored); }`
    - `Of` returns `"generic"` / `"fid2"`.
    - `Parse` throws `InvalidOperationException("Unknown device standard code '<stored>'.")` for any other text.
  - `public interface IDeviceStandard`:
    - `DeviceStandardCode Code { get; }`
    - `bool DerivesSystemTitle { get; }`
    - `ErrorOr<LogicalDeviceName> ValidateName(string value);`
    - `ErrorOr<SystemTitle> SystemTitleFor(LogicalDeviceName name, SystemTitle? entered);`
    - `LogicalDeviceName? NameFromDeviceId(string deviceIdText);`
    - No `TextDefinition Name`. Ruling: `TextDefinition` lives in `SharedKernel.Application`, which the Domain cannot reference. The picker's text comes from the enum's value texts (Task 5).
  - `public static class DeviceStandards { IDeviceStandard Generic; IDeviceStandard Fid2; IDeviceStandard Get(DeviceStandardCode code); }`
  - `Fid2Standard`:
    - `public static bool IsFid2Name(string? value)` (today's `IsValid` body)
    - `public static SystemTitle Derive(LogicalDeviceName name)` (today's `From` body; throws `ArgumentException` on a non-FID2 name)
  - `DeviceStandardErrorKeys.NameInvalid = "connector.device-profiles.errors.name-invalid-for-standard"` and `.SystemTitleRequired = "connector.device-profiles.errors.system-title-required"`. Check the real key prefix of `DeviceProfileTexts.Category` and match it.
  - Errors:
    - `Error.Validation("LogicalDeviceName", …, ErrorText.Of(NameInvalid))`.
    - `Error.Validation("SystemTitle", …, ErrorText.Of(SystemTitleRequired))`.
  - `LogicalDeviceName(string Value)` with `MinLength = 1`, `MaxLength = 16` and no `IsValid`. `SystemTitle` keeps its 8-byte constructor and loses `From`.

- [ ] **Step 1: Write the failing tests** in `DeviceStandardTests`:
  - `Generic_AcceptsNonFid2Name` — `DeviceStandards.Generic.ValidateName("meter-7")` is not an error.
  - `Generic_RefusesEmptyTooLongOrNonAscii` — `""`, 17 × `'a'` and `"Zähler"` are each `ErrorType.Validation` with code `LogicalDeviceName`.
  - `Generic_NeverPrefills` — `NameFromDeviceId("SRG0010710000001")` is null.
  - `Generic_TitleIsTheEnteredOne_AndRequired`:
    - an entered 8-byte title is returned as is;
    - a null entered title is an error with code `SystemTitle`.
  - `Fid2_RefusesNonFid2Name` — `"SRG2560710000001"` (device type 256) and `"srg0010710000001"` are errors.
  - `Fid2_DerivesTitle_IgnoringEntered` — the title for `SRG0010710000001` equals the bytes today's `SystemTitle.From` gives, `53 52 47 01 70 98 96 81` (serial 10000001 = 0x989681), whatever is entered.
  - `Fid2_PrefillsValidName_Only` — `"SRG0010710000001"` gives that name; `"MTR-1"` gives null.
  - `Codes_RoundTrip_AndUnknownCodeNamesIt`:
    - `Parse(Of(c)) == c` for both codes;
    - `Parse("foo")` throws an exception whose message contains `'foo'`.
- [ ] **Step 2: Run, expect a compile failure** (`DeviceStandards` not defined).
- [ ] **Step 3: Implement** the files above and move the FID2 bodies into `Fid2Standard`. Update every caller so the solution builds.
- [ ] **Step 4: Run** `--filter FullyQualifiedName~DeviceStandardTests`, then the Connector filter. Expected: all pass, with no behaviour change elsewhere.
- [ ] **Step 5: Commit** `Add the device standards and make the name and title plain value objects`.

---

### Task 2: DeviceModelProfile aggregate, schema, and removal of the model defaults

**Files:**
- Create in `Connector.Domain/DeviceModelProfiles/`: `DeviceModelProfile.cs` (with `DeviceModelProfileId`, `DeviceModelProfileChanged`) and `IDeviceModelProfileRepository.cs`.
- Create: `Connector.Domain/DeviceProfiles/DeviceKeyKind.cs` and `DeviceProfilePendingReason.cs`.
- Create in `Connector.Infrastructure.Data/DeviceModelProfiles/`: `DeviceModelProfileEntityTypeConfiguration.cs` and the converter `DeviceStandardCodeConverter` (string via `DeviceStandardCodeText`).
- Create: `Connector.Infrastructure/DeviceModelProfiles/Repositories/DeviceModelProfileRepository.cs`.
- Create: `Connector.Application.Configurations/DeviceModelProfiles/{DeviceModelProfileAggregateFeatureConfiguration,DeviceModelProfilePermissions,DeviceModelProfileTexts}.cs`.
- Create: migration `AddDeviceModelProfiles` in `Connector.Infrastructure.Data/Migrations/`.
- Modify: `DeviceProfile.cs` (the new stored properties, below), `DeviceProfileEntityTypeConfiguration`, and `ConnectorDbContext`'s `AggregateFeatures` (the new configuration is in the same assembly, so check nothing else is needed).
- Delete every AddModelDefault/RemoveModelDefault slice and the code around it:
  - Contracts, Configurations, Application handler and validator, WebApi endpoint and its mapping in `ConnectionProfileInstallationExtensions`;
  - `ModelDefaultsSlot.razor{,.cs}` and its line in `ConnectionProfileViewConfiguration`;
  - their texts in `ConnectionProfileTexts` / `ConnectionProfileUiTexts`;
  - `ConnectionProfile.DeviceModelIds`, `AddModelDefault`, `RemoveModelDefault`, `ClearModelDefaults` and the `deviceModelIds` field;
  - the owned model list in `ConnectionProfileEntityTypeConfiguration`;
  - `IConnectionProfileRepository.GetForModelAsync` (`DeviceCreatedConsumer` and Sync now use `GetDefaultAsync` only until Task 4);
  - the `DeviceModelIds` part of `ConnectionProfileQueryResponse` and its SQL;
  - the `ClearModelDefaults()` call in `DeleteConnectionProfileCommandHandler`.
- Keep `DeviceModelReference` where it is (the copy uses it).
- Modify: `DeleteConnectionProfileCommandValidator`. Refuse while a live device profile **or** model profile uses the connection profile (same `ConnectionProfileTexts.InUse` text).
- Modify tests: `ConnectionProfileTests` and `DeviceProfileCommandTests` (drop the model-default tests), and the pins.
- Test: `tests/.../Connector/DeviceModelProfileSchemaTests.cs` and `DeviceModelProfileMigrationTests.cs`.

**Interfaces:**
- Consumes: `DeviceStandardCode`, `DeviceStandardCodeText` (Task 1).
- Produces:
  - `public class DeviceModelProfile : AggregateRoot<DeviceModelProfileId>`:
    - properties: `DeviceModelReference DeviceModelId`, `DeviceStandardCode Standard`, `ConnectionProfileId? ConnectionProfileId`, `DeviceKey? EncryptionKey`, `AuthenticationKey`, `MasterKey`;
    - `static DeviceModelProfile Open(DeviceModelReference deviceModelId, DeviceStandardCode standard = DeviceStandardCode.Generic)`;
    - `void Update(DeviceStandardCode standard, ConnectionProfileId? connectionProfileId)`;
    - `void SetDefaultKeys(DeviceKey? encryption, DeviceKey? authentication, DeviceKey? master)` (null keeps);
    - `void ClearDefaultKey(DeviceKeyKind kind)`;
    - `DeviceKey? DefaultKey(DeviceKeyKind kind)`.
    - `Update`, `SetDefaultKeys` and `ClearDefaultKey` raise `DeviceModelProfileChanged` only when something changed.
  - `public sealed record DeviceModelProfileChanged(Guid Id, DateTime OccurredOnUtc, DeviceModelProfileId ProfileId, DeviceModelReference DeviceModelId, bool EncryptionChanged, bool AuthenticationChanged) : IDomainEvent`. `*Changed` means the stored default now differs from before.
  - `public enum DeviceKeyKind { Encryption, Authentication, Master }`
  - `public enum DeviceProfilePendingReason { NoName, NameInvalidForStandard, NoSystemTitle, SystemTitleInUse, KeyMissing }`
  - `IDeviceModelProfileRepository : IRepository<DeviceModelProfile, DeviceModelProfileId>`:
    - `Task<DeviceModelProfile?> GetByModelAsync(DeviceModelReference modelId, CancellationToken ct = default)`. It looks at `Set.Local` (Added/Modified, not Deleted) first, then the database, so a profile opened earlier in the same unit of work is found.
    - `Task<IReadOnlyDictionary<DeviceModelReference, DeviceModelProfile>> GetByModelsAsync(IReadOnlyCollection<DeviceModelReference> modelIds, CancellationToken ct = default)`, with the same Local rule.
    - `Task<bool> AnyUsingConnectionProfileAsync(ConnectionProfileId id, CancellationToken ct = default)`.
  - `DeviceModelProfilePermissions.Read/Update/Keys` (names and labels from Global Constraints). The feature configuration is `Audited().SoftDeletable().Versioned()` plus `.Permissions(...)`, `.Texts(DeviceModelProfileTexts.Category)` and `.Named(DeviceModelProfileTexts.Singular)` ("Device model profile").
  - `DeviceProfile` gains stored properties, set only by later tasks: `DeviceModelReference? DeviceModelId`, `DeviceProfileStatus Status { get; private set; }` (replaces the computed getter) and `DeviceProfilePendingReason? PendingReason`. `ConnectionProfileId` becomes `ConnectionProfileId?`. Until Task 4, a private `RefreshStatus()` applies today's rule (name + three own keys) after `Open`, `Rename` and `SetKeys`, so behaviour holds.
  - Table `cn.device_model_profile`:
    - columns `id`, `device_model_id uuid NOT NULL`, `standard text NOT NULL`, `connection_profile_id uuid NULL` (FK `RESTRICT` to `cn.connection_profile`), three key columns (`bytea`, the `DeviceKeyConverter` protection), plus the audit, soft-delete and version columns;
    - partial unique index `ix_device_model_profile_device_model_id` over live rows.
  - `cn.device_profile` changes:
    - `connection_profile_id` becomes nullable;
    - add `device_model_id uuid NULL`, index `ix_device_profile_device_model_id`;
    - add `status text NOT NULL` and `pending_reason text NULL` (enum names as strings, `HasConversion<string>()`).
  - Migration data steps, in this order (check the real column names of `cn.connection_profile_model` first):
    1. Insert one `generic` model profile per model id in `cn.connection_profile_model` whose connection profile is live, copying `connection_profile_id`. Use `created_by = '01920000-0000-7000-8000-00000000000f'`, `created_at_utc = now()`, `row_version = gen_random_uuid()`, `id = gen_random_uuid()`.
    2. Drop `cn.connection_profile_model`.
    3. `UPDATE cn.device_profile p SET device_model_id = d.device_model_id FROM cn.device d WHERE d.device_id = p.device_id`.
    4. Set `status`/`pending_reason` once by the old rule: `NoName` when the name is null, else `KeyMissing` when any key is null, else Ready with a null reason.
  - Ruling: `device_model_id` stays nullable. Profiles with no copy row cannot be backfilled, and a null model means "no model profile": Generic, no defaults. The spec allows that ("only if").

- [ ] **Step 1: Write the failing tests:**
  - `DeviceModelProfileSchemaTests`:
    - `Model_MapsTableColumnsAndIndex` reads the design-time model, as `DeviceProfileSchemaTests` does: table `device_model_profile`; the partial unique index above with filter `deleted_at_utc IS NULL`; `connection_profile_id` nullable on `device_profile`; `status` required.
    - `StoredUnknownStandard_FailsLoadNamingIt`: save a profile, `UPDATE cn.device_model_profile SET standard = 'foo'`, then load in a fresh scope. The thrown exception's message (inner chain included) contains `'foo'`.
  - `DeviceModelProfileMigrationTests.Migration_MovesModelDefaultsAndDropsTheTable`:
    - Create a scratch database in the container (`CREATE DATABASE cn_mig_<guid>`).
    - Resolve `ConnectorDbContext` from a scope and call `Database.SetConnectionString(<scratch>)`.
    - Migrate to `AddDeviceManagementCopy` through `GetService<IMigrator>().MigrateAsync("…_AddDeviceManagementCopy")`.
    - Insert one live connection profile, one `connection_profile_model` row for model M, one copy device on model M and one device profile.
    - Migrate to `AddDeviceModelProfiles`.
    - Assert:
      - one `generic` model profile for M with that connection profile;
      - `to_regclass('cn.connection_profile_model') IS NULL`;
      - the device profile's `device_model_id = M` and its `status` row matches the old rule.
    - Drop the scratch database in `finally`.
  - `ConnectionProfileTests.Delete_RefusedWhileAModelProfileUsesIt`: a model profile on the connection profile makes the delete a validation error carrying `ConnectionProfileTexts.InUse`.
- [ ] **Step 2: Run, expect failure** (types missing).
- [ ] **Step 3: Implement.**
  - Scaffold the migration with `dotnet ef migrations add AddDeviceModelProfiles --project src/Modules/Connector/Sergin.MeterMinder.Connector.Infrastructure.Data --startup-project src/Hosts/Sergin.MeterMinder.Hosts.All`.
  - Add the data SQL between the scaffolded operations in the order above, and convert the file to a file-scoped namespace.
  - Delete the model-default code and update the pins: `MigrationPinTests` loses `AddModelDefault`/`RemoveModelDefault`; update the command configuration count and `catalog-keys.txt`.
- [ ] **Step 4: Run** the Connector filter plus `--filter "FullyQualifiedName~Pin|FullyQualifiedName~ModuleCommandConfiguration|FullyQualifiedName~Catalog"`. Expected: all pass.
- [ ] **Step 5: Commit** `Add device model profiles and drop the connection profiles' model defaults`.

---

### Task 3: Opening and retiring model profiles (consumers and Sync)

**Files:**
- Modify: `Connector.Application/Devices/Events/DeviceModelAddedConsumer.cs`. Also open a model profile (Generic, nothing else) when the model has no live one and the copy write was not for a removed model. Same save.
- Modify: `DeviceModelRemovedConsumer.cs`. Remove (soft delete) the live model profile, if any.
- Modify: `DeviceProfiles/Commands/Sync/SyncFromDeviceManagementCommandHandler.cs`:
  - open a Generic model profile for every live DM model without one;
  - set `DeviceModelId` on every live device profile whose model id is null, from the device copy (`IDeviceRepository` batch read);
  - add `ModelProfilesOpened` to the response.
- Modify: `SyncFromDeviceManagementCommandResponse` → `(int DevicesCopied, int ModelsCopied, int ProfilesOpened, int ModelProfilesOpened)`, and the Sync page's success text if it prints the counts.
- Modify: `ConnectorDbContext.TrySaveSyncAsync`'s 23505 list. Add the `ix_device_model_profile_*` prefix so a racing consumer's insert is a `ChangedMeanwhile` conflict.
- Test: `tests/.../Connector/DeviceModelProfileLifecycleTests.cs`

**Interfaces:**
- Consumes: `DeviceModelProfile.Open`, `IDeviceModelProfileRepository.GetByModelAsync/GetByModelsAsync` (Task 2). The `DeviceCopyWriter` methods return bool when they wrote.
- Produces:
  - `IDeviceProfileRepository.GetLiveWithoutModelAsync(CancellationToken ct = default) : Task<IReadOnlyCollection<DeviceProfile>>` (tracked).
  - `IDeviceProfileRepository.GetByModelAsync(DeviceModelReference modelId, CancellationToken ct = default) : Task<IReadOnlyCollection<DeviceProfile>>` (tracked, Local Added first, live only). Task 5 uses it too.
  - `DeviceProfile.AttachToModel(DeviceModelReference modelId)`. Sets a null `DeviceModelId` only, and raises `DeviceProfileChanged` once Task 4 adds it.
  - Readiness after a model removal is Task 4's job: the removal raises nothing in Task 3. The Review Focus 4 test is written here and goes green in Task 4. Mark it `[Fact(Skip = "Task 4")]` now and remove the skip in Task 4.

- [ ] **Step 1: Write the failing tests** (helpers: `DeviceManagementCopyTests.DeliverAsync`, `DeviceProfileCommandTests.CreateModelAsync`/`CreateDeviceAsync`/`WaitForLiveProfileAsync`):
  - `ModelAdded_OpensGenericModelProfile`: deliver `DeviceModelAddedIntegrationEvent` and get one live model profile, `Standard == Generic`, no keys, no connection profile. Delivering the same message id again leaves one.
  - `ModelAdded_AfterRemoval_OpensNone`: removal before addition leaves the tombstone and no model profile.
  - `ModelRemoved_RetiresModelProfile`: the profile's `deleted_at_utc` is set.
  - `Sync_OpensMissingModelProfiles`: a DM model created with no Connector profile (consumers disabled the way `DeviceManagementCopyTests` does) gets one after Sync, and `ModelProfilesOpened` ≥ 1.
  - `Sync_FillsModelIdAndReassessesExistingProfiles` (Review Focus 3):
    - set a live profile's `device_model_id = NULL` and `status = 'Ready'` by SQL while it has no keys;
    - after Sync, `device_model_id` equals the copy's model and `status = 'Pending'`.
    - Skip with `"Task 4"` until readiness exists; drop the skip there.
  - `ModelRemoved_ReassessesItsDeviceProfiles` (Review Focus 4, skipped until Task 4):
    - a device inheriting all keys from a FID2 model profile is Ready;
    - after `removed.v1` it is Pending `KeyMissing`;
    - a second device with three own keys on the same model stays Ready.
- [ ] **Step 2: Run, expect failure.**
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** the Connector filter. Expected: pass (two skipped).
- [ ] **Step 5: Commit** `Open device model profiles from Device Management's models`.

---

### Task 4: Device profile inheritance and stored readiness

**Files:**
- Create: `Connector.Domain/DeviceProfiles/DeviceProfileReadiness.cs` (a pure static class).
- Create: `Connector.Application/DeviceProfiles/DeviceProfileReassessor.cs` (internal sealed, scoped; register it in `DeviceProfileInstallationExtensions`).
- Create: `Connector.Application/DeviceProfiles/Events/ReassessOnDeviceProfileChanged.cs`.
- Create: the `ClearDeviceKey` slice:
  - Contracts `DeviceProfiles/Commands/ClearKey/ClearDeviceKeyCommand{,Response}.cs`;
  - Configurations `…/ClearKey/ClearDeviceKeyCommandConfiguration.cs` (`RequirePermissions(DeviceProfilePermissions.Keys)`, `NotShown(x => x.Key)`);
  - Application handler and validator;
  - WebApi `DELETE /device-profiles/{id}/keys/{key}`.
- Modify: `DeviceProfile.cs`. Remove `RefreshStatus`; add the members below.
- Modify: `UpdateDeviceProfileCommand`, its handler and validator.
- Modify: `SetDeviceKeysCommandHandler`. Pass the model profile in.
- Modify: `DeviceCreatedConsumer`:
  - no connection profile needed and no throw;
  - open with the model id;
  - pre-fill through the model's standard (`NameFromDeviceId`), keeping the "a name another live profile holds is left out" rule;
  - delete `LogNoDefaultSettings`.
- Modify: `DeviceUpdatedConsumer`. When the copy write changed the model, re-point the live device profile in the same save (`MoveToModel`).
- Modify: Sync. Re-run readiness for every live device profile (Review Focus 3) through `DeviceProfileReassessor`, in the same save.
- Modify: `DeviceModelRemovedConsumer`. Re-assess the removed model's device profiles in the same save (Review Focus 4), passing a null model profile.
- Modify: `DeviceProfileQueryRepository`. `StatusSql` becomes `p.status`; select `p.pending_reason AS pendingReason`.
- Modify: `GetDeviceProfileListItem`/`DeviceProfileQueryResponse`. Add `DeviceProfilePendingReason? PendingReason`.
- Modify: `ConnectorDevSeeder`, only enough to compile (`Open` signature). Task 7 reshapes it.
- Test: `tests/.../Connector/DeviceProfileReadinessTests.cs` (no database) and `DeviceProfileInheritanceTests.cs`. Update `DeviceProfileLifecycleTests` (the "no default connection profile throws and retries" test becomes `Created_WithNoDefaultConnectionProfile_OpensPending`) and `DeviceProfileCommandTests`.

**Interfaces:**
- Consumes: Task 1 standards; `DeviceModelProfile`, `IDeviceModelProfileRepository.GetByModelAsync` (Task 2); `IDeviceProfileRepository.GetByModelAsync` (Task 3).
- Produces (Domain, `DeviceProfile`):
  - `static DeviceProfile Open(DeviceReference deviceId, DeviceModelReference? deviceModelId, LogicalDeviceName? name)`. Opens Pending `NoName` (or as later re-assessed) and raises `DeviceProfileChanged`.
  - `void Rename(LogicalDeviceName name)`. Name only; the title comes from readiness.
  - `void EnterSystemTitle(SystemTitle? title)`
  - `void UseConnectionProfile(ConnectionProfileId? id)` (null = inherit)
  - `void SetKeys(DeviceKey? encryption, DeviceKey? authentication, DeviceKey? master, DeviceModelProfile? model)`. Null keeps; it forgets the counter when a given key differs from the current **effective** key.
  - `void ClearKey(DeviceKeyKind kind, DeviceModelProfile? model)`. Forgets the counter when kind is Encryption/Authentication and the own key differs from `model?.DefaultKey(kind)`.
  - `void MoveToModel(DeviceModelReference deviceModelId, DeviceModelProfile? from, DeviceModelProfile? to)`. For each of Encryption/Authentication where the own key is null and `from?.DefaultKey(k) != to?.DefaultKey(k)`, it forgets the counter.
  - `void ForgetPushCounterIfInheriting(bool encryptionChanged, bool authenticationChanged)`. Raises nothing.
  - `DeviceKey? EffectiveKey(DeviceKeyKind kind, DeviceModelProfile? model)` and `ConnectionProfileId? EffectiveConnectionProfileId(DeviceModelProfile? model)` (own ?? model's; the global default is the caller's).
  - `void ApplyReadiness(DeviceProfileReadinessResult result, bool standardDerivesTitle)`. Sets `Status` and `PendingReason`, and `SystemTitle = result.SystemTitle` when `standardDerivesTitle`. Raises nothing.
  - Every mutator above except `ForgetPushCounterIfInheriting`, `ApplyReadiness` and `RecordRead` raises `DeviceProfileChanged(Guid Id, DateTime OccurredOnUtc, DeviceProfileId ProfileId) : IDomainEvent` (`DateTime.UtcNow`, as `MarkDefault` does).
  - `public sealed record DeviceProfileReadinessResult(DeviceProfileStatus Status, DeviceProfilePendingReason? Reason, SystemTitle? SystemTitle) : IValueObject`
  - `public static class DeviceProfileReadiness { static DeviceProfileReadinessResult Evaluate(DeviceProfile profile, DeviceModelProfile? model, IDeviceStandard standard, bool derivedTitleHeldByOther); }`. The first failing check wins:
    1. no name → `NoName`;
    2. `standard.ValidateName(name.Value)` fails → `NameInvalidForStandard`;
    3. for a deriving standard, `derivedTitleHeldByOther` → `SystemTitleInUse` (title null), else the derived title;
    4. for a non-deriving standard, a null stored title → `NoSystemTitle`;
    5. any of the three effective keys null → `KeyMissing`;
    6. else Ready.
    - Results 1–2 carry title null under a deriving standard, and the stored title under Generic.
- Produces (Application):
  - `DeviceProfileReassessor.ReassessAsync(DeviceProfile profile, DeviceModelProfile? model, CancellationToken ct)`:
    - standard = `DeviceStandards.Get(model?.Standard ?? Generic)`;
    - when the standard derives and the name is valid for it, derive the title and query `IDeviceProfileRepository.IsSystemTitleTakenByOtherAsync(SystemTitle title, DeviceProfileId exceptId, ct)` (new: live rows only);
    - then `profile.ApplyReadiness(DeviceProfileReadiness.Evaluate(...), standard.DerivesSystemTitle)`.
  - `ReassessOnDeviceProfileChanged : IDomainEventHandler<DeviceProfileChanged>` finds the profile with `IDeviceProfileRepository.GetAsync` (FindAsync sees Added rows), loads its model profile with `GetByModelAsync` (Local first) and calls the reassessor.
  - `UpdateDeviceProfileCommand(DeviceProfileId Id, LogicalDeviceName? LogicalDeviceName, string? SystemTitleHex, ConnectionProfileId? ConnectionProfileId)`. A null name keeps the stored one; a null/blank title keeps the stored one; a null connection profile = inherit.
  - The validator, with the standard of the profile's model profile (Generic when none):
    - the name passes `standard.ValidateName` (message `DeviceProfileTexts.NameInvalidForStandard`) and is free among others (existing rule);
    - a non-blank `SystemTitleHex` is 16 hex digits;
    - a non-blank title is refused with `DeviceProfileTexts.SystemTitleDerived` ("The system title follows from the name for this device standard.") when the standard derives, and must be free (`IsSystemTitleTakenByOtherAsync`) otherwise;
    - `ConnectionProfileId` `MustExistIn` when not null.
  - `ClearDeviceKeyCommand(DeviceProfileId Id, DeviceKeyKind Key) : ICommand<ClearDeviceKeyCommandResponse>, ITransitionCommand<DeviceProfile, DeviceProfileId>`. Version-guarded by its type (add it to `MigrationPinTests`). The validator is Id not empty plus `IsInEnum`.

- [ ] **Step 1: Write the failing tests.**
  - `DeviceProfileReadinessTests`: one test per result row above under each standard, built with `DeviceProfile.Open` + domain calls and no database:
    - `Generic_NoTitle_PendingNoSystemTitle`
    - `Fid2_InvalidName_PendingNameInvalid`
    - `Fid2_TitleHeld_PendingSystemTitleInUse_TitleNull`
    - `InheritedKeys_CountAsSet`
    - `OwnKeyWinsOverModel`
    - `AllPresent_Ready`
  - Counter-rule tests go in `DeviceProfileInheritanceTests`, because `HighestPushCounter` can only be set through `EfDeviceDirectory.TryAcceptPushCounterAsync`. Each test accepts counter 5 first, then asserts the counter is null or still 5:
    - `SetKeys_SameAsEffective_KeepsCounter`
    - `SetKeys_DifferentFromEffective_ForgetsCounter`
    - `ClearKey_DifferentFromModel_ForgetsCounter`
    - `ClearKey_SameAsModel_KeepsCounter`
    - `MoveToModel_InheritingDifferentDefaults_ForgetsCounter`
    - `MoveToModel_OwnKeys_KeepsCounter`
  - `DeviceProfileInheritanceTests` (Postgres):
    - `Created_OnFid2ModelWithDefaultKeys_IsReady`: a model profile set to Fid2 with three default keys, then a DM device `SRG0010710000042` created → the profile has the name pre-filled, `status = 'Ready'`, and the title equals `Fid2Standard.Derive(name)`.
    - `Created_OnGenericModel_NoPrefill_PendingNoName`.
    - `Created_WithNoDefaultConnectionProfile_OpensPending`: no connection profile exists at all → the profile opens and nothing throws.
    - `Reassess_SeesModelProfileAddedInTheSameSave` (Review Focus 1): in one scope, `Insert(DeviceModelProfile.Open(m, Fid2)` + `SetDefaultKeys(...))`, then `Insert(DeviceProfile.Open(d, m, name))`, then one `SaveChangesAsync` → Ready.
    - `Update_EnteredTitleUnderFid2_Refused` (Review Focus 5): `ErrorType.Validation` with code `SystemTitle`, and the row is unchanged.
    - `Update_GenericWithEnteredTitle_BecomesReady`.
    - `ClearKey_FallsBackToModelDefault`: after clearing, still Ready, and the counter is null when own ≠ default.
    - `DeviceUpdated_ModelMove_RepointsAndAppliesCounterRule`: deliver `DeviceUpdatedIntegrationEvent` with another model whose defaults differ → `device_model_id` changes and `highest_push_counter` is null.
  - Remove the skips from Task 3's two tests.
- [ ] **Step 2: Run, expect failure.**
- [ ] **Step 3: Implement.**
  - The generated edit form must offer an empty choice for the nullable `ConnectionProfileId` picker. If the generated form refuses or cannot clear a nullable reference, record a ruling and keep inheriting reachable through a `Clear connection profile` transition on the detail page.
  - Update pins: `MigrationPinTests` (+`ClearDeviceKey`), the configuration count and `catalog-keys.txt`.
- [ ] **Step 4: Run** the Connector filter and the pin tests. Expected: all pass, with no skips left.
- [ ] **Step 5: Commit** `Inherit device profile keys and connection profile from the model profile and store readiness`.

---

### Task 5: Model profile commands, fan-out and pages

**Files:**
- Create the Contracts, Configurations, Application (handler + validator) and WebApi files for these slices under `DeviceModelProfiles/Commands/`:
  - `Update`: `UpdateDeviceModelProfileCommand`, `PUT /device-model-profiles/{id}`.
  - `SetKeys`: `SetDefaultKeysCommand`, `PUT /device-model-profiles/{id}/keys`.
  - `ClearKey`: `ClearDefaultKeyCommand`, `DELETE /device-model-profiles/{id}/keys/{key}`.
  - `GetList`: `GetDeviceModelProfileListQueryCommand`, `GetDeviceModelProfileListItem`, `DeviceModelProfileListFields` + list validator.
  - `GetOne`: `GetDeviceModelProfileByIdQueryCommand`, `DeviceModelProfileQueryResponse`.
  - `GetAudit`: `GetDeviceModelProfileAuditQueryCommand`.
- Create: `Connector.Infrastructure/DeviceModelProfiles/Repositories/Queries/DeviceModelProfileQueryRepository.cs`. Joins `cn.device_model m`, `cn.manufacturer f`, `cn.connection_profile c` (LEFT), filters `deleted_at_utc IS NULL` on its own table, list through `ListQuerySql.Apply`.
- Create: `Sergin.MeterMinder.Connector/DeviceModelProfiles/DeviceModelProfileInstallationExtensions.cs`; call it from `ConnectorModule`.
- Create: `Connector.Application/DeviceModelProfiles/Events/FanOutOnDeviceModelProfileChanged.cs`.
- Create in `Connector.Presentation.Blazor/DeviceModelProfiles/`:
  - `DeviceModelProfileViewConfiguration.cs` and `DeviceModelProfileUiTexts.cs`;
  - `Pages/{List,Detail,Edit}Page.razor{,.cs}`;
  - `Components/DeviceModelProfileKeysSlot.razor{,.cs}` + `SetDefaultKeysDialog.razor{,.cs}`, copied from `DeviceProfileKeysSlot`/`SetKeysDialog`, with a Clear button per set key.
- Modify: `ConnectorNavigation.cs`. Add a `DeviceModelProfiles` entry, `RequiredPermission: DeviceModelProfilePermissions.Read`, icon `Icons.Material.Filled.Category`, ordered after Device profiles.
- Test: `tests/.../Connector/DeviceModelProfileCommandTests.cs` and `DeviceModelProfilePageTests.cs`. Add the routes to `PseudoLocaleSweepTests` and the pages to `Shell/ModulePageRenderingTests` if that is where Connector pages are listed.

**Interfaces:**
- Consumes: `DeviceModelProfile` (Task 2); `DeviceProfile.ForgetPushCounterIfInheriting`, `DeviceProfileReassessor.ReassessAsync`, `IDeviceProfileRepository.GetByModelAsync` (Tasks 3–4).
- Produces:
  - `UpdateDeviceModelProfileCommand(DeviceModelProfileId Id, DeviceStandardCode Standard, ConnectionProfileId? ConnectionProfileId) : ICommand<…Response>, IUpdateCommand<DeviceModelProfile, DeviceModelProfileId>`. Permission Update. `Standard` renders as a select through the enum's value texts, declared in `DeviceModelProfileTexts` ("Generic", "FID2").
  - `SetDefaultKeysCommand(DeviceModelProfileId Id, string? EncryptionKeyHex, string? AuthenticationKeyHex, string? MasterKeyHex) : ITransitionCommand<…>`. Permission Keys; keys `NotShown`; `ToString` hides the keys; the validator is the `SetDeviceKeysCommandValidator` rules.
  - `ClearDefaultKeyCommand(DeviceModelProfileId Id, DeviceKeyKind Key) : ITransitionCommand<…>`. Permission Keys; `Key` `NotShown`.
  - All three are version-guarded: add them to `MigrationPinTests`.
  - `GetDeviceModelProfileListItem(Guid Id, Guid DeviceModelId, string? ModelName, string? ManufacturerName, DeviceStandardCode Standard, Guid? ConnectionProfileId, string? ConnectionProfileName, bool EncryptionKeySet, bool AuthenticationKeySet, bool MasterKeySet)`. `DeviceModelProfileQueryResponse` has the same fields plus `int DeviceCount` (live device profiles on the model).
  - `DeviceModelProfileListFields`: `modelName` (sort, search), `manufacturerName` (sort, search), `standard` (filter `equal`).
  - `FanOutOnDeviceModelProfileChanged : IDomainEventHandler<DeviceModelProfileChanged>`. For each profile from `IDeviceProfileRepository.GetByModelAsync(evt.DeviceModelId)`:
    1. `ForgetPushCounterIfInheriting(evt.EncryptionChanged, evt.AuthenticationChanged)`;
    2. `await reassessor.ReassessAsync(profile, modelProfile, ct)`.
    - It runs inside `SavingChangesAsync`, so every change rides the model's save (atomic). It loads the model profile with `GetByModelAsync` so the in-memory new values are used.
    - Ruling: the fan-out loads the model's device profiles tracked; fine at tens of thousands per model, revisit beyond that.
  - View configuration:
    - `Routes("/cn/device-model-profiles", id => $"/cn/device-model-profiles/{id}", <create route>, id => $"/cn/device-model-profiles/{id}/edit")`. There is no creation command. If the registry requires a create route, point it at `/cn/device-profiles/sync`, which opens model profiles too, and record a ruling.
    - `SetDefaultKeysCommand` and `ClearDefaultKeyCommand` are `.Hidden()`; the keys slot is in `SerginViewSlot.DetailEntities`.
    - The detail title is `ModelName`, and a field links to `/cn/connection-profiles/{ConnectionProfileId}`.

- [ ] **Step 1: Write the failing tests:**
  - `DeviceModelProfileCommandTests`:
    - `Update_StandardToFid2_ReassessesDevices` (spec "standard change"): a device named `meter-7` on a Generic model with entered title and inherited keys is Ready; after Update to Fid2 it is Pending `NameInvalidForStandard`, and the name is still `meter-7`.
    - `Update_StandardToFid2_ValidName_DerivesTitle`.
    - `StandardChange_DerivedTitleHeldElsewhere_PendingSystemTitleInUse` (Review Focus 2): a Generic profile on another model entered title `Fid2Standard.Derive(SRG0010710000077)`; a device named `SRG0010710000077` on the changed model → Pending `SystemTitleInUse`, title null, the save succeeds.
    - `SetDefaultKeys_ResetsOnlyInheritingCounters_Atomically`:
      - two devices on the model, both with counter 5 accepted through `EfDeviceDirectory.TryAcceptPushCounterAsync`, one with its own encryption key;
      - set a new encryption default → the inheriting device's counter is null, the other keeps 5;
      - atomicity: the same change with a `RacingSettingsRepository`-style forced failure on the save (stale version) leaves both counters at 5.
    - `SetDefaultKeys_SameValue_KeepsCounters`.
    - `ClearDefaultKey_InheritingDevicesBecomePending`.
    - `Commands_RequireTheirPermissions`: a seeded no-rights caller is refused for each of the three commands (`RbacScenario` shape).
    - `List_ShowsModelManufacturerStandardAndKeysSet` and `List_FiltersByStandard`.
  - `DeviceModelProfilePageTests`: the list and detail prerender (the title in the aria-current breadcrumb and the h5, as PR 2's `DeviceProfilePageTests` asserts); the nav entry is hidden without Read.
- [ ] **Step 2: Run, expect failure.**
- [ ] **Step 3: Implement.** Update pins: `MigrationPinTests` (+3), the configuration count, `catalog-keys.txt`, the permission catalogue counts, and the pseudo-locale routes.
- [ ] **Step 4: Run** the Connector filter, `--filter FullyQualifiedName~PseudoLocale`, and the pin tests. Expected: all pass.
- [ ] **Step 5: Commit** `Add device model profile commands, pages and the fan-out to device profiles`.

---

### Task 6: Listener resolves effective values

**Files:**
- Modify: `Connector.Infrastructure/Dlms/EfDeviceDirectory.cs`, `IDeviceDirectory.cs` (doc comments only)
- Test: `tests/.../Connector/EfDeviceDirectoryTests.cs`

**Interfaces:**
- Consumes: stored `Status`, `DeviceProfile.EffectiveKey/EffectiveConnectionProfileId` (Task 4), `IDeviceModelProfileRepository` semantics (read with `AsNoTracking` here).
- Produces: `FindReadyAsync` contract unchanged (`DeviceEndpoint` shape unchanged):
  1. Find the profile id by stored title with `Status == Ready`.
  2. Load the profile and catch `CryptographicException` as today.
  3. Load the live model profile by `DeviceModelId` (`AsNoTracking`, same catch). Unreadable keys → `connector.keys.unreadable` naming the **device** profile id, then null.
  4. Effective keys: a missing effective key → null.
  5. Connection profile = own ?? model's ?? live `IsDefault`. None → a new warning log `connector.connection-profile.missing` (EventName, naming the profile id), then null.
- Ruling: the spec asks for a loopback-project test with inherited keys. `Sergin.MeterMinder.Connector.IntegrationTests` drives the listener against an in-memory `IDeviceDirectory`, so inheritance cannot be exercised there. It is tested against Postgres in `EfDeviceDirectoryTests`, where it is resolved.

- [ ] **Step 1: Write the failing tests:**
  - `FindReady_InheritedKeys_ReturnsModelKeys`
  - `FindReady_OwnKeyOverridesModel`
  - `FindReady_ConnectionProfile_OwnThenModelThenDefault` (three assertions changing one level at a time)
  - `FindReady_StoredPending_ReturnsNull`
  - `FindReady_ModelKeysUnreadable_LogsAndRefuses`. Mirror the existing unreadable-key test's technique, applied to the model profile's key column.
  - `FindReady_NoConnectionProfileAnywhere_LogsAndRefuses`. Delete the default by SQL soft delete in the test, and restore it in `finally` so other tests keep a default.
- [ ] **Step 2: Run, expect failure.**
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** the Connector filter and `dotnet test tests/Sergin.MeterMinder.Connector.IntegrationTests/Sergin.MeterMinder.Connector.IntegrationTests.csproj`. Expected: all pass.
- [ ] **Step 5: Commit** `Resolve inherited keys and connection profile in the listener`.

---

### Task 7: Device profile detail shows key sources, and the dev seed

**Files:**
- Modify: `DeviceProfileQueryResponse`. Add:
  - `ValueSource EncryptionKeySource`, `AuthenticationKeySource`, `MasterKeySource`;
  - `ValueSource ConnectionProfileSource`;
  - `Guid? ConnectionProfileId` and `string? ConnectionProfileName`, now the effective ones;
  - `DeviceStandardCode Standard`.
  - New enum in Contracts: `public enum ValueSource { Own, FromModel, Default, NotSet }`. `Default` applies to the connection profile only.
- Modify: `DeviceProfileQueryRepository` GetOne SQL. LEFT JOIN `cn.device_model_profile mp ON mp.device_model_id = p.device_model_id AND mp.deleted_at_utc IS NULL`; source CASEs (display only, not readiness); effective connection profile via `coalesce(p.connection_profile_id, mp.connection_profile_id, (SELECT id FROM cn.connection_profile WHERE is_default AND deleted_at_utc IS NULL))`.
- Modify: `DeviceProfileViewConfiguration`. Show the sources as value texts, `PendingReason` as value texts (shown only when Pending), and `Standard`.
- Modify: `DeviceProfileKeysSlot`. Each key shows "Own", "From model" or "Not set"; a Clear button per own key sends `ClearDeviceKeyCommand` at the version the page holds (permission `DeviceProfilePermissions.Keys`, hidden without it).
- Texts: declare in `DeviceProfileTexts` / `DeviceProfileUiTexts` the `ValueSource` value texts ("Own", "From model", "Default", "Not set") and the `DeviceProfilePendingReason` value texts:
  - "No name"
  - "Name not valid for the device standard"
  - "No system title"
  - "System title used by another device"
  - "A key is missing"
- Modify: `ConnectorDevSeeder` and `ConnectorDevSeedOptions`:
  - Options gain `ModelNames` (default `["ITF-1P-100", "ITF-3P-200"]`).
  - On start, for each copy model (`cn.device_model`) with one of those names: ensure a live model profile, set Standard Fid2 when Generic, and set the three FID2 test keys as defaults when it has none.
  - For each seeded name: open the profile when missing, with `DeviceModelId` from the copy device (`cn.device` by the derived device id), else null. A seeded profile whose model profile has the defaults has its own keys cleared; the effective keys are equal, so counters stay.
  - Idempotent.
- Modify: `docker-compose/.files/seed/dev-seed.sql`. When `cn.device` exists, upsert the copy rows for the Iran Transfo manufacturer, its models and the 100 `SRG00107…` devices (`source_occurred_at_utc = now()`, `ON CONFLICT DO NOTHING`), so the seeder finds them without a Sync.
  - Ruling: SQL cannot write protected keys (the Data Protection key ring), so the model profiles and their keys are opened by `ConnectorDevSeeder`, not `dev-seed.sql`. The order is: run `dev-seed.sql`, then (re)start the Connector, or run Sync in the UI.
- Test: update `ConnectorDevSeederTests` and `DeviceProfilePageTests`.

**Interfaces:**
- Consumes: Tasks 2–5.
- Produces: `ValueSource` (Contracts, `DeviceProfiles/Commands/GetOne/`).

- [ ] **Step 1: Write the failing tests:**
  - `DeviceProfilePageTests.Detail_ShowsKeySourcesAndPendingReason`: a device inheriting encryption shows "From model" beside it, and a Pending profile shows its reason text.
  - `DeviceProfileCommandTests.ClearKey_FromKeysSlot_RequiresKeysPermission`.
  - `ConnectorDevSeederTests`:
    - `Seed_OpensFid2ModelProfilesWithKeys_DevicesHaveNoOwnKeys_AndAreReady`: arrange copy rows for the two models and two devices by SQL first;
    - `Seed_IsIdempotent`.
- [ ] **Step 2: Run, expect failure.**
- [ ] **Step 3: Implement.** Update `catalog-keys.txt`.
- [ ] **Step 4: Run** the Connector filter and `PseudoLocaleSweepTests`. Expected: all pass.
- [ ] **Step 5: Commit** `Show key sources on device profiles and seed FID2 model profiles`.

---

### Task 8: Documentation and the full suite

**Files:**
- Modify: `src/Modules/Connector/CLAUDE.md`. Add device standards, model profiles, inheritance, stored readiness, the fan-out, the listener and the dev seed order. Remove the model-defaults text.
- Modify: root `.claude/CLAUDE.md`:
  - Connector overview line: model profiles; the listener resolves inherited keys.
  - `Connector/` test list: the new test classes.
  - The domain-events sentence: `DeviceProfileChanged` and `DeviceModelProfileChanged` raise in `cn`.
  - The dev seed paragraph: the order above.
- Modify: `src/Hosts/Sergin.MeterMinder.Hosts.Connector/README.md`. The seed now opens FID2 model profiles; the device keys are inherited.

- [ ] **Step 1: Write the docs.**
- [ ] **Step 2: Run the full suites.** Expected: 0 failed.
  - `dotnet build Sergin.MeterMinder.slnx`
  - `dotnet test tests/Sergin.MeterMinder.IntegrationTests.All/Sergin.MeterMinder.IntegrationTests.All.csproj > <workspace>/full.log`
  - `dotnet test tests/Sergin.MeterMinder.Connector.IntegrationTests/Sergin.MeterMinder.Connector.IntegrationTests.csproj`
  - `dotnet test tests/Sergin.Administration.UserAccess.UnitTests/Sergin.Administration.UserAccess.UnitTests.csproj`
- [ ] **Step 3: Commit** `Document device standards and model profiles`.
