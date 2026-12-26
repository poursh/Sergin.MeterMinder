# Fresh development data Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** One command rebuilds the local database with 1000 simulated meters and 20 DCUs, spread over the scopes, with fixed faults.

**Architecture:** `dev-seed.sql` writes the devices and the Connector's copy of them. The Connector's DevSeed opens the profiles, and the simulator plays the online part of the same ranges. `reset-dev-data.ps1` recreates the database and runs the pieces in order. Tests keep the settings and the translations in step.

**Tech Stack:** PostgreSQL 17 (`psql`), Docker Compose, Windows PowerShell 5.1, .NET 10, xUnit, Testcontainers.

**Spec:** `docs/superpowers/specs/2026-12-26-dev-test-data-design.md`

## Global Constraints

- Work in `.claude/worktrees/dev-test-data`, branch `feature/dev-test-data`. Push or open a pull request only when the user says so.
- No production code and no migration. The simulator's and the Connector's code defaults do not change, because tests use them.
- 200 direct meters, 4 FID2 DCUs, 16 Goldcard DCUs, 40 meters behind each. Offline: 20 direct meters, 1 FID2 DCU, 4 Goldcard DCUs.
- `dev-seed-users.sql` and the Keycloak realm do not change.
- A device id is `substr(encode(sha256(convert_to(name,'UTF8')),'hex'),1,32)::uuid`. The DevSeed derives the same.
- Every warning is an error. No `Co-Authored-By` trailer in commits.
- Live checks run in Docker Compose only, with `up --build`, `-p devdata` and `DOCKER_REGISTRY=devdata/`. Check `docker ps` first and ask before replacing a running stack. Stop with `down`, never `down -v`.
- The user's own database (main checkout) is not touched before Task 5, and then only after the user says yes.

**Paths:** `TA` = `tests/Sergin.MeterMinder.IntegrationTests.All` (needs Docker). `TC` = `tests/Sergin.MeterMinder.Connector.IntegrationTests` (no Docker). `SEED` = `docker-compose/.files/seed/dev-seed.sql`.

**Before Task 1:** `git submodule update --init --recursive`, then `dotnet build Sergin.MeterMinder.slnx`. Expect 0 errors.

## Review Focus

1. Persian text sent through a PowerShell pipe is damaged: the reset copies the files with `docker cp` and runs `psql -f`. (Task 4)
2. The new seed run on a database that still has `MTR-*` devices: it stops with an error and changes nothing. (Task 3)
3. A reset with a container missing: it stops before anything is deleted. (Task 4)
4. A Connector that never opens all profiles, such as one from an old image: the reset stops after its wait limit, names the Connector and suggests `up --build`. (Task 4)
5. A second seed run after someone deleted a device or unregistered a meter: that change stays. (Task 3)

---

### Task 1: Persian rows match the text catalog

**Files:**
- Create: `TA/Localization/SeededTranslationTests.cs`
- Modify: `SEED` (the `fa` rows)

**Interfaces:**
- Consumes: `TextCatalog.Entries`, each with `Definition.Key.Value` and `Definition.Default`.

- [x] **Step 1: Write the failing tests.** Class `SeededTranslationTests`, in `IntegrationTestCollection` like `MigrationPinTests`. Find `SEED` by walking up from `AppContext.BaseDirectory`, as `SeededFirmwareListTests` does. Read rows with this pattern, and turn `''` into `'`:

```csharp
[GeneratedRegex(@"^\s*\('fa','(?<key>[^']+)','(?<text>(?:[^']|'')*)','(?<source>(?:[^']|'')*)'\)", RegexOptions.Multiline)]
```

```csharp
[Fact] public void Persian_rows_cover_exactly_the_catalog()
    => Assert.Equal(catalogKeys.Order(StringComparer.Ordinal), rows.Select(r => r.Key).Order(StringComparer.Ordinal));
[Fact] public void Persian_rows_name_the_current_English_text()
    => Assert.Empty(rows.Where(r => defaults.TryGetValue(r.Key, out string? text) && text != r.Source).Select(r => r.Key));
[Fact] public void Persian_rows_use_the_placeholders_of_the_English_text()
    => Assert.Empty(rows.Where(r => !TextPlaceholders.In(r.Text).SetEquals(TextPlaceholders.In(r.Source))).Select(r => r.Key));
```

