# Goldcard COSEM commands Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Offer every COSEM object of the Goldcard vendor document as named, checked, one-request commands on the existing COSEM page.

**Architecture:** The device standard's object and catalog types gain text keys, their own rows and a value *shape*. One converter, one reader, one editor and one hiding rule work from the shape, so core code never names Goldcard. Secret values travel protected from the page to the Connector, which hides secrets in answers before it stores them.

**Tech Stack:** .NET 10, EF Core and Dapper on PostgreSQL, ASP.NET Core Data Protection, FluentValidation, Blazor Server with MudBlazor, `Sergin.Dlms` (Gurux), xUnit, Testcontainers.

**Spec:** `docs/superpowers/specs/2026-12-27-goldcard-cosem-commands-design.md`

## Global Constraints

- Tasks 1 to 8 are pull request 1. Tasks 9 to 11 are pull request 2, on a branch from `main` after pull request 1 is merged. Push and open a pull request only when the user says so.
- One button sends one request. No command splits a write.
- "Delete all meters by communication type" (`0x86` or `0x88`) is not offered anywhere, and no test or text suggests a number for it.
- No core project names Goldcard. Only `Integrations.Goldcard`, the simulator, tests and dev data do.
- No secret in clear in `cn.task*`, `cn.cosem_request` or a log. Data Protection purpose: `Sergin.Connector.CosemValues`.
- FID2 and Generic catalogs, objects, rows and page behaviour do not change. A FID2 gateway keeps its clock only.
- Rights: `permission.cn.devices.cosem-read` to read, `permission.cn.devices.cosem-write` for every Set and Run here. No new permission.
- Data types are written as in `CosemInterfaceClasses` (`visible-string`, `long-unsigned`). Gurux element names are those the library's translator reads; the byte tests decide.
- Every warning is an error. No `Version` in a `.csproj`. No `Co-Authored-By` trailer. C# of a `.razor` file goes in its `.razor.cs`. Every text a person sees is a `TextDefinition` or `FieldText`, listed in `tests/Sergin.MeterMinder.IntegrationTests.All/Commands/Types/catalog-keys.txt`, with a Persian row in `dev-seed.sql`.
- Live checks only in Docker Compose with `up --build`, `-p goldcard-cosem` and `DOCKER_REGISTRY=goldcard-cosem/`. Check `docker ps` first and ask before replacing a running stack. Stop with `down`, never `down -v`. Never start a host or the simulator on Windows.

Paths below are short for these folders:

| Short | Folder |
|---|---|
| `Domain/` | `src/Modules/Connector/Sergin.MeterMinder.Connector.Domain/` |
| `Contracts/` | `src/Modules/Connector/Sergin.MeterMinder.Connector.Application.Contracts/` |
| `Config/` | `src/Modules/Connector/Sergin.MeterMinder.Connector.Application.Configurations/` |
| `App/` | `src/Modules/Connector/Sergin.MeterMinder.Connector.Application/` |
| `Infra/` | `src/Modules/Connector/Sergin.MeterMinder.Connector.Infrastructure/` |
| `Data/` | `src/Modules/Connector/Sergin.MeterMinder.Connector.Infrastructure.Data/` |
| `Blazor/` | `src/Modules/Connector/Sergin.MeterMinder.Connector.Presentation.Blazor/` |
| `Goldcard/` | `src/Modules/Connector/Integrations/Sergin.MeterMinder.Connector.Integrations.Goldcard/` |
| `TestsAll/` | `tests/Sergin.MeterMinder.IntegrationTests.All/Connector/` (needs Docker) |
| `TestsLoop/` | `tests/Sergin.MeterMinder.Connector.IntegrationTests/` (no Docker) |

Test commands, with `<Class>` one or more class names:

```bash
dotnet test tests/Sergin.MeterMinder.IntegrationTests.All/Sergin.MeterMinder.IntegrationTests.All.csproj --filter "FullyQualifiedName~<Class>"
dotnet test tests/Sergin.MeterMinder.Connector.IntegrationTests/Sergin.MeterMinder.Connector.IntegrationTests.csproj --filter "FullyQualifiedName~<Class>"
```

Build once with `dotnet build Sergin.MeterMinder.slnx`, then run both with `--no-build` at the same time.

## Choices made in this plan

1. **The first Goldcard commands ship in pull request 1** (network settings, GPRS password, reboot). They let the server tests use a real standard, not an invented one. The spec had all of them in pull request 2.
2. **Row keys keep their form** (`{obis}:a2:get`). The page remembers which object a send belongs to instead. That gives what the spec asks for without rewriting every page test.
3. **Delete meters sends a structure, not an array.** The document's text says array, but its bytes are `02 02`, a structure. The bytes win.
4. **Meter keys are sent in the order EK, AK, GK, MK**, as in the document's Set example.
5. **Reboot sends null-data as its parameter** (`8B 01 00`), as the OBIS table says. No example shows it.

## Review Focus

1. A secret typed into a write that is then refused or fails: no trace of it in the task tables, the request row, the log or the error text. (Task 5)
2. An answer with a secret whose structure is not the documented one: nothing of it is stored. (Task 5)
3. A meter list answer with zero meters, or a meter with no sign-in: an empty table and "None", not an error. (Tasks 3 and 10)
4. A page left open on one object of `0-0:25.8.0.255` while the other is selected: values and spinner belong to the right class. (Task 2)
5. A strong command confirmed for one DCU while the page moves to another: the server compares the typed number with the target's own name and refuses. (Task 4)

---

### Task 1: A standard names its own objects, rows and commands

