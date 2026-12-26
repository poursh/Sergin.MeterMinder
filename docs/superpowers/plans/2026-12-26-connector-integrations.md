# Connector integrations Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Give FID2 and Goldcard an assembly each, find device standards by scanning those assemblies, and let the Connector host choose its listeners.

**Architecture:** `DeviceStandardCode` becomes a text value and an injected `DeviceStandardRegistry` replaces the static `DeviceStandards`. The composition root `Sergin.MeterMinder.Connector` holds the one list of integration assemblies. `AddConnectorListener` takes a callback through which an integration adds a listener.

**Tech Stack:** .NET 10, EF Core and Dapper on PostgreSQL, FluentValidation, Blazor Server with MudBlazor, xUnit, Testcontainers.

**Spec:** `docs/superpowers/specs/2026-12-26-connector-integrations-design.md`

## Global Constraints

- Tasks 1 to 5 are pull request 1. Tasks 6 to 8 are pull request 2, on a branch from `main` after pull request 1 is merged. Push and open a pull request only when the user says so.
- No migration. `cn.device_model_profile.standard` keeps `generic`, `fid2` and `goldcard-dcu`.
- Integration names: `Sergin.MeterMinder.Connector.Integrations.Fid2` and `Sergin.MeterMinder.Connector.Integrations.Goldcard`, under `src/Modules/Connector/Integrations/`.
- Only `Sergin.MeterMinder.Connector`, a host or a test references an integration. No integration references another.
- An unknown standard is never treated as Generic.
- Configuration keys, defaults, ports, log event names and exit code 1 on a failed bind do not change.
- Every warning is an error. No `Version` in a `.csproj`. No `Co-Authored-By` trailer in commits.
- C# of a `.razor` file goes in its `.razor.cs`. Every text a person sees is a `TextDefinition` or `FieldText`.
- Live checks run in Docker Compose only. Never start a host or the simulator on Windows. Check `docker ps` first and ask before replacing a running stack. Stop with `down`, never `down -v`.

**Paths:** `CN` = `src/Modules/Connector/Sergin.MeterMinder.Connector`, so `CN.Domain` is `src/Modules/Connector/Sergin.MeterMinder.Connector.Domain`. `TA` = `tests/Sergin.MeterMinder.IntegrationTests.All`. `TC` = `tests/Sergin.MeterMinder.Connector.IntegrationTests`.

**Commands:** *Build* = `dotnet build Sergin.MeterMinder.slnx`. *TA tests* = `dotnet test TA --filter "FullyQualifiedName~<name>"` (needs Docker running). *TC tests* = `dotnet test TC` (no Docker).

**Before Task 1:** run `git submodule update --init --recursive` in the worktree, then *Build*, and expect 0 errors. The submodules could not be fetched while this plan was written, because GitHub was not reachable.

## Review Focus

1. A database that is down or not migrated when Hosts.All starts: the new check logs a warning and the host still starts. (Task 4)
2. A stored standard that is not loaded, on a deleted model profile only: startup is not stopped. (Task 4)
3. The generated model profile list, which shows enum names through value texts today: it shows "Goldcard DCU", not `goldcard-dcu`. (Task 1)
4. An update command with no standard, or with an unknown one: a validation error on `Standard`, not an exception. (Tasks 1 and 2)
5. `Goldcard:Port` equal to the main port, now that two option classes hold them: startup fails and names `Sergin:Connector:Goldcard:Port`. (Task 7)

---

### Task 1: The standard's code becomes a text value