- [x] **Step 2: Run** `dotnet test TA --filter "FullyQualifiedName~SeededTranslationTests"`. Expected: the first test fails on `connector.device-model-profiles.keys`, `connector.device-model-profiles.keys-hint`, `connector.device-profiles.keys` and `connector.device-profiles.keys-hint`. Note what the other two report.
- [x] **Step 3: Fix `SEED`.** Delete those 4 rows. For each key the second test reports, set the source to the current English default and correct the Persian text when the meaning changed. For each key the third reports, correct the placeholders.
- [x] **Step 4: Run the filter again.** Expected: 3 passed.
- [x] **Step 5: Commit** `Match the seeded Persian texts to the text catalog`.

### Task 2: Connector and simulator settings

**Files:**
- Create: `TC/Simulator/DevelopmentSettingsTests.cs`
- Modify: `src/Hosts/Sergin.MeterMinder.Hosts.Connector/appsettings.Development.json`
- Modify: `tools/Sergin.MeterMinder.DeviceSimulator/appsettings.Development.json`
- Modify: `docker-compose/docker-compose.yml` (simulator and Connector services)

**Interfaces:**
- Produces: the ranges below, which Task 3 seeds.

- [x] **Step 1: Write the failing tests.** Bind `ConnectorDevSeedOptions` from the Connector's file, and `SimulatorOptions` from the simulator's `appsettings.json` plus `appsettings.Development.json`, all read from the source tree.

```csharp
[Fact] public void Connector_seeds_the_whole_fleet()
{
    Assert.Equal((200, 10_000_001u), (seed.Count, seed.FirstSerial));
    Assert.Equal((4, 1u, 40, 10_001_001u), (seed.Gateways.Count, seed.Gateways.FirstSerial, seed.Gateways.MetersPerGateway, seed.Gateways.FirstMeterSerial));
    Assert.Equal((16, 90_000_005u, 40, 175_800_006_421L), (seed.Goldcard.Count, seed.Goldcard.FirstNumber, seed.Goldcard.MetersPerGateway, seed.Goldcard.FirstMeterNumber));
    Assert.Equal(["E350", "HXE-DCU-50", "HXE110", "ITF-1P-100", "ITF-1P-150", "ITF-DCU-50", "OMNIPOWER 1P"], seed.ModelNames!.Order(StringComparer.Ordinal));
}
[Fact] public void Simulator_plays_the_same_ranges_without_the_offline_devices()
{
    Assert.Equal((seed.Count - 20, seed.FirstSerial), (simulator.Meters.Count, simulator.Meters.FirstSerial));
    Assert.Equal((seed.Gateways.Count - 1, seed.Gateways.FirstSerial, seed.Gateways.MetersPerGateway, seed.Gateways.FirstMeterSerial),
        (simulator.Gateways.Count, simulator.Gateways.FirstSerial, simulator.Gateways.MetersPerGateway, simulator.Gateways.FirstMeterSerial));
    Assert.Equal((seed.Goldcard.Count - 4, seed.Goldcard.FirstNumber, seed.Goldcard.MetersPerGateway, seed.Goldcard.FirstMeterNumber, seed.Goldcard.Password),
        (simulator.GoldcardGateways.Count, simulator.GoldcardGateways.FirstNumber, simulator.GoldcardGateways.MetersPerGateway, simulator.GoldcardGateways.FirstMeterNumber, simulator.GoldcardGateways.Password));
}
[Fact] public void Simulator_plays_the_planned_faults()
{
    Assert.Equal((10d, 10d), (Math.Round(simulator.Meters.Count * simulator.MismatchShare), Math.Round(simulator.Meters.Count * simulator.ObjectListMismatchShare)));
    Assert.Equal((2, 2), (simulator.Gateways.SilentMeters, simulator.GoldcardGateways.SilentMeters));
}
[Fact] public void Compose_does_not_override_the_fleet()   // text of docker-compose.yml
    => Assert.DoesNotMatch("Simulator__(Meters|Gateways|GoldcardGateways|MismatchShare|ObjectListMismatchShare)", compose);
```

- [x] **Step 2: Run** `dotnet test TC --filter "FullyQualifiedName~DevelopmentSettingsTests"`. Expected: 4 failed.
- [x] **Step 3: Set the values** the tests name. Write every range value out in both files, also where it equals a code default. Both shares are `0.056`. Remove `Simulator__Gateways__Count` and `Simulator__GoldcardGateways__Count` from Compose, and correct the fleet comments there.
- [x] **Step 4: Run** `dotnet test TC`. Expected: all pass.
- [x] **Step 5: Commit** `Set the development fleet to 1000 meters and 20 DCUs`.

### Task 3: The device seed

**Files:**
- Modify: `SEED` (header, catalog, devices, firmware, Connector copy, final counts)

**Interfaces:**
- Consumes: the ranges and model names of Task 2.
- Produces: a script that takes no variables and exits with an error on an old database.