**Files:**
- Modify: `Domain/DeviceStandards/Cosem/CosemObjectDefinition.cs`, `CosemCatalogEntry.cs`, `Classes/CosemInterfaceClass.cs`
- Modify: `Domain/DeviceStandards/IDeviceStandard.cs`, `DeviceStandardRegistry.cs`
- Modify: `Contracts/DeviceStandards/DeviceStandardNames.cs`, `Infra/DeviceModelProfiles/DeviceStandardsCheck.cs`
- Modify: `Blazor/DeviceProfiles/Cosem/`: `CosemTreeSource.cs`, `CosemObjectPanel.razor.cs`, `CosemObjectTree.razor.cs`, `CosemMethodRow.razor.cs`, `CosemRowEditor.razor.cs`, `CosemRequestText.cs`, `CosemPage.razor.cs`
- Modify: `Goldcard/GoldcardDcuStandard.cs`, `GoldcardTexts.cs`; create `Goldcard/GoldcardCosem.cs`
- Test: `TestsAll/DeviceStandardRegistryTests.cs`, `DeviceStandardsCheckTests.cs`, `CosemTreeSourceTests.cs`, `CosemPageTests.cs`, `CosemCatalogTests.cs`

**Interfaces:**
- Produces, all new parameters optional and last:
  - `CosemObjectDefinition(string Key, ushort ClassId, byte Version, string Obis, string? NameKey = null, IReadOnlyList<CosemAttributeDefinition>? Attributes = null, IReadOnlyList<CosemMethodDefinition>? Methods = null)`
  - `CosemCatalogEntry(…, bool Confirm, string? LabelKey = null, string? ConfirmKey = null)`
  - `CosemMethodDefinition(byte Index, string Name, string? HelpKey = null)`
  - `IDeviceStandard.ClassNameKeys : IReadOnlyDictionary<ushort, string>`, a default member that is empty
  - `TextCatalog.CosemTextOf(this TextCatalog texts, string? key) : TextDefinition?`, null for null, throws for an undeclared key
  - `GoldcardCosem` with static `Catalog` and `Objects`, which `GoldcardDcuStandard` returns

- [ ] **Step 1: Write the failing tests**
  - `DeviceStandardRegistryTests.A_gateways_only_standard_keeps_its_whole_catalog`: `CatalogOf(GoldcardDcuStandard.StandardCode, DeviceKind.Gateway).Entries` equals `Get(code).Catalog.Entries`; the same for `ObjectsOf`.
  - `DeviceStandardRegistryTests.A_fid2_gateway_keeps_its_clock_only`: every entry has class 8.
  - `DeviceStandardsCheckTests.An_undeclared_object_text_stops_start`: a standard whose object has `NameKey = "nope"` makes `StartAsync` throw `InvalidOperationException` containing `nope`. One theory row each for an entry's label, its confirmation, a method's help and a class name.
  - `CosemTreeSourceTests.An_object_with_its_own_rows_shows_only_them`: `ClassFor` of an object with `Attributes = [value 2]` and `Methods = [139]` has exactly those, for a standard list, a firmware list and a discovered list.
  - `CosemPageTests.A_goldcard_dcu_lists_its_serial_number_and_firmware`: the tree has `data-obis` `0-0:96.1.0.255` and `0-0:96.1.9.255` with the texts "DCU serial number" and "DCU firmware version".

- [ ] **Step 2: Run them.** Expected: they do not compile; after stubs, they fail.

- [ ] **Step 3: Implement**
  - `CatalogOf` and `ObjectsOf` skip the gateway cut when `standard.ForGatewaysOnly`.
  - `CosemTreeSource` builds a known object as `known with { Version = row.Version }`, so names and rows survive. `ClassFor` returns the object's own rows when it has any.
  - Text lookups try the key on the object, entry or method first, then today's `CosemUiTexts` tables.
  - `DeviceStandardsCheck` calls `CosemTextOf` for every key of every standard.
  - Goldcard objects: clock, serial number and firmware version (class 1, attribute 2 only, `visible-string`).

- [ ] **Step 4: Run** the five classes, `CosemRowCommandsTests` and `GoldcardPanelTests`. Expected: PASS.

- [ ] **Step 5: Commit** `A device standard names its own COSEM objects, rows and commands`

### Task 2: Class and OBIS code identify an object

**Files:**
- Modify: `Domain/DeviceStandards/Cosem/CosemObjectList.cs`
- Modify: `Contracts/DeviceProfiles/Commands/Cosem/GetCosemObjectValuesQueryCommand.cs`, its validator and handler, `App/…/ICosemRequestQueryRepository.cs`, `Infra/DeviceProfiles/Repositories/Queries/CosemRequestQueryRepository.cs`
- Modify: `Blazor/DeviceProfiles/Cosem/`: `CosemTreeSource.cs`, `CosemObjectTree.razor(.cs)`, `CosemPage.razor(.cs)`
- Test: `TestsAll/CosemCatalogTests.cs`, `CosemTreeSourceTests.cs`, `CosemObjectValuesTests.cs`, `CosemPageTests.cs`

**Interfaces:**
- Produces:
  - `CosemObjectList.Find(string obis, ushort? classId = null)` and `CosemTreeSource.Find(string obis, ushort? classId = null)`; without a class, the first match in list order
  - `GetCosemObjectValuesQueryCommand(DeviceProfileId Id, ushort ClassId, string Obis)`
  - `GetLatestValuesAsync(DeviceProfileId id, ushort classId, string obis, CancellationToken)`
  - Page query parameter `class` beside `obis`

