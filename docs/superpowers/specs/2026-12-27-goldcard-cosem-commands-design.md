# Goldcard DCU commands on the COSEM page: design

Date: 2026-12-27. Status: approved 2026-12-27.
Modules: Connector (`cn`), mainly `Integrations.Goldcard`. Also the device simulator.
Source: "Data Concentrator API with HES" V1.21, Zhejiang Goldcard Power-Tech, 2024-07-15 ("the vendor document").
Builds on `2026-12-25-goldcard-dcu-listener-design.md` and `2026-12-26-connector-integrations-design.md`.

## Intent

A Goldcard DCU offers only its clock today. The user wants everything in the vendor document available at COSEM level: each
object, attribute and method is a row with its command on the existing COSEM page. What is offered can differ per
manufacturer, model and firmware version. The user has not said which field problem comes first, so no order is assumed.

## Goals

- Every COSEM object of the vendor document is on the page with a name, its value type and its commands, except those listed
  under "Left out".
- One button sends one request.
- An operator never writes XML for a command listed here.
- Meter keys and passwords never reach the request history, the task tables or the log in clear.
- FID2 and Generic devices behave as they do today.

## Non-goals

- Workflows of several requests: sending a firmware file, comparing meter lists, receiving a log.
- An HTTP server for the DCU's log upload. The page sets the URL and sends the command. Something else receives the file.
- Storing or confirming the readings and events the DCU pushes.
- Splitting a write over several requests. The user decided that a meter list fits one request.

## Anti-goals

- A command whose number we guessed.
- A DCU cut off from the HES because a warning was easy to miss.
- A core project that names Goldcard.

## Approaches

- **A. Commands in code, differences in firmware object lists. (Chosen by the user.)** The Goldcard assembly defines the
  commands. The firmware object list that a model's version already can have decides which objects show. No new mechanism, but
  it hides whole objects, not one method.
- **B. Commands and firmware rules in code.** Exact to one method, but each rule needs a release, and no rule is known.
- **C. Commands in the database, edited on a page.** No release for a new model, but the most work, and a wrong entry could
  send a dangerous request to a real DCU.

A can grow into B when a real difference is found.

## How differences work

| Difference | Where it is decided |
|---|---|
| Manufacturer | The device standard on the model profile, `goldcard-dcu` |
| Model and firmware version | The object list of the firmware version the device expects |

- The tree keeps its order of sources: the DCU's own list when it was read, else the expected firmware's list, else the
  standard's list. An object in none of them shows no commands.
- With no firmware list, every object below shows.
- This is a rule of the page only. The server accepts any command of the standard's catalog, and the DCU refuses what it lacks.
- A new list has to be typed object by object today. So creating a firmware object list gets a third choice, **From the
  standard's list**, next to empty and from a device. A person then removes what the firmware lacks.

## The commands

G = Get, S = Set, R = Run. Every Set and Run asks for confirmation. **Strong** is explained under "Confirmation".

### Settings and identity

| Object | Class, OBIS | Index | Commands | Value |
|---|---|---|---|---|
| Clock | 8, `0-0:1.0.0.255` | 2, 3 | as today | |
| DCU serial number | 1, `0-0:96.1.0.255` | 2 | G | text |
| DCU firmware version | 1, `0-0:96.1.9.255` | 2 | G | text |
| APN | 1, `0-0:96.50.25.255` | 2 | G, S strong | text, 0 to 48 |
| GPRS user name | 1, `0-0:96.50.29.255` | 2 | G, S strong | text, 0 to 48 |
| GPRS password | 1, `0-0:96.50.30.255` | 2 | G, S strong | secret text, 0 to 48 |
| Heartbeat | 1, `0-0:96.50.37.255` | 2 | G, S | UTF-8 text |
| HES address | 1, `0-0:96.50.23.255` | 2 | G, S strong | text |
| HES port | 1, `0-0:96.50.24.255` | 2 | G, S strong | 1 to 65535 |
| Backup HES address | 1, `0-0:96.50.21.255` | 2 | G, S strong | text |
| Backup HES port | 1, `0-0:96.50.22.255` | 2 | G, S strong | 1 to 65535 |

The document gives the heartbeat no unit. The field says so and shows the value last read.

### Meters and network

| Object | Class, OBIS | Index | Commands | Value |
|---|---|---|---|---|
| Meter list | 1, `0-0:96.54.1.255` | attribute 2 | G, S strong | rows, see below |
| Topology | 1, `0-1:96.1.187.255` | attribute 2 | G | table |
| DCU control | 1, `0-0:96.50.0.255` | method 129 (`0x81`) | R strong: delete meters | meter numbers, one per line |
| | | method 139 (`0x8B`) | R strong: reboot | null-data |

