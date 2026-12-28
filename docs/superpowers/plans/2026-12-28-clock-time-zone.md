# Clock time zone Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A connection profile can name a time zone, and its meters then get local time in place of UTC.

**Architecture:** The zone is an optional field of `ConnectionProfile`, carried by `DeviceEndpoint`. `CosemRequestSender` converts as a request leaves; stored requests stay in UTC. The simulator's demanding meters ignore the deviation, which makes the fault and the fix visible.

**Tech Stack:** .NET 10, EF Core, Dapper, xUnit, Gurux.DLMS (simulator only).

**Spec:** `docs/superpowers/specs/2026-12-28-clock-time-zone-design.md`

## Global Constraints

- Without a zone, every byte stays as today, except "Set to a value" without a deviation: status `0xFF`.
- With a zone: local time, deviation `0x8000`, status `0xFF`.
- An unknown zone sends nothing. Never fall back to UTC.
- Warnings are errors. Texts are declared in code, with Persian in `dev-seed.sql` and keys in `catalog-keys.txt`.
- Not committed until the user asks.

## Review Focus

- The zone is set while the meter is connected: the next request uses it (Task 3).
- The meter is behind a gateway whose profile has another zone: its own counts (Task 3).
- The zone text has spaces around it: it is stored trimmed (Task 2).
- A free-form Get with selective access, or a read by entry: its XML is not touched (Task 1).
- The clock is read in a local time that daylight saving skips: the read does not fail (Task 1).

### Task 1: The conversions

**Files:** Modify `CosemDateTime.cs`, `CosemAccessSelection.cs` (Application.Contracts/Cosem), `CosemRequestSender.cs`, `MeterReader.cs`, `WriteCosemObjectCommandHandler.cs`. Test: `CosemDateTimeTests`, `CosemAccessSelectionTests`, `CosemRequestSenderTests`, `FirstContactReaderTests`, and the write handler's tests.

**Interfaces (produces):**
- `CosemDateTime.LocalAt(DateTime utc, TimeZoneInfo zone)`: deviation null, status `0xFF`
- `CosemAccessSelection.InZone(byte selector, string parametersXml, TimeZoneInfo zone) : string`; anything but a UTC range comes back as given
- `CosemRequestSender.BuildRequest(CosemWork, DateTime utcNow, string invokeId = Direct, TimeZoneInfo? zone = null)`
- `MeterReader.ParseClock(string hex, TimeZoneInfo? zone = null)`

- [ ] Failing tests. Pinned bytes for 2026-12-13 10:20:30 UTC in `Asia/Tehran`: `07EA0C0D070D321E008000FF`
- [ ] Implement, tests pass

### Task 2: The field

**Files:** `ConnectionProfile.cs` (value object `ClockTimeZone`, `MaxLength` 64, `IsKnown`, `static ClockTimeZone? From(string?)` trims and maps blank to null), converter, entity configuration, migration `AddClockTimeZone`, create and update commands with handlers and validators, detail query and response, WebApi models, texts `ClockTimeZone` and `ClockTimeZoneUnknown`, seed, catalog keys. Test: `ConnectionProfileTests`, `ConnectionProfileFormTests`.

**Interfaces (produces):** last parameter `string? ClockTimeZone = null` on both commands and the response; `ConnectionProfile.ClockTimeZone`.

- [ ] Failing tests: stored and trimmed; blank is null; unknown id refused on `ClockTimeZone`; form shows, sends and clears it
- [ ] Implement, tests pass

### Task 3: The zone reaches the meter

**Files:** `IDeviceDirectory.cs` (`string? ClockTimeZone = null` on `DeviceEndpoint`), `EfDeviceDirectory.cs`, `CosemRequestSender.cs`, `MeterReader.cs`, simulator `SimulatedMeterServer.cs`. Test: `DemandingMeterTests`, `EfDeviceDirectoryTests`, a gateway test.

- [ ] Simulator: a demanding meter is at −210, takes any written time and range limit as local, and reports −210. Its `time_zone` is read-only.
- [ ] Failing end-to-end tests: 3.5 hours off without a zone, right with one, also when set after it connected; "By date" returns exactly the rows asked for; unknown zone is "not sent" and leaves the clock alone
- [ ] Implement, tests pass

### Task 4: Seed, texts, docs

**Files:** `ConnectorDevSeedOptions.cs` (`LocalTime`: `Count`, `FirstSerial`, `TimeZone`), `ConnectorDevSeeder.cs`, Connector `appsettings.Development.json`, `CosemUiTexts.cs`, `dev-seed.sql`, `src/Modules/Connector/CLAUDE.md`, `docker-compose/CLAUDE.md`, `idis-opportunities.md`. Test: `ConnectorDevSeederTests`, `DevelopmentSettingsTests`.

- [ ] Failing tests: the ten meters get "FID2 local time" once, a later change stays; the seed's range equals the demanding meters'
- [ ] Implement, tests pass

### Task 5: Verify

- [ ] Whole solution builds without warnings, all six test parts pass
- [ ] Docker walk on `SRG0010710000011`: set to HES time, read the clock back, "By date"