- [ ] **Step 1: Write the failing tests**
  - `CosemCatalogTests.Two_classes_may_share_an_obis_code`: a list with (18, `0-0:25.8.0.255`) and (49, same) finds each by class, and the first without one. Two objects with the same class and code still throw `ArgumentException`.
  - `CosemTreeSourceTests.Both_classes_of_one_code_are_listed`, for a firmware list and a discovered list.
  - `CosemObjectValuesTests.Values_of_another_class_on_the_same_code_are_not_returned`: stored Gets of 18/3 and 49/6; asking for class 49 returns index 6 only.
  - `CosemPageTests.The_address_with_obis_alone_still_opens_the_object` and `Selecting_an_object_puts_its_class_in_the_address`.
  - `CosemPageTests.The_spinner_stays_with_the_object_that_was_sent`: start a Get, select an object of another class with the same code; its panel shows no spinner.

- [ ] **Step 2: Run them.** Expected: FAIL.

- [ ] **Step 3: Implement.** The page holds `(ushort ClassId, string Obis)? sendingObject` and `loadedObject`. It passes `SendingKey` to the panel only when the selected object is `sendingObject`. The tree marks its selection by both values and adds `data-class` to each item. The SQL adds `AND r.class_id = @ClassId`.

- [ ] **Step 4: Run** the four classes, `CosemPageFollowUpTests`, `CosemPageObjectListTests` and `CosemReadScopeTests`. Expected: PASS.

- [ ] **Step 5: Commit** `Find a COSEM object by class and OBIS code together`

### Task 3: Value shapes

**Files:**
- Create: `Domain/DeviceStandards/Cosem/Shapes/CosemShape.cs`
- Create: `Contracts/Cosem/CosemShapeWriter.cs`, `CosemShapeReader.cs`, `CosemShapeSecrets.cs`
- Test: `TestsLoop/Cosem/CosemShapeWriterTests.cs`, `CosemShapeReaderTests.cs`, `CosemShapeSecretsTests.cs`

**Interfaces:**
- Produces:

```csharp
public abstract record CosemShape;

// One value. Length counts bytes for hex, characters otherwise. A Secret is never shown or stored in clear.
public sealed record CosemScalar(
    string DataType, CosemTextForm Form = CosemTextForm.Ascii, int MinLength = 0, int? MaxLength = null,
    long? Min = null, long? Max = null, IReadOnlyList<CosemChoice>? Choices = null, string? OtherKey = null,
    bool Secret = false) : CosemShape;

public enum CosemTextForm { Ascii, Utf8, Hex, HttpUrl }
public sealed record CosemChoice(long Value, string LabelKey);

public sealed record CosemField(string Key, string LabelKey, CosemShape Shape);
public sealed record CosemStructure(IReadOnlyList<CosemField> Fields) : CosemShape;

// Any number of one item. AsStructure writes the structure tag in place of the array tag.
public sealed record CosemList(CosemShape Item, bool AsStructure = false) : CosemShape;

// The shape depends on the value of an earlier sibling field.
public sealed record CosemDependent(string FieldKey, IReadOnlyDictionary<long, CosemShape> Cases) : CosemShape;

// An array of { enum id, value }, each id at most once, in this order.
public sealed record CosemKeyed(IReadOnlyList<CosemKeyedItem> Items) : CosemShape;
public sealed record CosemKeyedItem(long Id, string LabelKey, CosemShape Shape, bool Required);

// A structure of any values, for answers only: one column per value, headed "Value 1" onward.
public sealed record CosemOpen : CosemShape;

public sealed record CosemEmptyArray : CosemShape;   // 01 00
public sealed record CosemNull : CosemShape;         // null-data

CosemShapeWriter.ToXml(CosemShape shape, JsonNode? value) : ErrorOr<string>
CosemShapeReader.ToTable(CosemShape shape, string xml) : ErrorOr<CosemShapeTable>
CosemShapeSecrets.Has(CosemShape shape) : bool
CosemShapeSecrets.Hide(CosemShape shape, string xml) : ErrorOr<string>
CosemShapeTable(IReadOnlyList<string> HeaderKeys, IReadOnlyList<IReadOnlyList<CosemCell>> Rows)
CosemCell(string? Text, string? TextKey, bool Hidden)
```

  - Input is JSON: a string for a scalar (a choice by its number), an object by field key for a structure, an array for a list, an object by id for a keyed value, null or absent for the last two.
  - Limits and required keys bind the writer only. The reader and `Hide` take a keyed value's ids in any order and an empty value, since a DCU answers so (section 5.2.3.3).
  - Writer errors are `Error.Validation(path, …)` with paths like `[1].secret.0`. No message quotes the value.
  - `Hide` replaces each secret element with `<Hidden />`. An answer that does not fit the shape is an error, never a partly hidden text. The reader shows `<Hidden />` as a hidden cell.

- [ ] **Step 1: Write the failing writer tests**
  - Theory over scalars: `visible-string` "internet"; `long-unsigned` "4059" gives `<UInt16 Value="0FDB" />`; "65536" and "" are refused; `Hex` with 15 bytes against `MinLength = 16` is refused; `HttpUrl` takes `http://10.101.1.82:8080` and refuses `ftp://x` and `10.0.0.1`; a non-ASCII character in `Ascii` is refused; `Utf8` takes "é".
  - `A_dependent_field_follows_its_sibling`: sign-in 0 writes `CosemEmptyArray`, 1 an octet string, 2 the keyed array.
  - `A_missing_required_key_is_refused_at_its_path`, `An_optional_key_left_out_is_not_written`.
  - `An_error_never_quotes_the_value`: a bad secret `S3cretS3cret` is in no error's description or metadata.