- **A meter row**: meter number, task group, communication type (PLC 10, RF 11, RS485 13), sign-in (None 0, LLS 1, HLS 2),
  and its secret: nothing, a password, or the keys EK, GK, AK and optionally MK as 32 hex digits.
- **Topology columns**: node, short address, parent, signal, status (joined, joining), longitude, latitude, phase. A
  coordinate of `FFFFFFFF` shows as "not set".
- The document does not say whether writing a meter list adds to the old one or replaces it. The confirmation says that.

### Readings and events the DCU has stored

Class 7, attribute 2.

| Object | OBIS |
|---|---|
| Load profile 1, 2 | `1-0:99.1.0.255`, `1-0:99.2.0.255` |
| Load profile 3, 4, 5 | `1-0:99.1.1.255`, `1-0:99.1.2.255`, `1-0:99.1.3.255` |
| Monthly billing | `0-0:98.1.0.255` |
| Standard, fraud, relay, grid events | `0-0:99.98.0.255`, `.1.255`, `.2.255`, `.4.255` |

- Command: **By meter and date**. It asks for a meter number, From and To, at most 31 days apart as today. It sends access
  selector 3: `{meter, from, meter, to}`.
- "By date" and "Last rows" do not show for these objects. The DCU's buffers do not work that way.
- Times are the DCU's own clock time, with deviation "not specified", as in the document's example. The fields say so.
- The document shows this query for load profile 1 only. The others are assumed to work alike.
- A row shows its record number, the meter and the values. The value columns have no names, because the document gives none.

### Log upload

Class 49, `0-0:25.8.0.255`.

- Attribute 6, upload URL: G, S. An `http://` or `https://` address.
- Method 1, upload: R. A file number from 1 to 15, or "All" (255).

### Firmware upgrade

| Object | Class, OBIS | Index | Commands |
|---|---|---|---|
| Image type | 1, `0-128:96.60.0.255` | attribute 2 | G, S: kind (meter, DCU, meter modem, DCU modem), id, MD5, version |
| Image transfer | 18, `0-128:44.0.0.255` | attributes 2, 3, 5, 6, 7 | G: block size, blocks received, enabled, status, image to activate |
| | | method 1 | R: start, with version and size |
| | | method 2 | shown without a command |
| | | method 3 | R: verify |
| | | method 4 | R strong: activate |
| Image targets | 18, `0-0:25.8.0.255` | attribute 3 | G, S: list of image types, as text |
| | | attribute 4 | G, S: meter numbers, one per line |

- Method 2 sends one block of the file. A file is thousands of requests, so its row says that sending a file is not available
  here. Sending files needs a design of its own.
- The document gives no element type for the two lists of Image targets. We send them as visible strings, and they stay
  unconfirmed until a DCU accepts them.
- Verify and activate send `integer 0`, as the Blue Book says.

### Left out

**Delete all meters by communication type.** The example uses method `0x88` with a type. The OBIS table says `0x86` with
null-data. V1.18 and V1.19 have the same conflict. The same object holds reboot, so a wrong number could run another command.
The user decided to leave it out until Goldcard or a test DCU confirms it. Its row is not shown.

## Design

### The standard says more

`IDeviceStandard` and its catalog types get what a manufacturer needs, with defaults that keep FID2 and Generic as they are.

- **Texts by key.** An object, a catalog entry and its confirmation can name their text, as `NameKey` does for a standard. The
  texts are declared in the integration. `DeviceStandardsCheck` stops start when one is not declared.
- **The object's own rows.** `CosemObjectDefinition` can carry its attributes and methods. When it does, they are used in place
  of the class table, so methods 129 and 139 get names and undocumented attributes do not show.
- **The value's shape.** An entry can describe its value: a scalar (type, length or range, named choices), a structure of
  fields, or a list. A field can depend on another one, as a meter's secret does on its sign-in. One editor draws any shape,
  one converter builds the XML and checks the input, and one table shows a result under the same column names.
- **Gateways.** `CatalogOf` and `ObjectsOf` cut a gateway's catalog down to its clock. They stop doing that for a standard with
  `ForGatewaysOnly`, whose catalog is written for a gateway. A FID2 gateway keeps its clock only.

### One OBIS code, two classes

`0-0:25.8.0.255` is a log object (class 49) and an image object (class 18). The page and the standard's object list find an
object by OBIS code alone, so one of them would be lost. They use class and OBIS code together: the standard's list, the tree,
the selection, the row keys and the latest values. The page address gets `class` beside `obis`; an address with `obis` alone
opens the first match, so stored links work.

### Secrets

A meter list and the GPRS password carry secrets, and two places would store them: a command's arguments go to the task
tables, and requests and answers go to `cn.cosem_request`.

- **On the way out**: the page protects the value with Data Protection (purpose `Sergin.Connector.CosemValues`) before it
  starts the task. The task and the request row hold protected text only. The Connector opens it just before it sends. Both
  hosts already share the key ring. `cn.cosem_request` gets a column that says the value is protected (one migration).
