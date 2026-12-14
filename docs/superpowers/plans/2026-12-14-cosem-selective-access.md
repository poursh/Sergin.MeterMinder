# COSEM Selective Access (step 3) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Read a profile generic `buffer` (class 7, attribute 2) from the COSEM page by date range ("By date") or as the newest N rows ("Last rows"), through DLMS selective access.

**Architecture:** `ReadCosemAttributeCommand` gains an optional `CosemSelection`. The handler turns it into the Blue Book access selector (1 = range, 2 = entry) and its parameters as one GXDLMS data element, stored on the `cn.cosem_request` row in two new nullable columns. The Connector adds an `AccessSelection` element to the `GetRequestNormal` it sends. The page replaces the buffer row's "Comes with date and entry reads" caption with two buttons. "By date" sends one range read. "Last rows" reads `entries_in_use` (attribute 7) first, then sends one entry read for the newest N rows.

**Tech Stack:** .NET 10, Blazor Server + MudBlazor 9.12, PostgreSQL (Npgsql + Dapper raw SQL), EF Core migrations, xUnit, Gurux SimpleXml request and data format, Gurux server in the simulator.

**Spec:** `docs/superpowers/specs/2026-12-14-cosem-page-redesign-design.md`, section "Step 3 (outline): selective access", plus "No plain Get on profile generic buffer", "Anti-goals" and "Constraints". The spec gives step 3 in outline only. The decisions it leaves open are made in "Decisions" below, and Task 7 writes them back into the spec.

## Decisions (my calls; the spec's outline leaves them open)

- **Range restricting object:** always the clock, `{8, 0-0:1.0.0.255, attribute 2, data_index 0}`. The FID2 load profile and event log both capture the clock first, and so do almost all meters. Reading `capture_objects` first would double every read.
- **Range bounds:** COSEM date-time in UTC, deviation 0, clock status `00`. This is the same form "Sync to HES" sends. The operator types them in the page's UI time zone, and the page converts them to UTC. `selected_values` is an empty array, which means all columns.
- **Entry parameters:** `from_entry`, `to_entry` (UInt32, 1-based, oldest first), `from_selected_value` = 1 and `to_selected_value` = 0 (all columns).
- **"Last rows" is two reads, the way "Get scaled" is.** First a Get of attribute 7 (`entries_in_use`) = n, then an entry read from `max(1, n − N + 1)` to `n`. If n is 0, no second read is sent and the page says so. This needs no new Connector behaviour. A row captured between the two reads shifts the window by one, which is acceptable.
- **Limits:** a range of at most 31 days, and at most 1000 entries. "Last rows" defaults to 96 (one day of 15-minute rows). "By date" defaults to yesterday 00:00 to today 00:00 in the UI time zone.
- **Selective access only where the class table says `NeedsSelectiveAccess`**, today only 7/2. A selection on any other attribute is refused. A plain Get of 7/2 stays refused. Free-form is unchanged: it never sends a selection, and a free-form holder can still send a full Get of the buffer through "Any object…".
- **Storage:** `cn.cosem_request` gains `access_selector smallint NULL` and `access_xml text NULL`, as the selector and its parameters element. Old rows keep NULL, which means a plain Get.

## Global Constraints

- Every warning is an error (`AnalysisMode=All`, SonarAnalyzer, nullable). Code must pass analysis the first time.
- `.razor` holds markup only; all C# goes in the `.razor.cs` partial. No `@code`.
- Blazor injects `ISerginDispatcher` only, never `ISender`/`IMediator`.
- Every visible text is a `TextDefinition`/`FieldText`.
- New ids use `Guid.CreateVersion7()`. Every write command has a FluentValidation validator next to its handler.
- New migration file: change it to a file-scoped namespace, and leave `.Designer.cs` and the snapshot alone. The Connector host never migrates.
- Anti-goal: "A Get must never write". Every selection builds a `GetRequestNormal` only.
- Access selection XML, verbatim shape (as in `src/Libraries/Dlms/Sergin.Dlms.Tests/Fixtures/get-request-normal-selective.xml.txt`):
  `<AccessSelection><AccessSelector Value="01" /><AccessParameters>{one data element}</AccessParameters></AccessSelection>`, placed after `<AttributeDescriptor>` inside `<GetRequestNormal>`.