- [ ] **Step 2: Write the failing reader and secrets tests**
  - `An_empty_list_is_a_table_with_no_rows`; `An_unknown_choice_shows_the_other_text_or_its_number`; `CosemOpen` gives one column per value; a `float32` of `FFFFFFFF` is a cell with `TextKey` `CosemUiTexts.NotSet`'s key.
  - `Hide_replaces_every_secret_and_nothing_else`, over a meter row for each sign-in, 0 included.
  - `Hide_refuses_an_answer_of_another_shape`: a scalar for a list, a row with six fields, a sign-in with no case, broken XML.

- [ ] **Step 3: Run them.** Expected: they do not compile.

- [ ] **Step 4: Implement**, reusing `CosemTypedValue.ToXml` for the number types and `CosemData` for octet strings. Read XML with DTDs prohibited, as `CosemAccessSelection` does. Declare `CosemUiTexts.NotSet` ("not set") and `CosemUiTexts.Hidden` ("Hidden"); Contracts takes their keys from constants, since it cannot see Blazor.

- [ ] **Step 5: Run** the three classes. Expected: PASS.

- [ ] **Step 6: Commit** `Describe a COSEM value by its shape: write it, read it, hide its secrets`

### Task 4: Shaped and strongly confirmed writes, server side

**Files:**
- Modify: `Domain/DeviceStandards/Cosem/CosemCatalogEntry.cs`, `CosemValueKind.cs`, `Classes/CosemInterfaceClass.cs`
- Modify: `Contracts/DeviceProfiles/Commands/Cosem/WriteCosemObjectCommand.cs`, `App/DeviceProfiles/Commands/Cosem/WriteCosemObjectCommandValidator.cs`, `WriteCosemObjectCommandHandler.cs`, `CosemRequestCheck.cs`
- Modify: `Config/DeviceProfiles/DeviceProfileTexts.cs`, `Goldcard/GoldcardCosem.cs`, `GoldcardTexts.cs`
- Test: `TestsAll/CosemCommandValidationTests.cs`, `CosemTaskTests.cs`; create `TestsAll/GoldcardCosemTests.cs`

**Interfaces:**
- Consumes: Task 3's shapes and writer.
- Produces:
  - `CosemValueKind.Shaped`
  - `CosemCatalogEntry(…, CosemShape? Shape = null, bool Strong = false)` and `CosemAttributeDefinition(…, CosemShape? Shape = null)`, which describes the answer of a Get
  - `WriteCosemObjectCommand(DeviceProfileId Id, string CatalogEntry, CosemClockValue? Clock, string? Value = null, string? ConfirmedName = null)`; for a shaped entry `Value` is the JSON text
  - `CosemRequestCheck.FindObjectAsync(DeviceProfileId id, ushort classId, string obis, CancellationToken) : Task<CosemObjectDefinition?>` and `NameOfAsync(DeviceProfileId id, CancellationToken) : Task<string?>`
  - `DeviceProfileTexts.CosemConfirmName`: "Type {Name} to confirm."
  - Goldcard entries, each with its object, label and confirmation text:

| Key | Object, attribute or method | Value | Strong |
|---|---|---|---|
| `goldcard.apn.set` | 1, `0-0:96.50.25.255`, 2 | `visible-string`, 0 to 48 | yes |
| `goldcard.gprs-user.set` | 1, `0-0:96.50.29.255`, 2 | `visible-string`, 0 to 48 | yes |
| `goldcard.heartbeat.set` | 1, `0-0:96.50.37.255`, 2 | `utf8-string`, 1 to 48 | no |
| `goldcard.hes-address.set` | 1, `0-0:96.50.23.255`, 2 | `visible-string`, 1 to 48 | yes |
| `goldcard.hes-port.set` | 1, `0-0:96.50.24.255`, 2 | `long-unsigned`, 1 to 65535 | yes |
| `goldcard.backup-address.set` | 1, `0-0:96.50.21.255`, 2 | `visible-string`, 1 to 48 | yes |
| `goldcard.backup-port.set` | 1, `0-0:96.50.22.255`, 2 | `long-unsigned`, 1 to 65535 | yes |
| `goldcard.reboot` | 1, `0-0:96.50.0.255`, method 139 | `CosemNull` | yes |

  The maximum of 48 for the addresses, and for the heartbeat, is this plan's own; the document gives none.

- [ ] **Step 1: Write the failing tests**
  - `CosemCommandValidationTests`, on a ready Goldcard DCU profile: a strong entry without `ConfirmedName`, with another DCU's number, and with the right number in lower case is refused on `ConfirmedName`; the exact number passes. `ConfirmedName` on an entry that is not strong is ignored. A shaped entry with text that is not JSON, and with port `"0"`, is refused on `Value`.
  - `CosemTaskTests.A_shaped_write_queues_its_xml`: `goldcard.hes-port.set` with `"4059"` queues class 1, `0-0:96.50.24.255`, index 2, value `<UInt16 Value="0FDB" />`.
  - `GoldcardCosemTests.Every_command_has_an_object_a_label_and_a_confirmation`, and `No_command_deletes_by_type`: no entry on `0-0:96.50.0.255` has index `0x86` or `0x88`.

- [ ] **Step 2: Run them.** Expected: FAIL.

- [ ] **Step 3: Implement.** The confirmed name is compared ordinally with the target profile's logical device name. JSON is parsed once in the validator and once in the handler, each through `CosemShapeWriter`.

- [ ] **Step 4: Run** the three classes and `CosemRequestStoreTests`. Expected: PASS.

- [ ] **Step 5: Commit** `Writes with a shaped value and a typed confirmation; the first Goldcard commands`

### Task 5: Secrets stay out of the database and the log