- [x] **Step 1: Start a clean stack** in the worktree. After `docker ps`:

```bash
DOCKER_REGISTRY=devdata/ docker compose -p devdata -f docker-compose/docker-compose.yml up -d --build sergin.database sergin.identity sergin.dashboard sergin.meter-minder.hosts-all
```

Wait until `http://localhost:5002` answers.

- [x] **Step 2: Rewrite the device part of `SEED`.** Keep the scope tree, the languages, the `fa` rows, the row set between the `firmware-objects` markers, and the audit user id. Remove `device_count`, the `MTR-*` block and the block that relinks old profiles.
  - **Guard**, first statement: raise an exception when a `dm.device` named `MTR-%` exists. Text: `This database holds the old development data. Run docker-compose/reset-dev-data.ps1.`
  - **Catalog:** ids from `manufacturer:<name>` and `device-model:<name>`, hashed as device ids are.

    | Manufacturer, address | Models |
    |---|---|
    | Iran Transfo, `Tehran, Iran` | `ITF-1P-100`, `ITF-1P-150` meter; `ITF-DCU-50` gateway |
    | Hexing, `Hangzhou, China` | `HXE110` meter; `HXE-DCU-50` gateway |
    | Landis+Gyr, `Zug, Switzerland` | `E350` meter |
    | Kamstrup, `Skanderborg, Denmark` | `OMNIPOWER 1P` meter |
    | Goldcard, `Zhejiang, China` | `GC-1P-100` meter; `GC-DCU-100` gateway |

  - **Devices**, from one temporary table (name, model, scope, gateway name, day offset). Insert DCUs before meters.

    | Group | Model | Scope |
    |---|---|---|
    | Direct meter n = 1..200 | FID2 meter model `(n-1) % 5` | scope `(n-1) % 16`, by `nlevel(path), name` |
    | Goldcard DCU g = 1..16 | `GC-DCU-100` | area `(g-1) % 12` |
    | FID2 DCU g = 1..4 | `ITF-DCU-50` when g is odd, else `HXE-DCU-50` | area `(g+15) % 12` |
    | Meter m behind an FID2 DCU, m = 1..160 | FID2 meter model `(m-1) % 5` | its DCU's |
    | Meter behind a Goldcard DCU | `GC-1P-100` | its DCU's |

    FID2 meter models in order: `E350`, `HXE110`, `ITF-1P-100`, `ITF-1P-150`, `OMNIPOWER 1P`. Areas in order: Tabriz, Shiraz, Mashhad, Kermanshah, Urmia, Bushehr, Birjand, Hamadan, Ardabil, Bandar Abbas, Zahedan, Ahvaz. Created `(row number * 7) % 90` days ago.
  - **Rerun:** skip a name a live device has, and `ON CONFLICT (id) DO NOTHING`. Set the gateway on insert only.
  - **Firmware:** as today, `1.0.0` and `1.1.0` on every model, and `1.0.0` expected on `SRG00107%` and `SRG20007%`.
  - **Connector copy:** as today, but all live seeded manufacturers, models and devices.
  - **Final counts:** devices by group, by scope and by model.

- [x] **Step 3: Run it** (`docker cp` the file to `/tmp/dev-seed.sql`, then `docker exec Sergin.Database psql -U postgres -d Sergin_DB -v ON_ERROR_STOP=1 -f /tmp/dev-seed.sql`). Expected: 1020 live devices; 800 meters with a gateway; 20 of kind gateway; 0 meters whose scope differs from their DCU's; 72 meters on each of the 5 FID2 meter models; 640 on `GC-1P-100`; 16 scopes with devices; 1020 rows in `cn.device`; 5 object lists with 28 rows each.
- [x] **Step 4: Check the rerun (Review Focus 5).** Soft-delete `SRG0010710000200` and set `gateway_id` to null on `SRG0010710001001`. Run the script again. Expected: 1019 live devices, 799 with a gateway, no error.
- [x] **Step 5: Check the guard (Review Focus 2).** Insert a device `MTR-00001` and run again. Expected: exit code 3, the guard's text, no count changed.
- [x] **Step 6: Run** `dotnet test TC --filter "FullyQualifiedName~SeededFirmwareListTests"`. Expected: pass.
- [x] **Step 7: Commit** `Seed 1000 simulated meters and 20 DCUs`. Leave the stack running; Task 4 resets it.

### Task 4: The reset script and the documents