- Range element: `Structure(Structure(UInt16 0008, OctetString 0000010000FF, Int8 02, UInt16 0000), OctetString from, OctetString to, Array Qty 00)`.
- Entry element: `Structure(UInt32 from, UInt32 to, UInt16 0001, UInt16 0000)`.
- Limits, verbatim: `MaxRangeDays = 31`, `MaxEntries = 1000`, `DefaultLastRows = 96`.
- Task name unchanged: `cn.device-profile.read-cosem-attribute`, under the `cosem-read` permission.
- Pins: `tests/Sergin.MeterMinder.IntegrationTests.All/Tasks/task-names.txt` and `.../Commands/Types/catalog-keys.txt` regenerate from a full, unfiltered test run.
- Commits under the user's identity, with no `Co-Authored-By` trailer.
- Worktree `.claude/worktrees/cosem-selective`, branch `feature/cosem-selective-access`.

## Review Focus

1. **Dates typed in a non-UTC UI time zone** (Asia/Tehran, UTC+03:30): the range sent must be the typed local times converted to UTC, not the typed digits labelled as UTC. Test in Task 6.
2. **"Last rows" N larger than `entries_in_use`** (10 rows, N = 96): the read must be entries 1 to 10, not refused. Test in Task 6.
3. **`entries_in_use` = 0:** no entry read is sent (from would be greater than to), and the page shows "The profile has no rows." Test in Task 6.
4. **Forged selection on a non-buffer attribute** (Clock 8/2 with a range): the validator refuses it with `Cosem.SelectionNotAllowed`, and no row is queued. Test in Task 4.
5. **Device switch between the two "Last rows" reads:** the second read must not go to the new device. The same guard as `SendSequenceAsync`. Test in Task 6.

---

### Task 1: Selection type and its XML (Contracts, no Docker)

**Files:**
- Create: `src/Modules/Connector/Sergin.MeterMinder.Connector.Application.Contracts/Cosem/CosemSelection.cs`
- Create: `src/Modules/Connector/Sergin.MeterMinder.Connector.Application.Contracts/Cosem/CosemAccessSelection.cs`
- Test: `tests/Sergin.MeterMinder.Connector.IntegrationTests/Cosem/CosemAccessSelectionTests.cs`

**Interfaces:**
- Produces:
  - `public sealed record CosemSelection(DateTime? FromUtc, DateTime? ToUtc, uint? FromEntry, uint? ToEntry)`. Exactly one pair is set. Two factory methods: `ByRange(DateTime fromUtc, DateTime toUtc)` and `ByEntry(uint from, uint to)`. `IsRange => FromUtc is not null`.
  - `public static class CosemAccessSelection` with:
    - `const byte Range = 1, Entry = 2`
    - `const int MaxRangeDays = 31, MaxEntries = 1000, DefaultLastRows = 96`
    - `(byte Selector, string ParametersXml) Build(CosemSelection selection)`
    - `CosemSelection? Read(byte? selector, string? parametersXml)`: the inverse of `Build`. Null for a null selector, or for XML it cannot read. It never throws.
    - `string ToXml(byte selector, string parametersXml)`: the `<AccessSelection>` element.

- [ ] **Step 1: Write the failing tests**

```csharp
[Fact] public void Range_builds_clock_restricted_structure()
{
    var (selector, xml) = CosemAccessSelection.Build(CosemSelection.ByRange(new(2025,1,1,0,0,0,DateTimeKind.Utc), new(2025,1,2,0,0,0,DateTimeKind.Utc)));
    Assert.Equal(1, selector);
    XElement s = XElement.Parse(xml);
    Assert.Equal("Structure", s.Name.LocalName);
    Assert.Equal(["0008", "0000010000FF", "02", "0000"], s.Elements().First().Elements().Select(e => e.Attribute("Value")!.Value));
    Assert.Equal(Convert.ToHexString(CosemDateTime.UtcNow(new(2025,1,1,0,0,0,DateTimeKind.Utc)).ToBytes()), s.Elements().ElementAt(1).Attribute("Value")!.Value); // deviation 0, status 00
    Assert.Equal("00", s.Elements().Last().Attribute("Qty")!.Value);
}
[Fact] public void Entry_builds_from_to_all_columns()   // ByEntry(95, 96) → UInt32 0000005F, UInt32 00000060, UInt16 0001, UInt16 0000; selector 2
[Theory] /* range and entry */ public void Read_round_trips_build(...)
[Fact] public void Read_returns_null_for_unreadable_xml() // Read(1, "<Int8 Value=\"00\" />") → null; Read(null, null) → null
[Fact] public void To_xml_wraps_selector_and_parameters() // matches the AccessSelection shape in Global Constraints
```

