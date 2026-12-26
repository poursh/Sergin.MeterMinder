# Fresh development data for testing: design

Date: 2026-12-26. Status: approved 2026-12-26, with the current test users.
Touches: `docker-compose/` (seed scripts, Compose file, a new reset script), the development settings of `Hosts.Connector` and
the device simulator, and tests. No production code and no migration.

## Intent

The user needs a fresh environment for testing the system. Today the seed has 1000 `MTR-*` devices that never connect, while
the simulator plays 108 meters and 2 DCUs in few scopes. The new data has 1000 meters and 20 DCUs, all known to the Connector,
spread over the scopes, with a fixed set of faults.

## Goals

- One command gives the same data every time: same names, scopes, models and faults.
- Exactly 1000 meters: 200 connect directly, 800 are behind 20 DCUs.
- The old devices, manufacturers and models are gone.
- Every scope below Root has devices, so each test user sees a different part.
- Offline, silent and mismatching devices can be found by name.
- Persian covers every text key, with no dead keys.

## Non-goals

- Seeded reading history. Readings come from the simulator once it runs.
- A complete German translation. It stays a draft, so the fallback to English can be tested.
- New simulator features, load tests, or changes to the scope tree and the test users.

## Anti-goals

- A reset that runs against anything but the local Compose database.
- Seed, Connector and simulator settings that disagree without a failing test.

## Approaches

- **A. Reset the whole database, then seed. (Chosen by the user.)** A real clean start with nothing to maintain. It deletes
  everything added by hand, users, roles and translations included.
- **B. A script that wipes devices, manufacturers and Connector data.** Keeps work done by hand, but must follow every new
  table, and leftovers can affect tests.

## The data

### Devices

| Group | Names | Seeded | Dial in | Offline |
|---|---|---|---|---|
| Direct meters | `SRG0010710000001` to `...0200` | 200 | 180 | 20 (`...0181` to `...0200`) |
| Goldcard DCUs | `GCED90000005` to `GCED90000020` | 16 | 12 | 4 (`GCED90000017` to `GCED90000020`) |
| Meters behind them, 40 each | `175800006421` to `175800007060` | 640 | through the DCU | 160 (`175800006901` to `...7060`) |
| FID2 DCUs | `SRG2000700000001` to `...0004` | 4 | 3 | 1 (`...0004`) |
| Meters behind them, 40 each | `SRG0010710001001` to `...1160` | 160 | through the DCU | 40 (`...1121` to `...1160`) |

The user asked for 20 offline direct meters, 5 offline DCUs, and mostly Goldcard DCUs. The exact splits (16 and 4, and 4 and 1
of the offline ones) are my call.

### Faults

| Fault | Devices | How |
|---|---|---|
| Wrong firmware (`0.9.0`, expected `1.0.0`) | 10: direct meters 1 to 10 | `MismatchShare` 0.056 |
| Different object list | 10: direct meters 171 to 180 | `ObjectListMismatchShare` 0.056 |
| Offline direct meter | 20: direct meters 181 to 200 | the simulator's `Meters:Count` is 180 |
| Offline DCU | 5, with 200 meters behind them | the simulator plays 12 Goldcard and 3 FID2 DCUs |
| Silent meter behind an online DCU | 30: the first 2 of each of the 15 DCUs | `SilentMeters` 2, for both DCU types |

This leaves 160 healthy direct meters and 570 healthy meters behind DCUs. The shares apply to the 180 meters the simulator
plays, and each rounds to 10.

### Scopes

The tree stays: 4 regions with 3 areas each.

- Direct meters go round-robin over all 16 regions and areas, 12 or 13 each.
- A DCU and all its meters share one area. DCUs 1 to 20 (16 Goldcard, then 4 FID2) go round-robin over the areas in this order:
  Tabriz, Shiraz, Mashhad, Kermanshah, Urmia, Bushehr, Birjand, Hamadan, Ardabil, Bandar Abbas, Zahedan, Ahvaz.
- So each area has at least one online DCU. Tabriz, Shiraz, Mashhad, Kermanshah and Hamadan each have one online and one offline.