**Files:**
- Create: `docker-compose/reset-dev-data.ps1`
- Modify: `docker-compose/CLAUDE.md`, `README.md`, `src/Hosts/CLAUDE.md`, `src/Hosts/Sergin.MeterMinder.Hosts.Connector/README.md`, `src/Modules/Connector/CLAUDE.md`, `.claude/CLAUDE.md` (the simulator's fleet size)

**Interfaces:**
- Produces: `reset-dev-data.ps1 [-Force] [-TimeoutSeconds <int>]`, default 300 for each wait. Exit code 0 only when every step passed.

- [x] **Step 1: Write the script** for Windows PowerShell 5.1. Check `$LASTEXITCODE` after every `docker` call. Containers: `Sergin.Database`, `Sergin.MeterMinder.Hosts-All`, `Sergin.Connector`, `Sergin.DeviceSimulator`. `psql` runs inside `Sergin.Database` over its local socket, so the script holds no password.
  1. All four containers exist and the database runs, else stop. Print the Compose project (label `com.docker.compose.project`) and what is lost. Without `-Force`, go on only when the user types `reset`.
  2. Stop simulator, Connector and app. `DROP DATABASE IF EXISTS "Sergin_DB" WITH (FORCE)`, then create it.
  3. Start the app. Wait until `curl.exe` gets HTTP 200 or 302 from `http://localhost:5002/`, which it serves only after its migrations.
  4. `docker cp` both seed files into the container and run them with `psql -v ON_ERROR_STOP=1 -f`, devices first.
  5. Start the Connector. Wait for 1020 live rows in `cn.device_profile` and 800 with a `gateway_physical_address`. Print the seconds this took. Run `dev-seed.sql` again.
  6. Every live device has a profile and every live profile a device, and 364 profiles expect a firmware. Else stop.
  7. Start the simulator. Print the counts per group and per scope.
- [x] **Step 2: Start the rest of the `devdata` stack** (`up -d --build`, as in Task 3 without service names), then run `powershell -NoProfile -ExecutionPolicy Bypass -File docker-compose/reset-dev-data.ps1 -Force`. Expected: exit code 0 and the counts of Task 3 Step 3.
- [x] **Step 3: Check Persian text (Review Focus 1).** `SELECT text FROM st.translation t JOIN st.language l ON l.id = t.language_id WHERE l.culture = 'fa' AND t.key = 'common.navigation.home'` gives `خانه`.
- [x] **Step 4: Check the failures (Review Focus 3 and 4).** Remove the `Sergin.DeviceSimulator` container and run the script: it stops, and the device count is unchanged. Bring the container back. Run with `-TimeoutSeconds 1`: it stops with a non-zero code and names what it waited for. Then run the full reset again, so the stack is complete.
- [x] **Step 5: Update the documents.** `docker-compose/CLAUDE.md` gets the data tables of the spec, the fault list by name, the reset command, and `up --build` first after a settings change. Remove `device_count`, `MTR-` and the old counts everywhere. `git grep -nE "device_count|MTR-<n>|100 (simulated|direct|Ready)"` finds nothing outside `docs/superpowers/`.
- [x] **Step 6: Commit** `Add a script that resets the development data`.

### Task 5: Live check and the user's database

**Files:** none, except fixes the check calls for.

- [x] **Step 1: Check the connections** 10 minutes after the reset, in `cn.device_presence` and `cn.device_profile`: 180 direct meters and 15 DCUs connected (3 FID2, 12 Goldcard); no presence for `SRG0010710000181` to `...0200`, `SRG2000700000004` and `GCED90000017` to `GCED90000020`. Record how many of the 570 healthy meters behind DCUs have `last_read_at_utc`, and again when all have it.
- [x] **Step 2: Check the UI** with a headless browser on `http://localhost:5002`:
  - `admin.root` sees 1020 devices. `SRG0010710000001` shows a firmware mismatch, `SRG0010710000171` a differing object list, `SRG0010710000100` neither.
  - A read of the silent meter `175800006421` times out. A read of `175800006423` works.
  - `north.manager` sees only North Region devices, and `tabriz.operator` only those in Tabriz.
  - The device list in Persian shows no raw text key.
- [x] **Step 3: Run all tests:** the build, TC, TA, `tests/Sergin.Administration.UserAccess.UnitTests` and `src/Libraries/Dlms/Sergin.Dlms.Tests`. Expected: 0 failures.
- [x] **Step 4: Stop the check stack** with `docker compose -p devdata -f docker-compose/docker-compose.yml down`. Report the results, the Connector's start time and the first-read time to the user.
- [ ] **Step 5: Ask the user** before the reset of their own database. It deletes everything in it. It needs this branch's code in the main checkout, so it follows the merge: `docker compose -f docker-compose/docker-compose.yml up -d --build`, then `docker-compose/reset-dev-data.ps1`.