- [ ] **Step 2: Run** `dotnet test tests/Sergin.MeterMinder.Connector.IntegrationTests --filter CosemAccessSelectionTests`. Expected: build fails, because the types do not exist yet.
- [ ] **Step 3: Implement both files.** Build the date-times with `CosemDateTime.UtcNow(utc).ToBytes()` and `CosemData.OctetString`. Write `UInt16`/`UInt32` values as uppercase hex, padded to their width.
- [ ] **Step 4: Run the filter.** Expected: PASS.
- [ ] **Step 5: Commit** "Add the COSEM access selection for profile buffer reads".

### Task 2: Store the selection on the request (Domain, EF, raw SQL; Docker)

**Files:**
- Modify: `src/Modules/Connector/Sergin.MeterMinder.Connector.Domain/CosemRequests/CosemRequest.cs`: add `byte? AccessSelector` and `string? AccessXml`, and two optional `Queue` parameters `accessSelector = null, accessXml = null`.
- Modify: the `CosemRequest` EF configuration in `Infrastructure.Data`: columns `access_selector` (`smallint`, nullable) and `access_xml` (`text`, nullable).
- Create: migration `AddCosemRequestAccessSelection` (file-scoped namespace).
- Modify: `src/Modules/Connector/Sergin.MeterMinder.Connector.Infrastructure/CosemRequests/CosemRequestStore.cs`: the insert and the selects carry both columns.
- Modify: `src/Modules/Connector/Sergin.MeterMinder.Connector.Application/DeviceProfiles/Commands/Cosem/CosemRequestRunner.cs`: `CosemTarget` gains `byte? AccessSelector = null, string? AccessXml = null`, and `DraftAsync` passes them to `Queue`.
- Test: `tests/Sergin.MeterMinder.IntegrationTests.All/Connector/CosemRequestStoreTests.cs`, `CosemRequestSchemaTests.cs`, and the migration pin test.

**Interfaces:**
- Consumes: nothing from Task 1. The columns hold what `CosemAccessSelection.Build` returns.
- Produces: `CosemRequest.AccessSelector`, `CosemRequest.AccessXml`, and `CosemTarget(..., AccessSelector, AccessXml)`.

- [ ] **Step 1: Write the failing tests.**
  - `Queue_keeps_access_selection`: a row queued with selector 2 and an entry XML reads back the same values through `GetAsync` and `FindByRunItemAsync`.
  - `Queue_without_selection_reads_nulls`.
  - In the schema tests: both columns exist and are nullable.
- [ ] **Step 2: Run** `dotnet test tests/Sergin.MeterMinder.IntegrationTests.All --filter "CosemRequestStoreTests|CosemRequestSchemaTests|MigrationPin"`. Expected: FAIL.
- [ ] **Step 3: Implement.** Add the migration with `dotnet ef migrations add AddCosemRequestAccessSelection` for the Connector `DbContext`, the same way `AddCosemObjects` was added. Then fix its namespace.
- [ ] **Step 4: Run the filter.** Expected: PASS. Update the migration pin if the test asks for it.
- [ ] **Step 5: Commit** "Store the access selection on COSEM requests".

### Task 3: Send it (Connector Infrastructure, simulator; no Docker)