**Files:**
- Create: `Contracts/Cosem/ICosemValueProtector.cs`, `Data/CosemRequests/CosemValueProtector.cs`
- Create: migration `AddCosemRequestValueProtected` in `Data/Migrations/`
- Modify: `Domain/CosemRequests/CosemRequest.cs` and its entity configuration, `App/…/CosemRequestRunner.cs`, `CosemRequestRow.cs`, `GetCosemRequestsQueryCommandHandler.cs`, `WriteCosemObjectCommand*.cs`, `SendCosemRequestCommandValidator.cs`
- Modify: `Infra/CosemRequests/CosemWork.cs`, `CosemRequestQueue.cs`, `CosemRequestStore.cs`, `Infra/Dlms/Cosem/CosemRequestSender.cs`, `CosemRequestWorker.cs`, `Infra/Dlms/ConnectorSchemaCheck.cs`
- Modify: `src/Modules/Connector/Sergin.MeterMinder.Connector/DeviceProfiles/DeviceProfileInstallationExtensions.cs`, `Goldcard/GoldcardCosem.cs`, `GoldcardTexts.cs`
- Test: create `TestsAll/CosemSecretTests.cs`; modify `CosemRequestQueueTests.cs`, `CosemRequestSchemaTests.cs`, `ConnectorSchemaCheckTests.cs`; `TestsLoop/Connector/CosemRequestSenderTests.cs`, `CosemRequestWorkerTests.cs`

**Interfaces:**
- Produces:
  - `ICosemValueProtector { string Protect(string text); string? Unprotect(string protectedText); }`, null when it cannot be opened
  - `WriteCosemObjectCommand(…, bool ValueIsProtected = false)`
  - `CosemTarget(…, bool ValueIsProtected = false)`, `CosemWork(…, bool ValueIsProtected = false, string? Standard = null)`
  - Column `cn.cosem_request.value_protected boolean NOT NULL DEFAULT false`
  - Entry `goldcard.gprs-password.set`: 1, `0-0:96.50.30.255`, 2, `visible-string` 0 to 48, `Secret`, strong. The attribute's own `Shape` is secret too.
  - Texts in `DeviceProfileTexts`: `CosemValueMustBeProtected`, `CosemSecretFreeForm` ("This value holds a secret. Use the ready-made command."), `CosemSecretUnreadable` ("The answer holds a secret and could not be read, so it was not stored.")

- [ ] **Step 1: Write the failing database tests in `CosemSecretTests`.** The secret is `S3cretS3cret`.
  - `A_secret_write_leaves_no_secret_in_the_database`: start the task as the page does and let it queue. Then search every text and jsonb column of every `cn` table, listed from `information_schema.columns`, for the secret, its hex form and its Base64 form. No hit; `value_protected` is true.
  - `A_refused_secret_write_leaves_no_secret`: the same search after a wrong `ConfirmedName`, and after an unprotected value (refused with `CosemValueMustBeProtected`).
  - `A_free_form_set_of_a_secret_attribute_is_refused`, in both spellings of the OBIS code. A free-form Set of the APN is accepted.
  - `The_history_shows_a_protected_value_as_hidden`: the query's item has no value text.

- [ ] **Step 2: Write the failing Connector tests**
  - `CosemRequestSenderTests.A_protected_value_is_opened_before_it_is_sent`: the built request holds the clear element. One that cannot be opened is `RequestNotSent`, and nothing is sent.
  - `CosemRequestWorkerTests.A_secret_answer_is_hidden_before_it_is_stored`: a Get of the GPRS password with `Standard = "goldcard-dcu"` completes with `<Hidden />`. An answer of another type completes as failed with `CosemSecretUnreadable` and no `result_xml`. The captured log holds no secret.
  - `CosemRequestWorkerTests.An_answer_without_secrets_is_stored_as_it_came`, for Goldcard and for `Standard = null`.
  - `CosemRequestQueueTests.A_claim_names_the_devices_standard`; `ConnectorSchemaCheckTests`: a database without `value_protected` is out of date.

- [ ] **Step 3: Run them.** Expected: FAIL.

- [ ] **Step 4: Implement**
  - Migration: `dotnet ef migrations add AddCosemRequestValueProtected`, then a file-scoped namespace in the new `.cs`.
  - The handler opens the JSON, builds the XML and protects it again for the row. The validator requires `ValueIsProtected` exactly when the entry's shape has a secret.
  - The claim's `RETURNING` adds `r.value_protected` and the standard of the profile's live model profile. Hiding happens in the worker's own `CompleteAsync`, the one place every result passes.
  - The free-form check normalizes the OBIS code and asks `FindObjectAsync` whether the attribute's shape has a secret.
  - `ConnectorSchemaCheck` looks for the new column as well as `password`.

- [ ] **Step 5: Run** all classes above, `CosemTaskTests` and `WorkerHostTests`. Expected: PASS.

- [ ] **Step 6: Commit** `Protect secret COSEM values on the way out and hide them on the way back`

### Task 6: The query by meter and date, and the size check

**Files:**
- Create: `Contracts/Cosem/CosemMeterSelection.cs`
- Modify: `Contracts/Cosem/CosemAccessSelection.cs`, `Contracts/…/ReadCosemAttributeCommand.cs`, its validator and handler, `Domain/…/Classes/CosemInterfaceClass.cs`, `App/…/GetCosemRequestsQueryCommandHandler.cs`
- Modify: `Infra/Dlms/Cosem/CosemRequestSender.cs`, `Config/DeviceProfiles/DeviceProfileTexts.cs`
- Test: `TestsLoop/Cosem/CosemAccessSelectionTests.cs`, `TestsLoop/Connector/CosemRequestSenderTests.cs`, `TestsAll/CosemCommandValidationTests.cs`