**Files:**
- Modify: `CN.Domain/DeviceStandards/DeviceStandardCode.cs`, `DeviceStandards.cs`, `IDeviceStandard.cs`, the three standards, `CN.Domain/DeviceModelProfiles/DeviceModelProfile.cs`
- Create: `CN.Application.Configurations/DeviceStandards/DeviceStandardTexts.cs`
- Modify: `DeviceModelProfileTexts.cs` and `DeviceProfileTexts.cs` in `CN.Application.Configurations`
- Modify: `CN.Infrastructure.Data/DeviceModelProfiles/Converters/DeviceStandardCodeConverter.cs`
- Create: `CN.Infrastructure/DeviceStandardCodeHandler.cs`; modify `PasswordStandards.cs` and the SQL in `DeviceModelProfileQueryRepository.cs`, `DeviceProfileQueryRepository.cs`, `CosemRequestQueryRepository.cs`
- Modify: `CN.Application/DeviceModelProfiles/Commands/Update/UpdateDeviceModelProfileCommandValidator.cs`, `CN/ConnectorModule.cs`
- Modify in `CN.Presentation.Blazor`: `EditModelConnectionDialog`, `DeviceModelConnectionPanel`, `DeviceConnectionPanel`, `CosemPage`, `DeviceModelProfileViewConfiguration.cs`; create `DeviceModelProfiles/Components/DeviceStandardValue.razor` and `.razor.cs`
- Test: `TA/Connector/DeviceStandardTests.cs`, `DeviceModelProfileCommandTests.cs`, `DeviceModelProfilePageTests.cs`, `TA/Commands/Types/catalog-keys.txt`

**Interfaces:**
- Produces:

```csharp
// Domain. One public constructor and one property, so generated views and JSON treat it as a wrapped string.
[JsonConverter(typeof(DeviceStandardCodeJsonConverter))]           // reads and writes the plain text
public sealed record DeviceStandardCode : IValueObject
{
    public DeviceStandardCode(string value);                       // ArgumentException naming the value when badly formed
    public string Value { get; }
    public override string ToString();                             // Value
    public static DeviceStandardCode Generic { get; }              // "generic"
    public static DeviceStandardCode Fid2 { get; }                 // "fid2", removed in Task 3
    public static DeviceStandardCode GoldcardDcu { get; }          // "goldcard-dcu", removed in Task 3
}
// IDeviceStandard gains:
string NameKey { get; }                                            // key of its display name's TextDefinition
// Application.Configurations
public static class DeviceStandardTexts
{
    public static readonly TextCategory Category;                  // TextCategory.Create("Connector", "DeviceStandards")
    public static readonly TextDefinition Generic;                 // "Generic"
    public static readonly TextDefinition Fid2;                    // "FID2", moves in Task 3
    public static readonly TextDefinition GoldcardDcu;             // "Goldcard DCU", moves in Task 3
    public static readonly TextDefinition ForGatewaysOnly;         // "{Standard} is only for gateway/DCU models."
}
public static class DeviceStandardNames
{
    public static TextDefinition NameOf(this TextCatalog texts, IDeviceStandard standard); // InvalidOperationException naming code and key
}
```

- [ ] **Step 1: Write the failing tests.** In `DeviceStandardTests`, replace `Codes_RoundTrip_AndUnknownCodeNamesIt`:

```csharp
[Theory]
[InlineData("fid2")]
[InlineData("goldcard-dcu")]
public void Code_is_its_text(string text)
{
    var code = new DeviceStandardCode(text);
    Assert.Equal(text, code.Value);
    Assert.Equal(new DeviceStandardCode(text), code);
    Assert.Equal($"\"{text}\"", JsonSerializer.Serialize(code));
    Assert.Equal(code, JsonSerializer.Deserialize<DeviceStandardCode>($"\"{text}\""));
}

[Theory]
[InlineData("")]
[InlineData("Fid2")]
[InlineData("goldcard dcu")]
[InlineData("-fid2")]
[InlineData("fid2-")]
[InlineData("a--b")]
public void Badly_formed_code_is_refused(string text)
    => Assert.Contains($"'{text}'", Assert.Throws<ArgumentException>(() => new DeviceStandardCode(text)).Message, StringComparison.Ordinal);
```

