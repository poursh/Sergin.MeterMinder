# Goldcard DCUs on their own listener: design

Date: 2026-12-25. Status: approved 2026-12-25.
Modules: Connector (`cn`). Also `src/Libraries/Dlms` (submodule), `Hosts.Connector`, the device simulator and Docker Compose.
Source: "Data Concentrator API with HES" V1.21, Zhejiang Goldcard Power-Tech, 2024-07-15 ("the vendor document").
Builds on `2026-12-24-gateway-dcu-design.md`.

## Intent

The Connector accepts only DCUs that announce themselves as FID2 meters do. A Goldcard DCU logs in another way, signs in
another way, and sends heartbeats, so it is refused today. The user wants the system to support this kind of DCU first,
tested with a simulated one. Ready-made operations per manufacturer, model and firmware version come after it.

## Goals

- A Goldcard DCU connects, stays connected and shows as connected.
- The Connector reads its clock, serial number and firmware.
- An operator reads and writes COSEM objects of the DCU, and of the meters behind it, on the existing COSEM page.
- A simulated Goldcard DCU proves all of this without hardware.
- Nothing changes for FID2 meters and DCUs.

## Non-goals

- Ready-made operations beyond the clock: meter list, topology, reboot, log upload, firmware upgrade.
- Storing or confirming the readings and events the DCU pushes.
- Sending the meter list to the DCU. It is set up there outside this system.
- HLS sign-in to the DCU, the "Goldcard gateway protocol" (named but not described), and dialling the DCU.

## Anti-goals

- A heartbeat or push taken as the answer to a request.
- A confirmed push that we did not store: the DCU moves on, and the readings may be lost.
- A setting that must be right in two places.

## Approaches

- **A. A device standard on the shared port 4056**, told apart by the first bytes. Fewest moving parts, but FID2 and
  Goldcard rules meet in one identifier and one frame filter.
- **B. Settings on the connection profile.** No code for similar DCUs, but combinations that cannot work can be saved.
- **C. A separate listener and port. (Chosen by the user.)** Each protocol has its own identifier and frame rules, so
  Goldcard behaviour cannot affect FID2 devices. The cost is one more port to open and configure.

The listener is separate; what comes after identification is shared. `Sergin.Dlms.Server` already runs several listeners in
one process, so connection tracking, the request worker, slots and the live sign are not duplicated.

The port alone is not enough. Before a DCU connects, the pages and the readiness rule must know that it needs a password and
not three keys. So C also adds one device standard, `goldcard-dcu`, chosen on the model profile.

## What the vendor document says, and where it is unclear

| Topic | What it says | What we do |
|---|---|---|
| Login | `0A` with the DCU number, answered with `AA` | As written |
| Heartbeat | `0C`, answered with `CC` | As written |
| Login and heartbeat length | Login declares 18 bytes and carries 20. Heartbeat declares 18 and carries 19 | Accept both a right and a short length. Always send the right one |
| Heartbeat answer | Declares 18 bytes and carries 17 | Send 17, declared as 17 |
| Checksum | "Reserved", the DCU ignores it | Do not check it. Send zeros |
| Sign-in | LLS or HLS; every example is unencrypted | LLS with a password |
| Meter requests | The figure shows one sign-in, to the DCU, then prefixed requests | As in the figure |
| Pushes | The next block comes only after a confirmation | Do not confirm |

**These are readings of a document.** A capture from a real DCU must confirm the lengths, the sign-in and the meter requests
before a site uses this.

## Listener

- Section `Sergin:Connector:Goldcard`:

| Key | Default | |
|---|---|---|
| `Enabled` | `false` | Development and Compose set `true` |
| `ListenAddress` | `127.0.0.1` | As for the first listener |
| `Port` | `4059` | Must differ from `Sergin:Connector:Port`, unless either is 0 (any free port, for tests) |

  The identification and receive timeouts are shared with the first listener. Bad values stop start and name the key.
- It is a second `AddServer` beside "meters", with its own identifier and its own rule for unasked frames.

### Login

1. The first frame must be a login (`0A`). Anything else closes the connection.
2. The DCU number (`GCED90000005`) must be the logical device name of a Ready profile whose model uses the `goldcard-dcu`
   standard. The comparison is exact, and names are already unique. An unknown number is refused and logged, with no answer.
3. The Connector answers `AA`. The connection is then identified, and the first read starts.

A FID2 device on this port is refused, and so is a Goldcard DCU on port 4056.
The signal value (0 to 31) is logged, not stored.

### Frames nobody asked for

On this listener a frame whose first APDU byte is `0A`, `0C` or `0F` is never an answer to a request.

- `0C` heartbeat: answered at once, also while a request runs. A heartbeat with another DCU number closes the connection.
- `0A` login again: answered again, when the number is the same. Another number closes the connection.
- `0F` push: dropped without a confirmation. The first one of a connection is logged as a warning, later ones are counted
  only. The content is never logged.

The handler is attached before the login is answered, so no early heartbeat is missed.

After a frame with a short length, the rest of it would spoil every later frame. On this listener the reader therefore skips
to the next wrapper header (version 1, source 1).

## Signing in and sending requests

- LLS, unencrypted, client SAP from the connection profile (1 in the document), to logical device 1.
- **To the DCU:** sign in, request, release.
- **To a meter behind it:** sign in to the DCU without a prefix, send the request with the meter's prefix (`E6`), take the
  answer with that meter's prefix (`E7`), release at the DCU. The DCU uses the meter keys it holds itself.