**Interfaces:**
- Produces:
  - `CosemMeterSelection(string MeterNumber, DateTime From, DateTime To)`, times of kind `Unspecified`, the DCU's own clock
  - `CosemAccessSelection.Meter = 3`, `Build(CosemMeterSelection)`, `ReadMeter(byte?, string?) : CosemMeterSelection?`
  - `ReadCosemAttributeCommand(…, CosemSelection? Selection = null, CosemMeterSelection? MeterSelection = null)`
  - `CosemAttributeDefinition(…, bool ByMeter = false)`
  - `DeviceProfileTexts.CosemRequestTooLarge`: "Too large for one request. Send fewer meters."

- [ ] **Step 1: Write the failing tests**
  - `CosemAccessSelectionTests.A_meter_query_is_the_vendors_example`: Get of 7, `1-0:99.1.0.255`, 2 with meter `64601013`, 2023-04-27 00:00 to 10:00 and invoke id `81` encodes to

```text
C0 01 81 00 07 01 00 63 01 00 FF 02 01 03 02 04
0A 08 36 34 36 30 31 30 31 33 09 0C 07 E7 04 1B 04 00 00 00 00 80 00 FF
0A 08 36 34 36 30 31 30 31 33 09 0C 07 E7 04 1B 04 0A 00 00 00 80 00 FF
```

  - `Build` then `ReadMeter` gives the same selection. `ReadMeter` of a selector 1 or 2 is null, and `Read` of selector 3 is null.
  - `CosemCommandValidationTests`: on an attribute with `ByMeter`, a plain Get and a `Selection` are refused, a `MeterSelection` passes. On a FID2 buffer a `MeterSelection` is refused. Refused too: From not before To, more than 31 days, a meter number that is empty, over 32 characters or not ASCII.
  - `CosemRequestSenderTests.A_request_over_the_pdu_size_is_not_sent`: with a password sign-in and max PDU 128, an APDU of 129 bytes fails with `CosemRequestTooLarge` and nothing reaches the connection; 128 bytes is sent. A FID2 meter is not checked.

- [ ] **Step 2: Run them.** Expected: FAIL.

- [ ] **Step 3: Implement.** The JSON round trip of a task keeps the times as typed: no conversion to UTC. The APDU is the encoded frame without its 8-byte wrapper header. The check applies only to a device that signs in with a password itself.

- [ ] **Step 4: Run** the three classes and `CosemPageTests`. Expected: PASS. No Goldcard buffer exists yet, so the validation tests build their object through a registry made with `FromTypes` and a small test standard.

- [ ] **Step 5: Commit** `Read a DCU's stored rows by meter and date; refuse a request that is too large`

### Task 7: The page

**Files:**
- Create: `Blazor/DeviceProfiles/Cosem/CosemShapeEditor.razor(.cs)`
- Modify: `Blazor/DeviceProfiles/Cosem/`: `CosemRowEditor.razor(.cs)`, `CosemRowCommands.cs`, `CosemRowSend.cs`, `CosemPage.razor.cs`, `CosemAttributeRow.razor(.cs)`, `CosemMethodRow.razor(.cs)`, `CosemValueFormatter.cs`, `CosemRequestText.cs`, `CosemResultDialog.razor`, `CosemUiTexts.cs`
- Test: `TestsAll/CosemRowCommandsTests.cs`, `CosemPageTests.cs`, `CosemResultFormatterTests.cs`; create `TestsAll/CosemShapeEditorTests.cs`

**Interfaces:**
- Consumes: Tasks 3 to 6.
- Produces:
  - `CosemShapeEditor` with parameters `Shape`, `Value` (`JsonNode?`), `ValueChanged`, `LabelText`
  - `CosemSendKind.ReadByMeter`, button key `{obis}:a{index}:by-meter`, text "By meter and date"
  - `CosemRowCommand(…, CosemShape? Shape = null, bool Strong = false)`
  - `CosemRowSend(…, CosemMeterSelection? MeterSelection = null, string? ConfirmedName = null)`
  - `CosemRowEditor` and both row components take `DeviceName`

- [ ] **Step 1: Write the failing tests**
  - `CosemRowCommandsTests`: an attribute with `ByMeter` offers by-meter only, no Get, By date or Last rows. A method in the object's own rows with no catalog entry has no button, for a free-form holder too. A secret attribute has no free-form Set.
  - `CosemShapeEditorTests`: a scalar with choices is a select; a list adds and removes rows; changing sign-in from LLS to HLS replaces the password field by four key fields and drops what was typed; secret inputs have `type="password"`; a list of plain scalars is one text area with one value per line, blank lines ignored.
  - `CosemPageTests.A_strong_command_waits_for_the_device_name`: the alert has `Severity.Error`, Send is disabled until the exact number is typed, and the command carries it as `ConfirmedName`.
  - `CosemPageTests.A_secret_value_leaves_the_page_protected`: the started command has `ValueIsProtected` and a `Value` without the secret.
  - `CosemPageTests.By_meter_and_date_sends_the_typed_times`: with the page in a time zone other than UTC, `From` equals what was typed.
  - `CosemResultFormatterTests`: an answer with a shape is a table under the shape's headers, with "Hidden" and "not set" cells; an answer that does not fit its shape shows as today.

- [ ] **Step 2: Run them.** Expected: FAIL.

- [ ] **Step 3: Implement.** The page protects the value in `Template(row)`. The editor clears secrets when it closes. The times fields carry the hint "The DCU's own clock time." Match the mock-up's layout; panels are `MudPaper`.

