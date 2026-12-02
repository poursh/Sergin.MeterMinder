# FID2 device simulator and the Connector — design

Date: 2026-12-02. Status: draft for approval.

## Intent

The platform has no real meters to develop against, and nothing in it talks to a meter yet. `Sergin.Dlms` holds the client-side protocol (wrapper framing, HLS-GMAC association, ciphering through Gurux) and a TCP listener (`SerginDlmsServer`) that a meter dials into, but no host runs the listener, `IDeviceIdentifierProvider` has no implementation, and DeviceManagement's `ReadDeviceProfile` handler does not reach a device.

This work adds two processes:

- **The device simulator** — a development and load-testing tool that plays up to 100 FAHAM FID2 meters at once, so the platform can be developed without real meters and its communication side can be load-tested.
- **The Connector** — a standalone service that runs the listener the meters dial into. It identifies each meter, logs in to it, and reads a few values. It is the first piece of the HES communication side and a real, shipped component, not a test tool.

The simulator is how we know the Connector works; the Connector is what gives the simulator something to talk to.

Reference documents (not in the repo): FAHAM FID2 Package 1 Interoperability Specification (MI2-SI2) Rev 2.0, Annex 13 Object List v1.355, Annex 12 Event List v1.364. Section numbers below refer to the main specification.

## Goals

1. Develop against meters without hardware: run the simulator and the Connector locally and see meters connect, identify and answer reads.
2. Load-test the communication path with 100 meters that dial in and stay connected.
3. Prove the full FID2 login and read path end to end: connectivity push, HLS-GMAC association on the management client, ciphered GET, frame counters.

## Non-goals (first version)

- Load profile and billing profile reads (selective access).
- Alarm push, event logs and the alarm register.
- Tariff programming, disconnect and limiter control, firmware upgrade, M-Bus sub-meters.
- SMS, and the Reading, Pre-established and CIP clients. The Public client is in, read-only and limited to two objects; see "Added after code review".
- Reconnect storms and fleets above 100 meters.
- Any link between the Connector and `Sergin.MeterMinder.Hosts.All`: no gRPC API, no DeviceManagement wiring, no UI. That is the next piece of work.

## Anti-goals

- A simulator that only works against our own client. It must follow FID2, so that the Connector's behaviour against it predicts its behaviour against a real meter.
- Keys in source. Even the FID2 interoperability test keys go in configuration, never in code.
- A Connector that only works with the simulator. Nothing in the Connector may know it is talking to a simulated meter.

## Approaches