In `DeviceModelProfileCommandTests`, add `Unknown_or_missing_standard_is_a_validation_error`: send `UpdateDeviceModelProfileCommand` with `new DeviceStandardCode("nope")`, then with `null!`. Each gives one `ErrorType.Validation` error with code `Standard`, and the stored standard stays `Generic`. Keep `AssertGoldcardRefusedAsync`'s expected sentence, "Goldcard DCU is only for gateway/DCU models.".

In `DeviceModelProfilePageTests`, add `List_shows_the_standards_name`: with a model profile on `goldcard-dcu` whose model name is searched for, the list page contains `Goldcard DCU` and does not contain `goldcard-dcu`.

- [ ] **Step 2: Run them.** *Build* fails: the enum has no such constructor.

- [ ] **Step 3: Change the type.** A well-formed code matches `^[a-z0-9]+(-[a-z0-9]+)*$`. Delete `DeviceStandardCodeText`; the EF converter is `code => code.Value` and `stored => new DeviceStandardCode(stored)`. `DeviceStandards.Get` compares values and throws `InvalidOperationException` with `Unknown device standard code '<code>'.`; add `TryGet`. `DeviceModelProfile.Open`'s `standard` parameter becomes `DeviceStandardCode? standard = null`, meaning `Generic`.

- [ ] **Step 4: Change the reads.** Remove every `replace(..., '-', '')` around the standard in the three query repositories and correct the comments beside them. `DeviceStandardCodeHandler` is a Dapper `TypeHandler<DeviceStandardCode>` with `public static void Register()`, called first in `ConnectorModule.AddServices`. `PasswordStandards.Codes` iterates the three standards.

- [ ] **Step 5: Change texts and pages.** Remove both `StandardValues` and `GoldcardForGatewaysOnly`. Each standard's `NameKey` is a string constant in Domain equal to the matching text's key: `connector.device-standards.generic`, `.fid2`, `.goldcard-dcu`. Pages inject `TextCatalog` and show `Localizer.Text(catalog.NameOf(standard))`. The dialog lists standards in the order Generic, FID2, Goldcard DCU. `SystemTitleSource` in `DeviceConnectionPanel` tests `DerivesSystemTitle` in place of the FID2 code. `DeviceStandardValue` is a field component shaped like `DeviceProfileStatusValue` (`Context`, `Value`); its `Value` is the code's text. Set it on `Standard` in both `view.Detail` and `view.List`.

- [ ] **Step 6: Change the validator.** `Standard` is `NotNull`, then known (`TryGet`) with the message of `CommonValidationTexts.EnumValidator`, then the gateway rule, cascade stopped at the first failure. The gateway rule appends the localized display name as the `Standard` message argument, as `SetGatewayAddressCommandValidator` does for `Address`. It injects `TextCatalog` and `IStringLocalizer`.

- [ ] **Step 7: Update the pin.** In `catalog-keys.txt` remove the six `...values.device-standard-code.*` keys and `...errors.goldcard-for-gateways-only`; add the three name keys and `connector.device-standards.errors.for-gateways-only`, in sorted order.

- [ ] **Step 8: Fix enum-only test code.** `[InlineData(DeviceStandardCode.X)]` takes the text and builds the code in the body; `Enum.GetValues<DeviceStandardCode>()` becomes the three codes.

- [ ] **Step 9: Verify.** *Build* has 0 warnings. *TA tests* `Connector`, `MigrationPinTests`, `TextCatalogTests` and `FieldTextGuardTests` pass. *TC tests* pass.

- [ ] **Step 10: Commit.** `git commit -am "Make the device standard's code a text value"` (add new files first).

### Task 2: The registry replaces the static lookup

**Files:**
- Create: `CN.Domain/DeviceStandards/DeviceStandardRegistry.cs`
- Delete: `CN.Domain/DeviceStandards/DeviceStandards.cs`, `CN.Infrastructure/PasswordStandards.cs`
- Modify: `CN/ConnectorModule.cs` and every caller of `DeviceStandards.` or `PasswordStandards.` (`grep -rn "DeviceStandards\.\(Get\|TryGet\|CatalogOf\|ObjectsOf\|Generic\|Fid2\|GoldcardDcu\)\|PasswordStandards\." src tests --include=*.cs --include=*.razor`)
- Create: `TA/Connector/DeviceStandardRegistryTests.cs`, `TA/Connector/TestStandards.cs`
- Test: `CosemCatalogTests.cs`, `DeviceStandardTests.cs`, `DeviceProfileReadinessTests.cs`, `TC/EndToEnd/FirmwareReadTests.cs`