- [ ] **Step 4: Run** the four classes, `CosemPageFollowUpTests`, `CosemPageSignTests` and `CosemPageObjectListTests`. Expected: PASS.

- [ ] **Step 5: Commit** `COSEM page: shaped values, typed confirmation, result tables and the query by meter`

### Task 8: A firmware object list from the standard's list

**Files:**
- Modify: `Contracts/FirmwareObjectLists/Commands/Create/CreateFirmwareObjectListCommand.cs`, its configuration, validator and handler; the query and response behind `GetFirmwareObjectListQueryCommand`
- Modify: `Domain/FirmwareObjectLists/FirmwareObjectList.cs`
- Modify: `Blazor/FirmwareObjectLists/Pages/FirmwareObjectListPage.razor(.cs)`, `FirmwareObjectListUiTexts.cs`
- Test: `TestsAll/FirmwareObjectListCommandTests.cs`, `FirmwareObjectListPageTests.cs`

**Interfaces:**
- Produces:
  - `CreateFirmwareObjectListCommand(FirmwareVersionReference FirmwareVersionId, DeviceProfileId? DeviceProfileId, bool FromStandard = false)`
  - `FirmwareObjectList.CreateManual(FirmwareVersionReference id, IReadOnlyCollection<CosemObjectRow> rows)`, source `Manual`
  - `StandardObjectCount` (int) on the page's response
  - Button `data-command="create-from-standard"`, text "Create from the standard's list"

- [ ] **Step 1: Write the failing tests**
  - `From_standard_takes_every_object_of_the_models_standard`: for a Goldcard DCU model the rows equal `ObjectsOf(goldcard-dcu, Gateway)` as (class, OBIS, version), and the source is `Manual`.
  - Refused: `FromStandard` together with a device; a model whose standard lists nothing; a version that has a list.
  - Page: the button shows with `StandardObjectCount > 0` and the update right, not for a Generic model, and not once a list exists.

- [ ] **Step 2: Run them.** Expected: FAIL.

- [ ] **Step 3: Implement**, finding the standard through the version's model copy, its model profile and `DeviceStandardRegistry.ObjectsOf`.

- [ ] **Step 4: Run** both classes. Expected: PASS.

- [ ] **Step 5: Commit** `Start a firmware object list from the standard's list`

- [ ] **Step 6: Close pull request 1.** Update `src/Modules/Connector/CLAUDE.md` for Tasks 1 to 8: shapes, secrets, class and OBIS, strong confirmation, the gateway rule, the new column and its deploy order. Build with 0 warnings, run both suites in full at the same time, then `graphify update .` and the repair script. Ask before pushing.

### Task 9: The simulated DCU answers the document's objects

**Files:**
- Create: `tools/Sergin.MeterMinder.DeviceSimulator/Meters/GoldcardObjects.cs`
- Modify: `tools/Sergin.MeterMinder.DeviceSimulator/Meters/SimulatedGoldcardGateway.cs`, `GoldcardRecord.cs`
- Test: `TestsLoop/Simulator/SimulatedGoldcardGatewayTests.cs`

**Interfaces:**
- Produces: `GoldcardObjects.TryAnswer(ReadOnlySpan<byte> apdu, out byte[] answer, out GoldcardEffect effect) : bool`, false for an object it does not hold, which then goes to `SimulatedMeterServer`. `GoldcardEffect` is `None` or `Reboot`. State lives as long as the simulated DCU, across connections.