**Files:**
- Modify: `src/Modules/Connector/Sergin.MeterMinder.Connector.Infrastructure/CosemRequests/CosemWork.cs`: add `byte? AccessSelector = null, string? AccessXml = null`.
- Modify: `CosemRequestQueue.cs` `Claim`: `RETURNING ... r.access_selector AS AccessSelector, r.access_xml AS AccessXml`.
- Modify: `src/Modules/Connector/Sergin.MeterMinder.Connector.Infrastructure/Dlms/Cosem/CosemRequestSender.cs` `BuildRequest`: for a Get with a selector, append `XElement.Parse(CosemAccessSelection.ToXml(...))` after the attribute descriptor. A selector on a Set or Action throws `InvalidOperationException`.
- Modify: the test helper behind `system.Requests.Add` in `tests/Sergin.MeterMinder.Connector.IntegrationTests` to accept an optional selector and XML.
- Modify, only if Step 4 fails on the simulator: `tools/Sergin.MeterMinder.DeviceSimulator/Meters/SimulatedMeterServer.cs`. In `PreRead`, serve 7/2 with a selector by filtering the buffer yourself: inclusive range on column 1, and 1-based entries clamped to the rows present.
- Test: `tests/Sergin.MeterMinder.Connector.IntegrationTests/Cosem/CosemRequestSenderTests.cs` (create it, or add to the existing `BuildRequest` tests), and `EndToEnd/CosemRequestTests.cs`.

- [ ] **Step 1: Write the failing tests.**
  - `Build_request_get_with_selection_adds_access_selection`: the output parses, and `GetRequestNormal` has children `InvokeIdAndPriority`, `AttributeDescriptor`, `AccessSelection`, in that order.
  - `Build_request_get_without_selection_has_none`.
  - End to end against the simulator, with the load profile `1-0:99.1.0.255`:
    - `Buffer_by_range_returns_rows_in_range`: yesterday 06:00 to 08:00 UTC on the meter's clock gives an `Array` of 9 `Structure`s, and each first element lies within the range, ends included.
    - `Buffer_by_entry_returns_newest_rows`: entries 95 to 96 give 2 rows, and the second row's date-time is the newest in the buffer.
    - `Buffer_by_entry_past_end_is_clamped_or_refused_without_exception`: entries 200 to 210 give a `Succeeded` empty array or a meter result code. It never gives an exception.
- [ ] **Step 2: Run** `dotnet test tests/Sergin.MeterMinder.Connector.IntegrationTests --filter "CosemRequestSender|Buffer_by"`. Expected: FAIL.
- [ ] **Step 3: Implement** the three code changes.
- [ ] **Step 4: Run the filter.** If only the simulator's answers are wrong, apply the `PreRead` fallback above and run again. Expected: PASS. Then run the whole Connector suite: all pass.
- [ ] **Step 5: Commit** "Send selective access on COSEM Gets".

### Task 4: The command takes a selection (Application; Docker)

**Files:**
- Modify: `src/Modules/Connector/Sergin.MeterMinder.Connector.Application.Contracts/DeviceProfiles/Commands/Cosem/ReadCosemAttributeCommand.cs`: add a last parameter `CosemSelection? Selection = null`, and update the doc comment.
- Modify: `ReadCosemAttributeCommandValidator.cs`. Its rules:
  - Without a selection, the `NeedsSelectiveAccess` refusal stays.
  - A selection where `!NeedsSelectiveAccess(ClassId, Index)` is refused with code `CosemErrorCodes.SelectionNotAllowed` = `"Cosem.SelectionNotAllowed"`.
  - A range needs both bounds, `FromUtc < ToUtc`, and `ToUtc − FromUtc ≤ 31 days`.
  - Entries need `1 ≤ FromEntry ≤ ToEntry` and `ToEntry − FromEntry + 1 ≤ 1000`.
  - Exactly one pair is set. Every refusal goes through `CosemErrorCodes.SelectionInvalid` = `"Cosem.SelectionInvalid"`.
- Modify: `ReadCosemAttributeCommandHandler.cs`: `Build` the selection into `CosemTarget`.
- Modify: `CosemErrorCodes.cs`, and add the texts to `DeviceProfileTexts.cs`:
  - `SelectionNotAllowed`: "Selection not allowed" / "Only a profile buffer is read by date or by rows."
  - `SelectionInvalid`: "Selection not valid" / "Give a date range of at most 31 days, or at most 1000 rows, oldest first."
  - Change `NeedsSelectiveAccess.Detail` to "Read this attribute by date or by rows."