**Interfaces:**
- Consumes: `DeviceStandardCode`, `IDeviceStandard.NameKey` (Task 1).
- Produces:

```csharp
public sealed class DeviceStandardRegistry
{
    public DeviceStandardRegistry(IEnumerable<IDeviceStandard> standards);           // Generic is added when absent
    public static DeviceStandardRegistry FromAssemblies(IEnumerable<Assembly> assemblies);
    public static DeviceStandardRegistry FromTypes(IEnumerable<Type> types);         // picks concrete IDeviceStandard classes
    public static IDeviceStandard Generic { get; }
    public IReadOnlyList<IDeviceStandard> All { get; }                               // Generic, then by code, ordinal
    public IDeviceStandard Get(DeviceStandardCode code);                             // InvalidOperationException naming the code
    public IDeviceStandard GetOrGeneric(DeviceStandardCode? code);                   // Generic for null only
    public bool TryGet(DeviceStandardCode code, [NotNullWhen(true)] out IDeviceStandard? standard);
    public CosemCatalog CatalogOf(DeviceStandardCode code, DeviceKind kind);
    public CosemObjectList ObjectsOf(DeviceStandardCode code, DeviceKind kind);
    public IReadOnlyList<string> CodesSigningInWith(DeviceSignIn signIn);
}
// Tests only: TestStandards.Registry holds Generic, FID2 and Goldcard DCU.
```

- [ ] **Step 1: Write the failing tests** in `DeviceStandardRegistryTests`, with private nested fake standards passed to `FromTypes`:

```csharp
[Fact] public void All_is_generic_then_by_code()          // fakes "zeta" (internal class) and "alpha" -> ["generic", "alpha", "zeta"]
[Fact] public void Abstract_and_unrelated_types_are_skipped()                    // -> ["generic"]
[Fact] public void Duplicate_code_is_refused_naming_code_and_both_types()        // InvalidOperationException
[Fact] public void Duplicate_of_generic_is_refused()
[Fact] public void Standard_without_parameterless_constructor_is_refused_naming_it()
[Fact] public void Standard_whose_constructor_throws_is_refused_naming_it()      // a badly formed code in a fake
[Fact] public void Unknown_code_throws_naming_it_and_is_never_generic()          // Get and GetOrGeneric; TryGet is false
[Fact] public void No_code_is_generic()                                          // GetOrGeneric(null)
[Fact] public void Only_goldcard_signs_in_with_a_password()                      // TestStandards -> ["goldcard-dcu"]
```

- [ ] **Step 2: Run.** *Build* fails: `DeviceStandardRegistry` does not exist.
- [ ] **Step 3: Implement the registry.** Move the gateway filtering of `CatalogOf` and `ObjectsOf` over unchanged; for a meter they return the standard's own instance. Creation failures are wrapped in `InvalidOperationException` that names the type.
- [ ] **Step 4: Register it.** `ConnectorModule.AddServices` adds a singleton of the three standards. Every caller takes it by constructor or `[Inject]`; `model?.Standard ?? DeviceStandardCode.Generic` becomes `GetOrGeneric(model?.Standard)`. `CosemCatalogs.CatalogForAsync` gains a `DeviceStandardRegistry standards` parameter after `copies`, which `CosemRequestCheck` and `CosemRequestRunner` pass. `EfDeviceDirectory` takes the registry as its second parameter. SQL parameters use `CodesSigningInWith(DeviceSignIn.Password).ToArray()`.
- [ ] **Step 5: Move the tests over.** `DeviceStandards.Fid2` becomes `TestStandards.Registry.Get(DeviceStandardCode.Fid2)`. Assertions do not change.
- [ ] **Step 6: Verify.** The grep above finds nothing. *Build*, *TA tests* `Connector` and *TC tests* pass.
- [ ] **Step 7: Commit.** `"Look device standards up in an injected registry"`

