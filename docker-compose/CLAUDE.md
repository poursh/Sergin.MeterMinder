# Docker Compose and dev data

```bash
docker compose -f docker-compose/docker-compose.yml up --build
```

Runs the UI in `Keycloak` mode, Postgres 17, Keycloak, the Aspire dashboard, the Connector and the simulator.

Every port is published on `127.0.0.1` only, so nothing here is reachable from another machine. Inside a container a service still listens on every interface: a published port does not reach a container's loopback.

## Keycloak: three settings that must agree

The browser reaches Keycloak at `http://localhost:8080`. The app container reaches it at `http://sergin.identity:8080`.

1. `Authority` is the public URL. `KC_HOSTNAME` pins the token issuer to it.
2. `MetadataAddress` is the internal URL.
3. `KC_HOSTNAME_BACKCHANNEL_DYNAMIC: "true"` on `sergin.identity`. Without it, Keycloak tells the app to fetch signing keys from `localhost:8080`, which inside the container is the app itself. The error (`IDX20803` around `IDX20807`) names the address that worked, not the one that failed.

Login over plain HTTP works only on `localhost`: browsers exempt it from the `Secure` cookie rule. Another hostname needs real HTTPS on both the app and Keycloak. `curl` gets no exemption and fails with "Restart login cookie not found".

## Test data

Development only. One command deletes the whole database `Sergin_DB` and fills a new one. It asks first; `-Force` skips the question.

```powershell
docker compose -f docker-compose/docker-compose.yml up -d --build   # first, after any change of the code, the settings or the seed
docker-compose/reset-dev-data.ps1
```

Everything added by hand is lost, users, roles and translations included. Keycloak keeps its logins, which link to the new users by name. The simulator's frame counters may stay: new profiles have no stored counter. The script starts the hosts in the order they need (the app migrates, SQL seeds, the Connector opens the profiles, SQL adds their expected firmware, the simulator dials in) and stops with a message when a step fails. It takes about a minute.

### Devices: 1000 meters and 20 DCUs

| Group | Names | Offline on purpose |
|---|---|---|
| 200 direct meters | `SRG0010710000001` to `0200` | 20: `SRG0010710000181` to `0200` |
| 16 Goldcard DCUs | `GCED90000005` to `0020` | 4: `GCED90000017` to `0020` |
| 640 meters behind them, 40 each | `175800006421` to `7060` | the 160 of those DCUs: `175800006901` to `7060` |
| 4 FID2 DCUs | `SRG2000700000001` to `0004` | 1: `SRG2000700000004` |
| 160 meters behind them, 40 each | `SRG0010710001001` to `1160` | the 40 of that DCU: `SRG0010710001121` to `1160` |

| Other fault | Devices |
|---|---|
| Reports firmware `0.9.0`, expected `1.0.0`. The UI says "Unknown version", since `0.9.0` is no version of the model | direct meters `SRG0010710000001` to `0010` |
| Has no "Last rows", leaves cells out of its load profile, waits for its button after Reconnect, and takes local time only (connection profile "FID2 local time") | direct meters `SRG0010710000011` to `0020` |
| Its object list differs from the firmware's | direct meters `SRG0010710000171` to `0180` |
| Never answers, its DCU is online | the first 2 meters of each online DCU, such as `175800006421` and `SRG0010710001001` |

- **Scopes**: 4 regions with 3 areas each. The direct meters are spread over all 16. A DCU and its meters share one area, and each area has an online DCU. Tabriz, Shiraz, Mashhad, Kermanshah and Hamadan have an offline one too.
- **Catalog**: Iran Transfo (`ITF-1P-100`, `ITF-1P-150`, `ITF-DCU-50`), Hexing (`HXE110`, `HXE-DCU-50`), Landis+Gyr (`E350`), Kamstrup (`OMNIPOWER 1P`) and Goldcard (`GC-1P-100`, `GC-DCU-100`). Every FID2 name starts with the test flag `SRG`, whatever the manufacturer.
- **Firmware**: `1.0.0` and `1.1.0` on every model. The FID2 devices expect `1.0.0`; the Goldcard ones expect none.
- **Object lists**: a `Manual` list for firmware `1.0.0` of every FID2 meter model. Its rows, between `-- firmware-objects:begin` and `-- firmware-objects:end`, are checked against the simulator by `SeededFirmwareListTests`: paste the rows its failure prints.
- **Languages**: `fa` published, `de` a draft with 4 texts. `SeededTranslationTests` fails when an `fa` row is missing, dead or made from an older English text.

The ranges are in three places: `dev-seed.sql`, `Sergin:Connector:DevSeed` and `Simulator`, the last two in `appsettings.Development.json`. `DevelopmentSettingsTests` compares the two settings files, and the reset script stops when the devices and the profiles differ. Compose must not set the fleet's size.

### Running the seed by hand

Copy a script into the container: a PowerShell pipe damages the Persian texts.

```bash
docker cp docker-compose/.files/seed/dev-seed.sql Sergin.Database:/tmp/dev-seed.sql
docker exec Sergin.Database psql -U postgres -d Sergin_DB -v ON_ERROR_STOP=1 -f /tmp/dev-seed.sql
```

Run `dev-seed.sql` first, then `dev-seed-users.sql`. A rerun adds what is missing and keeps what you changed: a deleted device stays deleted, an unregistered meter stays so. One exception: an FID2 device whose expected firmware you cleared gets `1.0.0` again. `dev-seed.sql` refuses a database with the older `MTR-<n>` devices. It also writes Device Communication's copy rows. SQL cannot write protected keys, so start the Connector after it, then run it once more for the expected firmware of the profiles.

### Users

`dev-seed-users.sql` adds:

- Users matching the Keycloak realm, password = username: `admin.root`, `north.manager`, `tabriz.operator`, `south.viewer`, `multi.auditor`, `expired.user`, `inactive.user`. Each sees a different part of the tree.
- 40 local demo users `demo.user.001`..`040` and demo roles and assignments.
- `permission.dc.firmware-object-lists.update` for every role that holds `permission.dc.devices.cosem-write`.
- Extra grants and one "Planned maintenance on Friday" banner message for North Region.

The realm's original `dev`/`dev` user still exists.

## Reset the dev database

For the Compose stack, run `reset-dev-data.ps1` (see "Test data"). Postgres data is a bind mount, so `down -v` keeps it.

For a `dotnet run` database:

```bash
psql -U postgres -c 'DROP DATABASE "Sergin_DB";' -c 'CREATE DATABASE "Sergin_DB";'
```

Reset when start fails with Postgres `42P07` ("relation ... already exists"). That happens on a database older than the 2026-11-06 migration reset.

An older database without the password columns needs no reset: `Hosts.All` applies the `dc` migration `AddDevicePassword` when it starts. Until then the Connector waits at start (`SchemaWaitSeconds`, 120 in Development), then stops with a message that says the `dc` schema is missing or out of date. Compose restarts it until the migration is there.

## TickerQ licence

Put the file in `docker-compose/.files/tickerq/` (gitignored) and its name in `SERGIN_TICKERQ_LICENSE_FILE` in `docker-compose/.env`. Blank keeps the stand-in engine.