### Catalog (my call)

| Manufacturer | Meter models | DCU models |
|---|---|---|
| Iran Transfo | `ITF-1P-100`, `ITF-1P-150` | `ITF-DCU-50` |
| Hexing | `HXE110` | `HXE-DCU-50` |
| Landis+Gyr | `E350` | |
| Kamstrup | `OMNIPOWER 1P` | |
| Goldcard | `GC-1P-100` | `GC-DCU-100` |

- FID2 devices are spread evenly over the FID2 models. All are single-phase because the simulator plays only that type.
- All 640 meters behind Goldcard DCUs use `GC-1P-100`, because the Connector's DevSeed takes one Goldcard meter model. As today,
  Goldcard devices expect no firmware and get no object list, so firmware checks cover the 360 FID2 meters and 4 FID2 DCUs.
- Every FID2 name keeps the test flag `SRG`, whatever the manufacturer. The simulator has one flag for all its meters.
- Each model has firmware `1.0.0` and `1.1.0`. FID2 devices expect `1.0.0`. FID2 meter models get the `1.0.0` object list.
- Creation dates are spread over 90 days by a fixed rule, not at random.

### Translations

- Remove the 4 dead `fa` rows (`connector.device-model-profiles.keys`, `connector.device-profiles.keys`, and the `-hint` of each).
- Correct every `fa` row whose English source text no longer equals the default in code.
- Add a row for any key this work adds. None is expected.

## How it works

**Seed SQL.** `dev-seed.sql` loses the `MTR-*` block and the `device_count` variable. Its separate simulator blocks become one
set of device rules. The Connector copy covers all seeded manufacturers. Device ids stay derived from the name, because the
Connector's DevSeed derives the same ids. A second run adds nothing.

**Settings.** The Connector's `appsettings.Development.json` lists the full ranges and the FID2 model names. The simulator's
lists the smaller online counts and the faults. The Compose file stops overriding the DCU counts, so each value has one place.

**Reset script.** `docker-compose/reset-dev-data.ps1`:

1. Checks that the Compose stack runs, says what will be deleted, and asks for confirmation (`-Force` skips the question).
2. Stops the app, Connector and simulator. Drops and creates `Sergin_DB` inside the `Sergin.Database` container.
3. Starts the app and waits for its migrations.
4. Runs `dev-seed.sql` and `dev-seed-users.sql`.
5. Starts the Connector and waits until all 1020 device profiles exist. Runs `dev-seed.sql` again, which sets their expected firmware.
6. Starts the simulator and prints the counts per group and scope. Any failed step stops the script with a message.

Keycloak is untouched: its logins stay and link to the new users by name. The simulator's frame counters may stay, because new
profiles have no stored counter.

## Checks

- A test compares the development settings of the Connector and the simulator: same first serials and meters per DCU, and
  online counts that are 20 (direct), 4 (Goldcard) and 1 (FID2 DCUs) lower.
- A test compares the `fa` keys in the seed with `catalog-keys.txt`, both ways.
- `SeededFirmwareListTests` and the existing Connector and simulator tests still pass.
- The seed runs twice against a migrated database; the second run changes no count.
- A live check in Docker Compose, from the worktree under its own project name: counts per group and scope, 180 direct meters
  and 15 DCUs connected, each fault visible in the UI, and different device lists for `north.manager` and `tabriz.operator`.

## Risks

- DevSeed opens 1020 profiles one by one. The live check measures the start time. If it is too slow, I report it before
  changing the seeder, which is outside this design.
- Most DCU traffic now uses the Goldcard protocol, which has only been tested against the simulator, never a real DCU.
- Each DCU reads one meter at a time, so the first read of all online meters takes a while after a reset.

## Left to the builder

SQL structure, script messages, wait limits, and the exact even spread over models. Update `docker-compose/CLAUDE.md`, both
READMEs, the Connector's `CLAUDE.md` and the comments in the Compose file.

## Order

The user's local database is reset last, after the live check passes and the user has seen the result.