### Task 3: The FID2 and Goldcard assemblies

**Files:**
- Create: both projects under `src/Modules/Connector/Integrations/`, each with its `.csproj`, `Properties/AssemblyInfo.cs` as needed and texts file; add them to `Sergin.MeterMinder.slnx` in folder `/src/Modules/Connector/Integrations/`
- Move: `Fid2Standard.cs`, `Cosem/Fid2CosemCatalog.cs`, `Cosem/Fid2CosemObjects.cs` to Fid2; `GoldcardDcuStandard.cs` to Goldcard (use `git mv`)
- Create: `CN.Domain/DeviceStandards/Cosem/ClockCosem.cs`, `CN/ConnectorIntegrations.cs`
- Modify: `CN/ConnectorModule.cs`, `CN/Sergin.MeterMinder.Connector.csproj`, `DeviceStandardTexts.cs`, `DeviceStandardCode.cs`, `CN.Infrastructure/Dlms/ConnectorDevSeeder.cs`, `ConnectorDevSeedOptions.cs`, both test projects' references
- Create: `TA/Connector/ConnectorIntegrationsTests.cs`

**Interfaces:**
- Consumes: `DeviceStandardRegistry.FromAssemblies` (Task 2), `DeviceStandardNames.NameOf` (Task 1).
- Produces:

```csharp
public static class ConnectorIntegrations { public static IReadOnlyList<Assembly> Assemblies { get; } }   // Fid2, Goldcard
public static class ClockCosem   // Domain: class 8, 0-0:1.0.0.255
{
    public const ushort ClassId = 8;
    public static CosemCatalogEntry TimeGet { get; }      // the four entries exactly as Fid2CosemCatalog has them today
    public static CosemCatalogEntry TimeSetNow { get; }
    public static CosemCatalogEntry TimeSet { get; }
    public static CosemCatalogEntry TimeZoneSet { get; }
    public static CosemObjectDefinition Clock { get; }    // new("clock", 8, 0, "0-0:1.0.0.255")
}
// Fid2Standard and GoldcardDcuStandard (both public sealed) each have:
public static DeviceStandardCode StandardCode { get; }
// Fid2Texts.Name and GoldcardTexts.DcuName keep the keys of Task 1
```

- [ ] **Step 1: Write the failing tests** in `ConnectorIntegrationsTests`:

```csharp
[Fact] public void Listed_assemblies_bring_fid2_and_goldcard()        // host registry's codes -> ["generic", "fid2", "goldcard-dcu"]
[Fact] public void Both_hosts_know_the_same_standards()               // Hosts.All factory against a host built with AddSerginWorker([new ConnectorModule()], "connector")
[Fact] public void Every_standard_has_a_declared_name()               // TextCatalog.NameOf for All -> "Generic", "FID2", "Goldcard DCU"
[Fact] public void Core_references_no_integration()
[Fact] public void Integrations_do_not_reference_each_other()
```

The last two read each project's `.csproj` from the repository root and assert that no `ProjectReference` contains `.Integrations.`. Core is every `CN.*` project except the composition root. In `CosemCatalogTests` add `Goldcard_offers_the_clock_only`: keys `clock.time.get`, `clock.time.set-now`, `clock.time.set`, `clock.time-zone.set`, and the one object `clock`.