| | Approach | Trade-off |
|---|---|---|
| **A (chosen)** | Simulator built on Gurux's server classes (`GXDLMSSecureServer`, `Gurux.DLMS` 9.0.2609, already a dependency). The simulator owns the socket and the FID2 behaviour; Gurux handles AARQ/AARE, HLS-GMAC, suite-0 ciphering, frame counters, GET encoding and Data-Notification building. | Fast to a working meter. Protocol behaviour is Gurux's, so a bug Gurux shares between its client and server sides could hide on both ends; `Sergin.Dlms` already ciphers through Gurux, so this risk exists today. |
| B | Hand-rolled meter side on `Sergin.Dlms.Cosem`. | Full control and an independent check of our library, but weeks of protocol work before the first GET answers. |
| — | Off-the-shelf simulator (e.g. Gurux's). | Dropped: it waits for the HES to dial in, has no FID2 dial-in or push sequence, and replays a recorded real meter, which we do not have. |

For who drives reads in the first version, the user chose **the Connector reads on its own when a meter connects** over **`Hosts.All` asks the Connector through a gRPC API**. The second is the next piece of work.

## How it works

### Connection sequence (one meter)

1. The simulated meter opens TCP to the Connector's listener port.
2. On a meter's **first run only**, it sends the installation push (Push setup – On Installation, `0-7:25.9.0.255`, §5.1).
3. It sends the connectivity push (Push setup – On Connectivity, `0-0:25.9.0.255`, §16.4.3): a Data-Notification carrying the COSEM logical device name (`0-0:42.0.0.255`, attribute 2) and the IP address (`0-0:25.1.0.255`).
4. The Connector's identifier provider reads that Data-Notification and takes the logical device name as the meter's identity.
5. The Connector opens a management association: AARQ from client SAP 1 with HLS-GMAC (mechanism 5) and its client system title; the meter answers AARE with its server system title and challenge; the Connector sends `reply_to_HLS_authentication` (ACTION on `0-0:40.0.0.255`); the meter answers.
6. The Connector reads, ciphered: clock `0-0:1.0.0.255`, device ID 1 `0-0:96.1.0.255`, and active energy import `1-0:1.8.0.255`.
7. The Connector releases the association, logs the values, and marks the meter online. The TCP connection stays open.

### Wire details

- Framing over TCP is the DLMS wrapper (`WrapperProtocol` in `Sergin.Dlms`), as FID2 uses for IP (TCP-UDP setup `0-0:25.0.0.255`).
- Security suite 0, security policy 3 (all messages authenticated and encrypted, §17), global unicast encryption key and authentication key, general-glo-ciphering.
- The logical device name is 16 ASCII characters: manufacturer (3) + device type (3) + function type (2) + last 8 digits of the serial (§4.2). Example: `FAR0010712345678`.
- The system title is 8 bytes as defined in §4.1 and must be consistent with the logical device name.
- Pushes go from the management logical device (wrapper source port 1) to the pre-established client (destination port 102), ciphered with the global unicast encryption key (§2.2, §17.5.3). The Connector can decipher the connectivity push before it knows who sent it only because every meter shares one key set in the first version. When keys become per-meter, the Connector looks them up by the system title in the general-glo-ciphering header, which is why the system title has to identify the meter.

## The simulator

**Project:** `tools/Sergin.MeterMinder.DeviceSimulator` (a .NET 10 console app using the generic host). It is a development tool and is not deployed. It references `Gurux.DLMS` directly and may reference `Sergin.Dlms.Cosem` for shared helpers; it never references the Connector.

**One process, many meters.** Each simulated meter is an object holding:

- its own `GXDLMSSecureServer` subclass instance with the FID2 object model for the first version;
- one TCP socket it dials out on, and a receive loop that hands each wrapper frame to the Gurux instance and writes the reply back;
- its state: clock (host time plus a per-meter offset), energy register value, invocation (frame) counters, and whether it has sent its installation push.

100 meters means 100 sockets and 100 async loops. No thread per meter.

**Object model (first version).** The same set for every meter type. A meter's type (1P, 3P-DC, CT, CT/PT) changes only its logical device name and device IDs for now. Type-specific objects arrive with the features that need them.

| Object | OBIS | Class |
|---|---|---|
| SAP assignment | `0-0:41.0.0.255` | 17 |
| Current association (management) | `0-0:40.0.0.255` | 15 |
| Security setup (management / pre-established) | `0-0:43.0.0.255` | 64 |
| Receive frame counter – unicast (remote) | `0-0:43.1.0.255` | 1 |
| COSEM logical device name | `0-0:42.0.0.255` | 1 |
| Device ID 1–6 | `0-0:96.1.0.255` … `0-0:96.1.5.255` | 1 |
| Device ID 7 (utility device ID) | `1-0:0.0.0.255` | 1 |
| Clock | `0-0:1.0.0.255` | 8 |
| Active energy import, total | `1-0:1.8.0.255` | 3 |
| TCP-UDP setup | `0-0:25.0.0.255` | 41 |
| IPv4 setup (GPRS) | `0-0:25.1.0.255` | 42 |
| Push setup – On Connectivity | `0-0:25.9.0.255` | 40 |
| Push setup – On Installation | `0-7:25.9.0.255` | 40 |

Attribute access follows Annex 13 for the management client. Anything not listed answers `object-undefined`, as a real meter would for an object it does not have.

**Simulated values.** The energy register grows by a per-meter load (watts, configurable, with a small random variation), computed from elapsed time when read, so a meter does no work between reads.

**Configuration** (`appsettings.json` + environment, section `Simulator`):

- `ConnectorHost`, `ConnectorPort`.
- `Meters`: either an explicit list (serial, type, load) or a generated range (`Count`, `FirstSerial`, `Manufacturer`, `Type`, `LoadWatts`).
- `Security`: the authentication key, global unicast encryption key and master key. Development uses the FID2 interoperability test values (§17.2) from `appsettings.Development.json` or user secrets; they are never in code.
- `StartupSpreadSeconds`: meters dial in spread across this window instead of all at the same instant.
- `StateFile`: where per-meter state is saved.

**State that survives a restart.** Frame counters must keep increasing across simulator restarts, or the Connector rejects the meter's messages as replays (§17.4.1). The simulator saves each meter's invocation counters and installation flag to the state file on shutdown and periodically, and loads them on start. Deleting the file is how to simulate brand-new meters (installation push again, counters from 0 — and the Connector must be reset too).

**Reconnects.** If the socket drops, the meter redials after a delay with jitter and sends the connectivity push again.

## The Connector

**Project:** `src/Hosts/Sergin.MeterMinder.Hosts.Connector` (a .NET 10 worker service). It calls `AddServiceDefaults` (logs, traces and metrics to the Aspire dashboard, health checks) and builds on `Sergin.Dlms.Server`'s existing hosting: `AddSergin(...).AddDlmsService<TDeviceConfigurationProvider>(b => b.AddServer<TDeviceIdentifierProvider>("meters", port))`.

It does not reference any Sergin module, has no database, and is not composed into `Hosts.All`.

**What it adds:**

- **`ConnectivityPushIdentifierProvider : IDeviceIdentifierProvider`.** Waits for the first wrapper frame on a new connection (bounded by a timeout), deciphers the Data-Notification with the configured keys, and returns the logical device name. A connection whose first frame is not a valid connectivity push is closed and logged. An installation push that comes before it is accepted and logged.
- **`ConfiguredDeviceConfigurationProvider : IDeviceConfigurationProvider`.** Returns the `DeviceConfiguration` for a meter: wrapper addresses (client SAP 1, server logical device 1), HLS-GMAC settings and keys. In the first version every meter shares one key set from configuration. Per-meter keys come when DeviceManagement holds them.
- **A first-contact reader.** When a meter is registered, it gets a `DeviceContext` from `IDeviceContextProvider`, opens the association, sends the three GETs, releases, and logs the values with the meter's identity. A failure is logged with the meter's identity and the step that failed, and the TCP connection is kept.
- **An online-meters view.** An in-memory set of identified meters, exposed as a metric (`connector.meters.online`) and a log line when it changes. No HTTP API in the first version.

**Seam needed in `Sergin.Dlms.Server`.** Today `SerginDlmsBackgroundService` registers a new connection with `IDeviceConnectionManager` and nothing else can react to it. The Connector needs a hook that runs after registration, for example an `IDeviceConnectedHandler` the background service resolves and calls. That change belongs in the `Sergin.Dlms` repository, through a PR there, before the Connector can use it.

**Idle connections.** Connections stay open with no traffic between reads. The Connector must not drop an identified meter's connection for inactivity; the listener's `ReceiveTimeout` applies to waiting for a reply, not to an idle connection.

**Configuration** (section `Sergin:Connector`): listener port (default 4056), identification timeout, the shared key set (from user secrets in development, environment in Compose), and the client system title.

## Running it

- `dotnet run --project src/Hosts/Sergin.MeterMinder.Hosts.Connector`, then `dotnet run --project tools/Sergin.MeterMinder.DeviceSimulator`.
- Docker Compose: both added as services under a `simulator` profile, so `docker compose --profile simulator up` starts them beside the existing stack, sending telemetry to the Aspire dashboard.

## How we know it works

- **Integration test** (new project `tests/Sergin.MeterMinder.Connector.IntegrationTests`, no Docker): start the Connector and the simulator in-process on loopback with 5 meters; assert all 5 are identified by their logical device name and all three values are read and decoded. Add a case where a meter's keys are wrong: the Connector logs the failure and stays up.
- **Load check** (manual, documented in the Connector's README): 100 meters, all identified and read within 60 seconds of the last one dialling in, zero rejected frames, all 100 connections still open after 30 minutes.
- **Restart check:** restart the simulator; every meter reconnects and is read again with no frame-counter rejections.

## Added after code review (2026-12-02)

Reading `Sergin.Dlms` while writing the plan surfaced two things the design has to carry:

- **The simulator answers the Public client (SAP 16), with no security, for two objects only:** the logical device name and the receive frame counter `0-0:43.1.0.255`. `Sergin.Dlms`'s HLS-GMAC client reads that counter through the Public client before each association so its own counter starts above the meter's (FID2 §17.4.3). Without it, a Connector restart would start from 1 and the meter would reject every message as a replay.
- **`ClientConnection` needs to keep an early frame.** It starts reading the socket as soon as it is constructed, and a frame that arrives while nobody waits is raised as an event and otherwise lost. A meter pushes immediately after connecting, so the identifier provider could miss the push. `Sergin.Dlms` gains a way to wait for that first frame (in the same Sergin.Dlms PR as the post-registration hook).

Two simplifications, made at the same time:

- The Connector identifies a meter from the **first** push on a new connection, installation or connectivity. Both carry the logical device name first.
- The simulator's configuration takes a generated range of meters only, not an explicit list. Meters differ in load by a seeded ±10% around `LoadWatts`; a meter's load does not change over time.

## Calls left to the builder

- Internal class layout of both projects, and naming beyond the names fixed above.
- How the simulator schedules saving its state file.
- The jitter and back-off values for reconnects.
- The exact shape of the `Sergin.Dlms.Server` hook, as long as it runs after registration and receives the `DeviceConnection`.

## Calls made in this design (not discussed)

- Project locations: `tools/` for the simulator, `src/Hosts/` for the Connector.
- One shared key set for all meters in the first version.
- One object set for all meter types in the first version.
- The Connector releases the association after reading and keeps the TCP connection.
- Frame counters persist in a simulator state file.
- Compose services sit behind a `simulator` profile.
- The read list is clock, device ID 1 and active energy import.