- Test: `tests/Sergin.MeterMinder.IntegrationTests.All/Connector/CosemCommandValidationTests.cs` and `CosemTaskTests.cs`.

- [ ] **Step 1: Write the failing tests.**
  - Validation, as a theory: buffer with a valid range passes; buffer with a valid entry selection passes; buffer without a selection gives `Cosem.NeedsSelectiveAccess`; clock 8/2 with a range gives `Cosem.SelectionNotAllowed`; from equal to to gives `Cosem.SelectionInvalid`; 32 days gives `Cosem.SelectionInvalid`; entries 1 to 1001 give `Cosem.SelectionInvalid`; FromEntry 0 gives `Cosem.SelectionInvalid`; both pairs set gives `Cosem.SelectionInvalid`.
  - Task: `Read_buffer_by_entry_queues_get_with_selector`. The queued row has `Operation Get`, class 7, index 2, `AccessSelector` 2, and `CosemAccessSelection.Read` of its XML equals the sent selection.
  - Task: `Selection_on_clock_queues_nothing`.
- [ ] **Step 2: Run** `dotnet test tests/Sergin.MeterMinder.IntegrationTests.All --filter "CosemCommandValidationTests|CosemTaskTests"`. Expected: FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run the filter.** Expected: PASS. Then run the full, unfiltered suite to regenerate `catalog-keys.txt` for the new text keys, and commit the pin.
- [ ] **Step 5: Commit** "Read a profile buffer by date or by entry".

### Task 5: History shows the selection (Application query, Presentation text; Docker)

**Files:**
- Modify: `CosemRequestItem.cs`: add `CosemSelection? Selection` as the last parameter.
- Modify: the history query (`ICosemRequestQueryRepository` implementation and `GetCosemRequestsQueryCommandHandler`): select both columns and map them with `CosemAccessSelection.Read`.
- Modify: `src/Modules/Connector/Sergin.MeterMinder.Connector.Presentation.Blazor/DeviceProfiles/Cosem/CosemRequestText.cs`: describe a selection after the attribute, as "by date {From} – {To}" (UI time zone, `yyyy-MM-dd HH:mm`) or "rows {From}–{To}". Add both texts to `CosemUiTexts.cs` with keys `HistoryByDate` and `HistoryRows`.
- Test: `tests/Sergin.MeterMinder.IntegrationTests.All/Connector/CosemTaskTests.cs` (the history item carries the selection) and the existing `CosemRequestText` tests (or `CosemPageTests`).

- [ ] **Step 1: Write the failing tests.**
  - `History_item_carries_selection`.
  - `Request_text_describes_range_in_ui_time_zone`: with Asia/Tehran, a UTC range of 2026-12-13 20:30 to 2026-12-14 20:30 reads "by date 2026-12-14 00:00 – 2026-12-15 00:00".
  - `Request_text_describes_rows`.
- [ ] **Step 2: Run the filter.** Expected: FAIL. **Step 3: Implement.** **Step 4: Run the filter.** Expected: PASS.
- [ ] **Step 5: Commit** "Show the buffer selection in COSEM history".

### Task 6: Page buttons "By date" and "Last rows" (Presentation; Docker page tests)

**Files:**
- Modify: `CosemRowCommands.cs`:
  - Add `CosemSendKind.ReadByDate` and `CosemSendKind.ReadLastRows`.
  - On an attribute with `NeedsSelectiveAccess`, when `rights.Read && meterAllowsRead`, add two buttons with keys `{obis}:a{index}:by-date` and `{obis}:a{index}:last-rows`. Both are `Operation Get`, not `Extra`, labelled `CosemUiTexts.ByDate` ("By date") and `CosemUiTexts.LastRows` ("Last rows").
  - "Get all" still skips them, because it takes `Sends == Read` only.
- Modify: `CosemRowSend.cs`: add `CosemSelection? Selection = null` and `int? Rows = null`.
- Modify: `CosemRowEditor.razor` / `.razor.cs`. `Needed` is true for both kinds.
  - **By date:** two text fields, From and To, in `yyyy-MM-dd HH:mm` in the UI time zone, which the editor gets as a new `TimeZone` parameter. Defaults are yesterday 00:00 and today 00:00. On Send, convert both to UTC and emit `CosemSelection.ByRange`. Refuse inline when From is not before To, or the span is over 31 days.
  - **Last rows:** a `MudNumericField<int>` Rows, from 1 to 1000, default 96.