- [ ] **Step 2: Run.** *Build* fails: `ConnectorIntegrations` does not exist.
- [ ] **Step 3: Create the projects and move the files.** Both reference `CN.Domain` and `CN.Application.Configurations`. `Fid2CosemCatalog` keeps its nine entries in today's order, taking the four clock entries from `ClockCosem`; Goldcard builds from `ClockCosem` alone. Remove `Fid2` and `GoldcardDcu` from `DeviceStandardCode` and their texts from core.
- [ ] **Step 4: Wire the list.** `ConnectorModule` builds the registry from `ConnectorIntegrations.Assemblies` and adds `TextSource.FromAssembly(assembly, Name, TextOrigin.Application)` for each. `TestStandards.Registry` uses the same list.
- [ ] **Step 5: Free the seeder.** It and its options validator take the registry and look up `new DeviceStandardCode("fid2")` and, when `Goldcard.Count` is above 0, `new DeviceStandardCode("goldcard-dcu")`. The validator uses `ValidateName` in place of `IsFid2Name` and fails with `Sergin:Connector:DevSeed needs the device standard '<code>', which is not loaded.` The seeder uses `SystemTitleFor(name, null)` in place of `Derive`. Add `Seed_names_a_standard_that_is_not_loaded` to `ConnectorDevSeederTests`, with a registry holding only Generic.
- [ ] **Step 6: Update other tests.** `DeviceStandardCode.Fid2` becomes `Fid2Standard.StandardCode`, and `DeviceStandardCode.GoldcardDcu` becomes `GoldcardDcuStandard.StandardCode`.
- [ ] **Step 7: Verify.** *Build*, the whole of `dotnet test TA`, and *TC tests* pass. `catalog-keys.txt` is unchanged.
- [ ] **Step 8: Commit.** `"Move the FID2 and Goldcard standards into integration assemblies"`

### Task 4: The startup check

**Files:**
- Create: `CN.Infrastructure/DeviceModelProfiles/DeviceStandardsCheck.cs`, `TA/Connector/DeviceStandardsCheckTests.cs`
- Modify: `CN/ConnectorModule.cs`, `CN.Infrastructure/Dlms/ConnectorListenerExtensions.cs`, `src/Hosts/Sergin.MeterMinder.Hosts.Connector/ConnectorWorkerExtensions.cs`
- Test: `TC/Hosting/WorkerHostTests.cs`

**Interfaces:**
- Consumes: `DeviceStandardRegistry`, `TextCatalog.NameOf`.
- Produces: `public sealed class DeviceStandardsCheck(DeviceStandardRegistry standards, TextCatalog texts, IServiceScopeFactory scopes, ILogger<DeviceStandardsCheck> logger) : IHostedService`. Public, because the host removes it by type.

- [ ] **Step 1: Write the failing tests** in `DeviceStandardsCheckTests`. Each uses a database of its own, made as `ConnectorSchemaCheckTests` makes one, with a small `cn.device_model_profile (id, standard, deleted_at_utc)` table:

```csharp
[Fact] public async Task Known_standards_pass()
[Fact] public async Task Unknown_stored_standards_stop_start_naming_them()   // live 'acme' and 'zeta' -> message contains both
[Fact] public async Task Deleted_profiles_do_not_count()                     // only a deleted 'acme' -> passes
[Fact] public async Task Missing_name_stops_start_naming_the_code()          // registry with a fake whose NameKey is not declared
[Fact] public async Task Missing_table_is_a_warning()                        // empty database -> passes, one warning logged
[Fact] public async Task Unreachable_database_is_a_warning()                 // port 1 on localhost -> passes, one warning logged
```

In `WorkerHostTests` add `Standards_check_runs_once_after_the_schema_check`: after `AddConnectorWorker()` no `DeviceStandardsCheck` is registered; after `AddConnectorListener()` there is one, directly after `ConnectorSchemaCheck`. In `ConnectorOptionsTests` extend `Listener_WithItsOwnDirectory_RegistersNoDatabaseStartWork` to cover it.