- The DCU and its meters share one sign-in, so **one request runs at a time per Goldcard DCU**. The parallel limit of its
  connection profile is ignored, and the panel says so.
- Timeouts, late answers, waiting behind a busy DCU and hang-ups follow the existing gateway rules.

## Data and rules

- **Standard `goldcard-dcu`**: a name of 1 to 16 printable ASCII characters, no system title, sign-in by password, firmware
  code `0-0:96.1.9.255`, and the clock operations. Only a gateway model can take it, and a validator refuses it on a meter
  model.
- **Password**: 1 to 32 printable ASCII characters. The device's own, else the model profile's default, as keys work.
  Protected with the existing Data Protection purpose, write-only, never logged; pages show "set" or "not set". It is set and
  cleared with the rights that keys use. Migration: one nullable column on `cn.device_profile` and one on
  `cn.device_model_profile`.
- **Readiness of the DCU**: a valid name and a password. New pending reason `PasswordMissing`. Keys and system title are not
  asked for.
- **Readiness of a meter behind it**: a name and an address. No keys and no system title, since only the DCU signs in to the
  meter. The meter keeps its own standard, which still judges its name.
- When a DCU's model or standard changes, its meters are judged again in the same save.
- **Address**: the meter number as text. The document uses its ASCII bytes. For these DCUs the Set address dialog takes text
  and shows the bytes. Storage and uniqueness stay as they are.
- **First read**: the DCU's clock, serial (`0-0:96.1.0.255`) and firmware. The object list is not read automatically, because
  the document lists no such object. The daily reads of the meters work as for other DCUs.

## Security

- **Login proves nothing.** Whoever reaches the port and knows a DCU number can take its place, and is then sent the LLS
  password in clear. The vendor's protocol allows no better.
- So the listener is off by default, listens on this machine only by default, and its README section says to open it only on a
  private network or VPN.
- The newest connection wins, as today, because a DCU whose line dropped must be able to come back.

## Pages

```
Connection                              Connected since 09:14
Standard             Goldcard DCU            From model
Connection profile   Goldcard LLS            From model
Password             Set                     Own        [Set] [Clear]
Requests at once     1 (fixed for this kind of DCU)
```

Keys and system title are hidden for this standard. The model panel gets the same password row. A meter behind such a DCU
shows "The DCU signs in to this meter. No keys are needed here."

## DLMS library (its own PR, first)

1. A gateway setting "sign in at the gateway": association and release go without the prefix, requests with it.
2. An option to skip to the next wrapper header after a frame.

Both are off by default. The existing golden files prove that nothing else changes.

## Simulator and development data

`Simulator:GoldcardGateways` in the existing `DeviceSimulator`. These DCUs use a separate host port and never the FID2 path.

| Setting | Default | Purpose |
|---|---|---|
| `Count` | 0 (Development 1) | How many DCUs |
| `ConnectorPort` | 4059 | The second listener |
| `FirstNumber` | 90000005 | Gives `GCED90000005` |
| `MetersPerGateway` | 3 | Meters behind each, from `FirstMeterNumber` 175800006421 |
| `Password` | `12345678` | The document's example. Test value only |
| `HeartbeatSeconds` | 30 | |
| `ShortLengths` | `true` | Sends the document's wrong lengths |
| `HeartbeatDuringReads`, `PushDuringReads` | `false` | Sends one before each answer |
| `SilentMeters`, `ResponseDelayMilliseconds` | 0 | As for the other gateways |

- It refuses a request before a sign-in, a wrong password, and an unknown meter address.
- It repeats an unconfirmed push at the next heartbeat, and records any confirmation for the tests.
- `dev-seed` adds a manufacturer Goldcard, a DCU model, a meter model, one DCU and its meters. The Connector's dev seeder sets
  the standard, the password and the addresses.
- Compose publishes `127.0.0.1:4059`.

## Testing

- **Vendor examples as fixtures**: login, heartbeat, clock read, gateway read and push, byte for byte.
- **Library**: mixed prefixed and unprefixed frames in one sign-in; skipping after a short length, also when frames arrive split
  or joined.
- **Loopback, no Docker**: login and first read; unknown number; wrong password; FID2 device on this port;
  heartbeat and push during a request; a push is never confirmed; read and write to the DCU and to a meter; a silent meter
  fails alone; two waiting requests never overlap; both listeners at once.
- **Postgres**: readiness of the DCU and its meters, re-judging on a model change, password inheritance and protection,
  the standard refused on a meter model.
- **Live check in Docker Compose**: the DCU shows as connected, its clock is read and set, a meter behind it is read.

The simulator and the Connector are both written from the same reading of the document. Passing tests do not prove that a real
DCU works.

## Order of work

1. DLMS library PR, then the submodule pointer.
2. Standard, password, readiness, migration and panels.
3. Simulated DCU.
4. Listener, sign-in and requests, tested against step 3.
5. Development data, Compose, README and module notes.

Steps 2 to 5 merge together. Deploy `Hosts.All` first: it migrates the database.

## Calls made here, not asked for

1. The new standard on the model profile, although the port is separate.
2. LLS only.
3. Pushes are dropped unconfirmed until storing them is designed.
4. One request at a time per Goldcard DCU.
5. Meters behind it need no keys in this system.
6. Port 4059, off by default.

## Left to the builder

Class and file names, exact texts and translations, log event names, and how the simulator serves LLS.

## Next

Ready-made operations per manufacturer, model and firmware version. They attach to the standard added here. The simplest
candidates are topology and reboot; meter list, log upload and firmware upgrade take several steps or carry secrets.
