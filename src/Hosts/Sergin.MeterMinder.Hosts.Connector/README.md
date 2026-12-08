# Sergin.MeterMinder.Hosts.Connector

The Connector is the listener that FAHAM FID2 meters dial into. For each meter that connects it:

1. waits for the connectivity push, verified as described under Known limitations, (a Data-Notification carrying the logical device name and the IP address) and takes the logical device name as the meter's identity; an installation push sent before it on a meter's first run is logged and skipped;
2. logs in as the management client (wrapper, client SAP 1, HLS-GMAC, security suite 0, policy 3), first reading the meter's receive frame counter through the public client so its own counter starts above it;
3. reads the clock (`0-0:1.0.0.255`), device ID 1 (`0-0:96.1.0.255`) and active energy import (`1-0:1.8.0.255`), releases the association and logs the values;
4. keeps the TCP connection open and counts the meter as online (`connector.meters.online` gauge, meter `Sergin.MeterMinder.Connector`).

It has no database, references no Sergin module, and is not composed into `Hosts.All`. Design: `docs/superpowers/specs/2026-12-02-device-simulator-and-connector-design.md`.

## Configuration (`Sergin:Connector`)

| Key | Default | |
|---|---|---|
| `Port` | 4056 | Listener port. |
| `IdentificationTimeoutSeconds` | 10 | A connection with no connectivity push by then is closed. |
| `ReceiveTimeoutSeconds` | 30 | How long to wait for a meter's reply. An idle connection is never closed for inactivity. |
| `ClientSystemTitle` | `SRGHES01` | Eight ASCII characters. |
| `AuthenticationKey`, `EncryptionKey` | none | 32 hex characters each, shared by every meter in this version. |

`appsettings.Development.json` holds the FID2 interoperability test keys (Package 1 §17.2), so they apply only in Development. Anywhere else, supply real keys through the environment or a secret store (`Sergin__Connector__AuthenticationKey`, `Sergin__Connector__EncryptionKey`). A missing or malformed value stops start-up and names the key.

## Running it with the simulator

```bash
# Terminal 1: the Connector
dotnet run --project src/Hosts/Sergin.MeterMinder.Hosts.Connector

# Terminal 2: 100 simulated meters (tools/Sergin.MeterMinder.DeviceSimulator, section "Simulator")
dotnet run --project tools/Sergin.MeterMinder.DeviceSimulator
```

Both launch profiles set `DOTNET_ENVIRONMENT=Development`. The simulator keeps each meter's frame counters in `simulator-state.json` (gitignored). Delete that file to simulate brand-new meters: they send the installation push again and start their counters from 0.

In Docker Compose both run behind the `simulator` profile, beside the rest of the stack:

```bash
docker compose -f docker-compose/docker-compose.yml --profile simulator up --build
```

The Connector exposes port 4056 and sends telemetry to the Aspire dashboard at http://localhost:18888.

## Load check

Run both with `dotnet run` as above (simulator `Meters:Count=100`, `StartupSpreadSeconds=10`). It passes when:

- all 100 meters are identified and read within 60 seconds of the last one dialling in;
- the Connector logs no failure (`could not be read`);
- `Meters online: 100` still holds after 30 minutes (the `connector.meters.online` gauge, or the last `Meters online` log line).

### Last run

2026-12-02, `dotnet run` (Development), both processes on one Windows 11 machine, 100 single-phase meters, `StartupSpreadSeconds=10`. **Passed.**

- All 100 identified and read 21 seconds after the simulator started, which includes the 10-second dial-in spread and process start-up.
- 0 read failures; 0 lost connections and 0 redials in the simulator.
- `Meters online: 100` and 100 established connections on port 4056 after 30 minutes.
- Working set after 30 minutes: Connector 57 MB, simulator 52 MB.
- Every release logged `Release request is not completed by device.` (a warning from Sergin.Dlms, see Known limitations); the reads themselves succeeded.

## Known limitations

- Identification trusts a push only after verifying its AES-GCM tag (`PushAuthenticator`; Sergin.Dlms' Gurux-based deciphering does not check it), matching its system title against the logical device name, and refusing a push counter it has already seen for that meter. The counters are in memory, so the first push after a Connector restart is accepted on its tag alone.
- After each read, Sergin.Dlms logs `Release request is not completed by device.`: its HLS-GMAC `Release` does not accept the RLRE the Gurux-based simulator returns. The association is closed either way and the reads are unaffected; whether a real meter's RLRE passes is not yet known.
- One key set for every meter. Per-meter keys will be looked up by the system title in the push's general-glo-ciphering header.
- Alarm push, profile reads and every write are out of this version.