- [ ] **Step 2: Run.** *Build* fails: `DeviceStandardsCheck` does not exist.
- [ ] **Step 3: Implement.** Names are checked first. Then `SELECT DISTINCT standard FROM cn.device_model_profile WHERE deleted_at_utc IS NULL`. The exception is `InvalidOperationException`: `Device models use device standards that this host does not load: acme, zeta. Add their integrations to ConnectorIntegrations.` Only `DbException` becomes a warning. Compare raw text, so a badly formed stored code is named too.
- [ ] **Step 4: Register.** `ConnectorModule` adds it as a hosted service: hosted services start after Hosts.All has migrated. Add its type to `unwantedServices` in `ConnectorWorkerExtensions`, and let `AddConnectorListener` add it between `ConnectorSchemaCheck` and the seeder.
- [ ] **Step 5: Verify.** *TA tests* `DeviceStandardsCheckTests` and `Connector`, and *TC tests*, pass.
- [ ] **Step 6: Commit.** `"Stop start when a stored device standard is not loaded"`

### Task 5: Documents and live check for pull request 1

**Files:**
- Modify: `src/Modules/Connector/CLAUDE.md` ("Standards, inheritance, readiness", "Reported firmware", the COSEM catalog section, the start order), `docs/architecture/module-layout.md` (the integrations folder and its reference rule), `docs/architecture/hosts.md`

- [ ] **Step 1: Update the documents.** Add a short "Add a manufacturer" list to the Connector's CLAUDE.md: new project, `IDeviceStandard` class with a parameterless constructor, name text, one line in `ConnectorIntegrations`, solution entry.
- [ ] **Step 2: Full test run.** `dotnet test` on `TA`, `TC` and `src/Libraries/Dlms/Sergin.Dlms.Tests` passes.
- [ ] **Step 3: Live check.** Look at `docker ps`; ask the user if a stack is running. Then from the worktree: `DOCKER_REGISTRY=integrations/ docker compose -p integrations -f docker-compose/docker-compose.yml up --build -d`.
  Expected: an FID2 meter, the FID2 gateway `SRG2000700000001` and the DCU `GCED90000005` with its meters are Ready, and each answers a clock read from the COSEM page. The model's Edit connection dialog lists Generic, FID2, Goldcard DCU.
- [ ] **Step 4: Check the refusal.** In that database set one live model profile's `standard` to `acme` and restart the app and the Connector. Both stop and name `acme`. Set it back; both start. Stop with `docker compose -p integrations ... down`.
- [ ] **Step 5: Refresh the graph** with the two graphify commands from the root CLAUDE.md, then commit: `"Document the Connector integrations"`. Report the results and ask the user before pushing.

---

### Task 6: A builder for more listeners

**Files:**
- Create: `CN.Infrastructure/Dlms/ConnectorListenerBuilder.cs`
- Modify: `CN.Infrastructure/Dlms/ConnectorListenerExtensions.cs`
- Test: `TC/Connector/ConnectorOptionsTests.cs`

**Interfaces:**
- Produces:

```csharp
public sealed class ConnectorListenerBuilder
{
    public IHostApplicationBuilder Host { get; }
    public int ReceiveTimeoutMilliseconds { get; }                // from ConnectorListenerOptions.ReceiveTimeoutSeconds
    public static IPAddress AddressOf(string configured);         // loopback when it is no address, as today
    public ConnectorListenerBuilder AddListener<TIdentifier>(SerginDlmsServerConfiguration configuration)
        where TIdentifier : class, IDeviceIdentifierProvider;     // use AddServer's own constraint if it differs
}
public static IHostApplicationBuilder AddConnectorListener(
    this IHostApplicationBuilder builder, Action<ConnectorListenerBuilder>? listeners = null);
```

- [ ] **Step 1: Write the failing test** `Added_listener_comes_after_the_meters_one`: a callback that adds a listener named `extra` with a fake identifier gives the server names `["meters", "extra"]`. With no callback the names are `["meters"]`.
- [ ] **Step 2: Run.** *Build* fails: `AddConnectorListener` takes no callback.
- [ ] **Step 3: Implement.** The callback runs before `AddDlmsService`; its listeners are added inside it, after `meters`. The Goldcard listener stays where it is in this task.
- [ ] **Step 4: Verify.** *TC tests* pass.
- [ ] **Step 5: Commit.** `"Let a host add listeners to the Connector"`