- **On the way back**: the Connector replaces each secret with a marker before it stores the answer. The page shows "Hidden".
  An answer it cannot take apart is not stored at all, and the request says so.
- **Any other path**: a plain Get of such an attribute is hidden in the same way. A free-form Set of it is refused with a text
  that names the ready-made command.
- **Limit**: the DCU's LLS connection is not encrypted, so the secrets cross the network in clear. The listener's README
  already says to use a private network.
- Answers stored before this change are not cleaned up.

### Rights

Reading needs `cosem-read`, every Set and Run here `cosem-write`. There is no new right.

### Confirmation

- **Normal**: the warning line above Send, as today.
- **Strong**: a red alert that says what is lost, and the DCU number typed before Send works. It is for reboot, writing
  the meter list, deleting meters, activating firmware, and the APN, GPRS and HES address settings. The server checks the typed number too.

### Size, timeouts and lost answers

- A request larger than the connection profile's max PDU size is refused before it is sent: "Too large for one request. Send
  fewer meters."
- A reboot or a new HES address can end the connection before the answer comes. The request is then Failed with the existing
  text that the device may have carried it out. The confirmation says to check the DCU afterwards.

## The page

The layout does not change. New are the object names, the shaped editors, the result tables and the strong confirmation.

```text
+- Data (class 1)  14 -------+  +- Meter list ----------------------------- [Get all] -+
|  DCU serial number         |  |  0-0:96.54.1.255, Data v0                            |
|  APN                       |  |  #  Attribute   Type   Value               Commands  |
|  HES address               |  |  2  meters      array  2 rows [View]       [Get][Set]|
| [Meter list]               |  |  +- Set ------------------------------------------+  |
|  Topology                  |  |  | Meter         Group  Type  Sign-in  Secret     |  |
|  DCU control               |  |  | 175800006421  6      PLC   LLS      ********   |  |
+- Profile generic   10 -----+  |  | + Add meter                                    |  |
+- Image transfer     2 -----+  |  | ! May replace the DCU's present list.          |  |
+- Log upload         1 -----+  |  | [Send] Cancel                                  |  |
                                |  +------------------------------------------------+  |
```

A clickable mock-up goes with this document.

## Simulator

The simulated Goldcard DCU answers every command above from state it keeps in memory.

- It applies meter list writes and deletes, and refuses a delete of an unknown meter. A write adds or updates by meter number.
  That is the simulator's choice, not knowledge about a DCU.
- Reboot closes the connection, and the DCU dials again.
- A new HES address is stored and not followed. A log upload is recorded, and no HTTP request is made.
- Image start, verify and activate move the status. No block is needed.

## Testing

- **Vendor examples byte for byte**: meter list Set and Get, delete by number, topology, upload URL, upload, and the load
  profile query. The sent bytes and the read tables are both checked.
- **Shapes, no database**: each kind of value, its limits, and a field that depends on another.
- **Secrets**: a write and a read of a meter list and of the GPRS password leave no secret in the task tables, in
  `cn.cosem_request` or in the log. A free-form Set is refused. An odd answer is not stored.
- **Standards**: FID2 and Generic catalogs, objects and page rows are unchanged. A FID2 gateway has its clock only.
- **Page**: two classes on one OBIS code, a firmware list that hides an object, strong confirmation, the old address form.
- **Loopback**: every command against the simulated DCU, a reboot during a request, and a list that is too large.
- **Live check in Docker Compose**: read and write the meter list, read topology, change the heartbeat, reboot, reconnect.

The simulator and the commands come from the same reading of one document. Passing tests do not prove that a real DCU works.

## Order of work

1. Core: texts by key, own rows, class and OBIS together, gateway rule. Nothing visible changes.
2. Core: shapes, secrets with the migration, strong confirmation, size check, the third choice for a firmware list.
3. Goldcard: the simulated DCU, then the commands, their texts and Persian rows.
4. Module guide, README, live check.

Steps 1 and 2 are one PR, steps 3 and 4 a second. Deploy `Hosts.All` first: it migrates the database.

## Calls made here, not asked for

1. A strong confirmation with the DCU number typed.
2. Protected values in the task and request tables, and hidden secrets in answers.
3. "From the standard's list" for a new firmware object list.
4. No new right for the dangerous commands.
5. The query by meter and date for all ten stored buffers, although the document shows one.
6. DCU clock time in that query, not UTC.
7. Image block transfer shown without a command.

## To confirm on a real DCU

The delete-by-type method, whether a meter list write replaces the list, the heartbeat's unit, the event and billing queries,
the element types of Image targets, and what a reboot answers.

## Left to the builder

Type and file names, exact texts and translations, how a shape is written down in code, and the editor's look on a phone.