- Modify: `CosemAttributeRow.razor`: show the caption only for `NotRead`. Remove `CosemUiTexts.BufferLater`.
- Modify: `CosemPage.razor.cs` `SendRowAsync`:
  - **ReadByDate:** start `ReadAttribute(obj, index) with { Selection = row.Selection }`.
  - **ReadLastRows:** under the row's key, as one sequence:
    1. Start `ReadAttribute(obj, 7)` and await `runEnd`.
    2. Query `GetCosemObjectValuesQueryCommand` for the object, and read index 7's `ResultXml` as a `UInt32` n.
    3. If the device changed or the page was disposed, stop.
    4. If n is 0, notify `CosemUiTexts.NoRows` ("The profile has no rows.") and stop.
    5. Otherwise start the entry read `ByEntry(max(1, n − rows + 1), n)`.

    Keep `sequence` and `sendingKey` as `SendSequenceAsync` does. Extract a shared helper rather than copying it.
- Modify: `CosemUiTexts.cs`: add `ByDate`, `LastRows`, `From`, `To`, `Rows`, `NoRows`, and `RangeOrder` ("From must be before To, at most 31 days apart.").
- Test: `tests/Sergin.MeterMinder.IntegrationTests.All/Connector/CosemRowCommandsTests.cs` and `CosemPageTests.cs`, in the style of the "Get scaled" tests.

- [ ] **Step 1: Write the failing tests.**
  - Row commands:
    - `Buffer_row_has_by_date_and_last_rows_without_get`.
    - `Buffer_row_without_read_right_has_no_buttons`.
    - `Get_all_skips_buffer`, which stays true.
  - Page:
    - `By_date_sends_range_in_utc`: UI zone Asia/Tehran, typed 2026-12-14 00:00 to 2026-12-15 00:00, gives a queued selection of 2026-12-13 20:30Z to 2026-12-14 20:30Z.
    - `Last_rows_reads_entries_in_use_then_newest_rows`: simulated `entries_in_use` 192, N 96, gives a second read of entries 97 to 192.
    - `Last_rows_clamps_to_one`: n 10, N 96, gives entries 1 to 10.
    - `Last_rows_with_empty_profile_sends_one_read_and_says_no_rows`.
    - `Last_rows_device_switch_stops_second_read`.
    - `Editor_refuses_reversed_range`.
- [ ] **Step 2: Run** `dotnet test tests/Sergin.MeterMinder.IntegrationTests.All --filter "CosemRowCommandsTests|CosemPageTests"`. Expected: FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run the filter.** Expected: PASS. Then run the full, unfiltered suite to regenerate the catalog-keys pin, and commit it.
- [ ] **Step 5: Commit** "Read the profile buffer by date or last rows on the COSEM page".

### Task 7: Walkthrough, docs, spec

**Files:**
- Modify: `src/Modules/Connector/CLAUDE.md`, the COSEM section: selection, columns, limits and the "Last rows" sequence.
- Modify: `docs/superpowers/specs/2026-12-14-cosem-page-redesign-design.md`: replace "Step 3 (outline)" with the "Decisions" of this plan, now designed.

- [ ] **Step 1: Run a headless walkthrough** of Hosts.All, the Connector and the simulator, following the memory note "Headless browser checks", on port 5555. Open a simulated meter's load profile `1-0:99.1.0.255`.
  - "By date" over yesterday 06:00–08:00 gives a table of 9 rows.
  - "Last rows" 4 gives 4 rows, and the newest is the last.
  - History shows both selections.
  - The event log `0-0:99.98.0.255` "Last rows" 96 gives 10 rows.
- [ ] **Step 2: Run** `dotnet build Sergin.MeterMinder.slnx` (0 warnings), the Connector suite and the full All suite. All must pass.
- [ ] **Step 3: Update both docs.**
- [ ] **Step 4: Commit** "Document COSEM selective access".