### Task 7: The Goldcard listener moves out

**Files:**
- Move: `GoldcardFrames.cs`, `GoldcardLink.cs`, `GoldcardLoginIdentifierProvider.cs` to the Goldcard project (`git mv`)
- Create there: `GoldcardListenerOptions.cs` (options and validator), `GoldcardListenerExtensions.cs`
- Modify: `ConnectorListenerOptions.cs`, `ConnectorListenerExtensions.cs`, `IdentifiedDevices.cs` (public), the Goldcard `.csproj` (references `CN.Infrastructure`), its `AssemblyInfo.cs` (`InternalsVisibleTo` `Sergin.MeterMinder.Connector.IntegrationTests`), `src/Hosts/Sergin.MeterMinder.Hosts.Connector/Program.cs`
- Test: `TC/Connector/ConnectorOptionsTests.cs`, `GoldcardFramesTests.cs`, `GoldcardLinkTests.cs`, `IdentificationTests.cs`, `TC/Hosting/ListenerPortTests.cs`, `TC/Support/ConnectorAndFleet.cs`

**Interfaces:**
- Consumes: `ConnectorListenerBuilder` (Task 6).
- Produces: `public static ConnectorListenerBuilder AddGoldcard(this ConnectorListenerBuilder listeners)` and `public sealed class GoldcardListenerOptions` with `SectionName = "Sergin:Connector:Goldcard"`, `Enabled` false, `ListenAddress` "127.0.0.1", `Port` 4059.

- [ ] **Step 1: Change the tests first.** The hosts in `ConnectorOptionsTests`, `ListenerPortTests` and `ConnectorAndFleet` call `AddConnectorListener(listeners => listeners.AddGoldcard())`. Goldcard settings are read from `IOptions<GoldcardListenerOptions>`. All expected values stay, including `Bad_goldcard_values_fail_start_naming_the_key` with port `4056`. Add `Goldcard_enabled_but_not_added_opens_no_port`: with `Enabled` true and no callback, only `meters` is listed.
- [ ] **Step 2: Run.** *Build* fails: `AddGoldcard` does not exist.
- [ ] **Step 3: Move and wire.** The validator takes `IOptions<ConnectorListenerOptions>` for the port comparison and checks nothing while `Enabled` is false. Options are validated on start. The server configuration keeps `Name = "goldcard"`, `IsUnsolicitedFrame`, `SkipToNextFrame = true` and `MatchAnswers = true`, with their comments. Remove `Goldcard` from `ConnectorListenerOptions`. `Program.cs` calls `builder.AddConnectorListener(listeners => listeners.AddGoldcard());`.
- [ ] **Step 4: Verify.** `grep -rni goldcard src/Modules/Connector/Sergin.MeterMinder.Connector.Infrastructure --include=*.cs` finds only the Development seed and general comments. *Build*, *TC tests* and *TA tests* `Connector` pass.
- [ ] **Step 5: Commit.** `"Move the Goldcard listener into its integration"`

### Task 8: Documents and live check for pull request 2

**Files:**
- Modify: `src/Modules/Connector/CLAUDE.md` ("The Goldcard listener"), `src/Hosts/Sergin.MeterMinder.Hosts.Connector/README.md`, `docs/architecture/hosts.md`

- [ ] **Step 1: Update the documents**, with `AddConnectorListener(listeners => listeners.AddGoldcard())` and how a new integration adds a listener.
- [ ] **Step 2: Full test run**, as in Task 5.
- [ ] **Step 3: Live check** with the stack of Task 5. Expected: the Connector log shows ports 4056 and 4059. The DCU and its meters are connected and answer a clock read, and FID2 meters do too. With `Sergin__Connector__Goldcard__Enabled=false` only 4056 opens. No log line contains the DCU password.
- [ ] **Step 4: Refresh the graph and commit**: `"Document how a host adds listeners"`. Report the results and ask the user before pushing.
