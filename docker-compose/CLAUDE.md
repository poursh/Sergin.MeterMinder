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

## Dev seed data

Development only. Never run against a real environment. Run after the app has migrated the database.

```bash
docker exec -i -e PGPASSWORD=<pwd> Sergin.Database psql -U postgres -d Sergin_DB -v ON_ERROR_STOP=1 -v device_count=1000 < docker-compose/.files/seed/dev-seed.sql
docker exec -i -e PGPASSWORD=<pwd> Sergin.Database psql -U postgres -d Sergin_DB -v ON_ERROR_STOP=1 < docker-compose/.files/seed/dev-seed-users.sql
```

Both scripts are idempotent. Run `dev-seed.sql` first.

`dev-seed.sql` adds:

- A scope tree: 4 regions, 12 areas.
- 6 manufacturers, 14 models, `device_count` devices `MTR-<n>` (default 1000).
- The simulator's 100 meters `SRG0010710000001`..`100` on the Iran Transfo models, with the ids the Connector's dev seed uses.
- The simulator's gateway (DCU) `SRG2000700000001` on the model `ITF-DCU-50` (kind gateway), and its 5 meters `SRG0010710001001`..`1005` on `ITF-1P-100`, registered under it, all in Tabriz. A rerun keeps what you changed: a meter you unregistered or moved, a device or model you deleted. The Connector's dev seed sets the meters' addresses, and keeps one you set. It also registers a meter under its DCU again when you unregistered it before the Connector had opened its profile; one you unregister later stays so.
- The simulator's Goldcard DCU `GCED90000005` on the model `GC-DCU-100` (kind gateway) of the manufacturer Goldcard, and its 3 meters `175800006421`..`423` on `GC-1P-100`, registered under it, all in Tabriz. A rerun keeps what you changed, as above. The Connector's dev seed sets the DCU's standard, connection profile and password on its model, and the meters' addresses. They expect no firmware.
- Firmware versions `1.0.0` and `1.1.0` on every model, and `1.0.0` as the expected firmware of the simulator's FID2 devices, the DCU included (a device that already expects one keeps it). The simulator's meters answer `1.0.0` by default, so they match; start it with `Simulator__MismatchShare=0.5` (and `Simulator__MismatchVersion`, default `0.9.0`) to show a mismatch, or `Simulator__FirmwareVersion=` (empty) to leave the firmware object out.
- A `Manual` object list for firmware `1.0.0` of every model that has a simulated FID2 meter, so not the DCU or Goldcard models (inside the Connector-copy block, only when `cn.firmware_object_list` exists, and only for a firmware with no list yet, so a list you edited is kept and a rerun adds nothing). Its 28 rows are the object list the simulator's meters give; the rows between `-- firmware-objects:begin` and `-- firmware-objects:end` are checked against the simulator by `SeededFirmwareListTests`, so paste the rows its failure prints when the simulator's objects change. The meters then show `Matches`; start the simulator with `Simulator__ObjectListMismatchShare=0.1` and the last tenth (by serial, so they do not overlap `MismatchShare`) leave out `1/0-0:96.1.5.255` and list `1/0-0:96.1.4.255` in version 1, which shows `Differs`. The Connector reads each meter's list after its firmware, so give it a minute after the simulator starts.
- The Connector's copy rows, if the `cn` schema exists (models with their kind, devices, firmware versions, and the expected firmware of existing profiles). SQL cannot write protected keys, so start the Connector after this script (in Compose, where it already runs: `docker restart Sergin.Connector`), or run Sync, which is enough for the 100 direct meters. Both DCUs need the restart: Sync opens their models as Generic, with no keys or password. Then run the script again once to copy the expected firmware to the profiles the Connector opened.
- Languages: `fa` published (every key of `catalog-keys.txt`), `de` as a draft. A text declared later needs a new `fa` row in the script.

Before the first run of the script, and until the Connector was restarted after it, the Connector refuses the simulated DCU (`unknown-title`) and the Goldcard DCU (`unknown-dcu`). Both dial again. Simulator options for a DCU, as `Simulator__Gateways__<Name>`: `Count`, `MetersPerGateway`, `ResponseDelayMilliseconds`, `SilentMeters`, `PushMetersFirst`, `PushMetersDuringReads` (see the Connector host's README). For a Goldcard DCU: `Simulator__GoldcardGateways__<Name>`, same README.

`dev-seed-users.sql` adds:

- Users matching the Keycloak realm, password = username: `admin.root`, `north.manager`, `tabriz.operator`, `south.viewer`, `multi.auditor`, `expired.user`, `inactive.user`. Each sees a different part of the tree.
- 40 local demo users `demo.user.001`..`040` and demo roles and assignments.
- `permission.cn.firmware-object-lists.update` for every role that holds `permission.cn.devices.cosem-write`.
- Extra grants and one "Planned maintenance on Friday" banner message for North Region.

The realm's original `dev`/`dev` user still exists.

## Reset the dev database

Postgres data is a bind mount, so `down -v` keeps it.

```bash
docker compose -f docker-compose/docker-compose.yml down
# then delete docker-compose/.containers/database
```

For a `dotnet run` database:

```bash
psql -U postgres -c 'DROP DATABASE "Sergin_DB";' -c 'CREATE DATABASE "Sergin_DB";'
```

Reset when start fails with Postgres `42P07` ("relation ... already exists"). That happens on a database older than the 2026-11-06 migration reset.

An older database without the password columns needs no reset: `Hosts.All` applies the `cn` migration `AddDevicePassword` when it starts. Until then the Connector waits at start (`SchemaWaitSeconds`, 120 in Development), then stops with a message that says the `cn` schema is missing or out of date. Compose restarts it until the migration is there.

## TickerQ licence

Put the file in `docker-compose/.files/tickerq/` (gitignored) and its name in `SERGIN_TICKERQ_LICENSE_FILE` in `docker-compose/.env`. Blank keeps the stand-in engine.