- [ ] **Step 1: Write the failing tests**, sending raw APDUs of the vendor document:
  - Meter list Set (section 5.2.3.2), answered `C5 01 49 00`; a Get then returns both meters.
  - Delete of two meters (5.2.3.4), answered `C7 01 43 00`; a Get then returns `01 00`. Deleting an unknown meter answers an action result other than 0.
  - Topology Get (5.2.6.2) returns the document's three nodes, byte for byte.
  - URL Set (5.2.7.3), then upload `C3 01 44 00 00 31 00 00 19 08 00 FF 01 01 11 01`, answered `C7 01 44 00 00`; the record counts one upload of file 1.
  - Load profile query (Task 6's bytes) returns rows of that meter within the range only.
  - Reboot: the connection closes and the DCU dials again with its meter list kept.
  - Before a sign-in, each of them is refused as today.
  - Methods `0x86` and `0x88` answer an action result other than 0.

- [ ] **Step 2: Run them.** Expected: FAIL.

- [ ] **Step 3: Implement** on bytes, not through the Gurux server: class 49 and methods 129 and 139 are not in its model. Every answer must fit one APDU; the buffers hold few enough rows for that. Image start, verify and activate move the status 0, 1, 3, 6.

- [ ] **Step 4: Run** `SimulatedGoldcardGatewayTests`, `GoldcardConnectTests` and `GoldcardRequestTests`. Expected: PASS.

- [ ] **Step 5: Commit** `Simulated Goldcard DCU: meter list, topology, stored rows, log, image and reboot`

### Task 10: The remaining Goldcard commands

**Files:**
- Modify: `Goldcard/GoldcardCosem.cs`, `GoldcardTexts.cs`; create `Goldcard/GoldcardShapes.cs`
- Modify: `catalog-keys.txt`, `dev-seed.sql`
- Test: `TestsAll/GoldcardCosemTests.cs`; create `TestsLoop/Connector/GoldcardCosemBytesTests.cs`, `TestsLoop/EndToEnd/GoldcardCosemTests.cs`

**Interfaces:**
- Consumes: everything above.
- Produces the remaining objects and entries of the spec's tables. Entry keys:

| Key | Class, OBIS, index | Shape |
|---|---|---|
| `goldcard.meters.set` | 1, `0-0:96.54.1.255`, 2 | list of meter rows, see below |
| `goldcard.meters.delete` (strong) | 1, `0-0:96.50.0.255`, method 129 | `CosemList(visible-string 1 to 32, AsStructure: true)` |
| `goldcard.log-url.set` | 49, `0-0:25.8.0.255`, 6 | `visible-string`, `HttpUrl`, 1 to 128 |
| `goldcard.log.upload` | 49, `0-0:25.8.0.255`, method 1 | `unsigned`, choices 1 to 15 and 255 "All" |
| `goldcard.image-type.set` | 1, `0-128:96.60.0.255`, 2 | structure: kind `enum` 0 to 3, id `double-long-unsigned`, MD5 `octet-string` hex 16, version `visible-string` 1 to 48 |
| `goldcard.image.start` | 18, `0-128:44.0.0.255`, method 1 | structure: version `octet-string` ASCII 1 to 48, size `double-long-unsigned` from 1 |
| `goldcard.image.verify` | same, method 3 | none, `ActionZero` |
| `goldcard.image.activate` (strong) | same, method 4 | none, `ActionZero` |
| `goldcard.image-types.set` | 18, `0-0:25.8.0.255`, 3 | list of `visible-string` 1 to 48 |
| `goldcard.image-meters.set` | 18, `0-0:25.8.0.255`, 4 | list of `visible-string` 1 to 32 |

  - Meter row: number `octet-string` ASCII 1 to 32; group `double-long-unsigned`, because the bytes have tag `06`; type `enum` 10, 11, 13; sign-in `enum` 0, 1, 2; secret, dependent on sign-in: 0 `CosemEmptyArray`, 1 a secret ASCII octet string 1 to 32, 2 `CosemKeyed` with secret 16-byte hex values, ids 0, 2 and 1 required and 3 optional.
  - Topology answer: the eight fields of section 5.2.6.1. The address is `long-unsigned`, signal and status are `unsigned`, status 1 is "Joined" and any other "Joining".
  - Ten buffers (class 7, attribute 2, `ByMeter`) with the OBIS codes of the spec. Their answers are a list of structures: record number (`long64`), meter, and `CosemOpen`. A value that is an octet string of 12 bytes shows as a date-time.
  - Method 2 of the image object has a help text and no entry: "Sending a firmware file is not available here."
  - `ClassNameKeys`: 18 "Image transfer", 49 "Log upload".

- [ ] **Step 1: Write the failing byte tests** in `GoldcardCosemBytesTests`, from JSON through the writer, `BuildRequest` and the wrapper builder:
  - The meter list Set of section 5.2.3.2, whole APDU, invoke id `49`: meters 175800006421 (group 6, PLC, LLS `12345678`) and 175100000611 (group 2, PLC, HLS with the document's EK, AK and GK).
  - Delete: `C3 01 43 00 01 00 00 60 32 00 FF 81 01 02 02 0A 0C …`. URL and upload as in Task 9. Reboot ends in `8B 01 00`.
  - Reading: the answers of sections 5.2.3.3 (four keys, one of them empty), 5.2.6.2 and 5.2.8.2 (11 rows) become the expected tables. After `Hide`, the first holds none of its keys nor the password.
  - An empty meter list reads as no rows, and a meter with sign-in 0 shows "None".

- [ ] **Step 2: Write the failing catalog tests**: the object list equals the spec's 28 rows by class, OBIS and version, the clock included; every key's text is declared; every Set and Run confirms; the strong ones are exactly these ten: reboot, delete, activate, APN, GPRS user, GPRS password, HES address, HES port, backup address and backup port.

- [ ] **Step 3: Write the failing end-to-end tests** against the simulated DCU: every entry of the catalog and a Get of every attribute succeeds; a Get of a buffer by meter succeeds; a reboot ends as succeeded, or as failed with a text that says the device may have carried it out, and the DCU is connected again; a meter list over the PDU size is refused and the DCU's list is unchanged.

- [ ] **Step 4: Run them.** Expected: FAIL.

- [ ] **Step 5: Implement** the shapes, entries, objects and texts.

- [ ] **Step 6: Run** the three classes, `CosemPageTests` and `CosemSecretTests`, with `goldcard.meters.set` added to the secret search. Expected: PASS.

- [ ] **Step 7: Commit** `All commands of the Goldcard DCU document`

### Task 11: Guides and the live check

**Files:**
- Modify: `src/Modules/Connector/CLAUDE.md`, `src/Hosts/Sergin.MeterMinder.Hosts.Connector/README.md`

- [ ] **Step 1: Write the guides.** Connector guide: how an integration adds an object, a command, a shape and a secret; what is assumed and not confirmed on a real DCU (the spec's list). README: what the log upload needs besides this system, and that secrets cross the network in clear.

- [ ] **Step 2: Build and run everything.** `dotnet build Sergin.MeterMinder.slnx`: 0 warnings. Then both suites in full, at the same time. Expected: no failures.

- [ ] **Step 3: Live check in Docker Compose**, after `docker ps`:
  - On the COSEM page of `GCED90000005`: read and write the meter list, read the topology, query load profile 1, change the heartbeat, reboot, and see it connected again.
  - Create a firmware list from the standard's list, remove the topology, and see it leave the tree.
  - Search the `cn` tables and the container logs for the password that was typed. Expected: no hit.
  - A FID2 meter and a FID2 gateway show the same rows as before.
  - Stop with `down`.

- [ ] **Step 4: Refresh the graph**: `graphify update .` and `python .claude/skills/graphify/scripts/graphify_repair.py`.

- [ ] **Step 5: Commit** `Guides for the Goldcard COSEM commands`. Ask before pushing.
