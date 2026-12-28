# DLMS UA Blue Book, Edition 12.1 (full book): notes for the HES

Source: *COSEM Interface Classes and OBIS Object Identification System*, DLMS UA
1000-1 Ed. 12.1, 2015-12-21, 492 pages. © DLMS User Association.

The licensed original and its extracts are in `../sources/` (gitignored, never
committed):

- `blue-book-ed12.1.pdf`, the original.
- `blue-book-ed12.1.txt`, the layout extract. Good for prose.
- `blue-book-ed12.1.raw.txt`, the raw extract. **Use it for every table.** In the
  layout extract the columns of the class tables and of the unit table move by one
  or more rows.

Search for `NNN/492` to find a printed page. These notes are our own summary and do
not replace the standard. We read the clauses named below. The payment, PLC, ZigBee,
heat, gas and water chapters were only located, not studied.

## What this document is

- It is the **full book**, not an excerpt. It has the attribute and method tables of
  every class, the selective-access descriptors and the Push setup details. The
  [Ed. 13 excerpt](blue-book-ed13-excerpt.md) leaves these out.
- It is **older** than the Ed. 13 excerpt (2019) and the current edition. Use Ed. 12.1
  for how a class works. Use the Ed. 13 excerpt first for OBIS codes.
- It is the generation that IDIS Package 2 builds on
  ([IDIS notes](idis-package2-ip-profile.md) refer to Blue Book Ed. 12).

### Class versions that changed later

Compared with the table of contents of the Ed. 17 excerpt. A meter that reports one of
the newer versions needs a newer book.

| Class | Ed. 12.1 | Ed. 17 |
|---|---|---|
| 40 Push setup | 0 | 2 |
| 47 GSM diagnostic | 0 | 2 |
| 62 Compact data | 0 | 1 |
| 65 Parameter monitor | 0 | 1 |
| 70 Disconnect control | 0 | 2 |
| 72 M-Bus client | 1 | 2 |
| 91, 92 G3-PLC MAC and 6LoWPAN | 1 | 4 |

Not in Ed. 12.1 at all: 66, 95–98 (Wi-SUN, RPL, MPL), 100 NTP setup, 116, 122 Function
control, 123 Array manager, 124 Communication port protection, 130–133, 140–143, 151
LTE monitoring, 152–153 CoAP, 160–162, 170 Attestation.

**Our seeded FID2 object list reports Disconnect control version 1.** Neither this book
(version 0) nor the excerpts describe version 1.

## Section map

| Topic | Page |
|---|---|
| Date and time formats | 44 |
| Data (1), Register (3), unit table, Extended register (4), Demand register (5) | 56–61 |
| Register activation (6), **Profile generic (7)** | 64, 66–70 |
| Compact data (62) | 75 |
| Association LN (15) v3, SAP assignment (17) | 87, 93 |
| **Image transfer (18)** | 95–101 |
| **Security setup (64) v1** | 102 |
| **Push setup (40)** | 110–114 |
| Data protection (30) | 118 |
| Clock (8), Script table (9), Schedule (10), Special days (11), Activity calendar (20) | 132–140 |
| Register monitor (21), Single action schedule (22) | 142, 144 |
| **Disconnect control (70)**, Limiter (71) | 145, 147 |
| Payment metering | 163–189 |
| Auto answer, Auto connect, GPRS, GSM diagnostic | 198–204 |
| M-Bus client (72) | 207 |
| TCP-UDP, IPv4, IPv6, PPP | 218–225 |
| G3-PLC | 265 |
| Old class versions: Association LN v0–v2, Security setup v0, M-Bus client v0 | 292, 307–317, 322, 338 |
| OBIS chapters 6 and 7: electricity, gas, water | 352, 389: 402, 429, 462 |

## Date and time (page 44)

A date-time is 12 octets: year (2), month, day of month, day of week, hour, minute,
second, hundredths, deviation (2), clock status.

- Deviation is in minutes, from local time to UTC: **UTC = local + deviation**. Tehran
  is −210. `0x8000` means "not specified".
- Clock status bits: 0 invalid, 1 doubtful, 3 invalid clock status, 7 daylight saving
  active. `0xFF` means "not specified".
- Any field can be a wildcard. A write to the clock changes only the fields that are
  specified.

## Profile generic, class 7 (pages 66–70)

| Attribute | Name | Note |
|---|---|---|
| 2 | buffer | Supports selective access |
| 3 | capture_objects | Class, OBIS, attribute and data index per column |
| 4 | capture_period | Seconds. 0 means an external trigger (for example end of billing) |
| 5 | sort_method | 1 fifo, 2 lifo, 3 largest, 4 smallest, 5 nearest to zero, 6 farthest |
| 6 | sort_object | |
| 7 | entries_in_use | |
| 8 | profile_entries | Capacity |

Methods: 1 reset, 2 capture.

**Selector 1, by range**: restricting object, from value, to value, and the list of
wanted columns. An empty list means every column.

**Selector 2, by entry**: from entry, to entry, from column, to column. Counting starts
at 1. A "to" value of 0 means the last one.

**A cell can be null-data.** The meter may send null-data in place of a value that can
be derived from the row before it. The reader must rebuild it.

## Push setup, class 40, version 0 (pages 110–114)

| Attribute | Name | Note |
|---|---|---|
| 2 | push_object_list | What to send. An empty list turns the push off. |
| 3 | send_destination_and_method | Transport (0 TCP, 1 UDP, 4 SMS, 5 HDLC and others), destination, message type (0 A-XDR, 1 XML) |
| 4 | communication_window | Empty means always |
| 5 | randomisation_start_interval | Seconds. Spreads a fleet's pushes. |
| 6 | number_of_retries | |
| 7 | repetition_delay | |

Method 1 is push.

- The body is one structure with one element per entry of `push_object_list`, in the
  same order. **The body does not name its objects.** The receiver must know the list, or
  the list must hold itself as an entry.
- A push of a profile buffer can select its newest part with `data_index` (Table 16):
  last complete months, days, hours or minutes, or the last n entries.
- A retry sends the values at retry time, not those of the first attempt.

## Image transfer, class 18, version 0 (pages 95–101)

Attributes: 2 block size, 3 transferred blocks (bit string), 4 first block not
transferred, 5 enabled, 6 status, 7 images to activate. Methods: 1 initiate, 2 block
transfer, 3 verify, 4 activate.

The process: read the block size, initiate with an identifier and size, send the
blocks, ask which blocks are missing and send them again, verify, check the image
information, activate. Verify and activate may answer "temporary failure" while the
meter works. The HES then polls the status. Status values run from 0 (not initiated)
through verification (2–4) to activation (5–7). An interrupted transfer can continue,
because the meter keeps the block map.

## Security setup, class 64, version 1 (page 102)

- **The policy is a bit mask in version 1**: authenticate, encrypt and sign, for the
  request and for the response. In version 0 it is a small enumeration. Decode it by
  version.
- Suites 0, 1 and 2. Key identifiers: 0 unicast encryption, 1 broadcast encryption,
  2 authentication, 3 master.
- New keys are sent wrapped with the master key. Version 1 adds key agreement and
  certificate methods.

## Disconnect control, class 70, version 0 (pages 145–147)

Attributes: 2 output state, 3 control state (0 disconnected, 1 connected, 2 ready for
reconnection), 4 control mode. Methods: 1 remote disconnect, 2 remote reconnect.

**Remote reconnect does not always switch the supply on:**

| Control mode | Effect of remote reconnect |
|---|---|
| 0 | None. Always connected. |
| 1, 3, 5, 6 | Only arms the meter. A person must push the button. |
| 2, 4 | Connects the supply |

The HES must read the mode before, or the state after, it tells an operator that the
supply is back.

## Other classes

- **Association LN v3 (page 87)**: access mode is a bit mask: 0 read, 1 write, 2–4
  authenticated, encrypted and signed request, 5–7 the same for the response. The list
  also gives the **selectors each attribute supports**, so the HES can see whether a
  buffer accepts by-entry access.
- **Clock (page 132)**: the `shift_time` method moves the clock by up to 900 seconds.
- **Limiter (page 147)**: normal and emergency thresholds, minimum durations, an
  emergency profile and the actions to run.
- **M-Bus client v1 (page 207)**: 14 attributes and 8 methods, among them install a
  slave, capture, and set keys.

## Units (Table 4, pages 58–60)

Units 57 (Ah), 60 (Wh/m³), 61 (J/m³), 62 (Mol %), 63 (g/m³), 64 (Pa·s), 65 (J/kg), 70
(dBm), 71 (dBµV) and 72 (dB) are in the table and missing from our `CosemUnits`. 254 means
"other unit" and 255 means "no unit".

## OBIS points this book settles

- **Value group F for billing**: 0–99 follow the billing counter, 101 is the last value,
  102–125 the last n values, 126 all values, 255 the current value. This agrees with the
  Ed. 13 note.
- **Alarms** (0-b:97.98.e): E 0–9 registers, 10–19 filters, 20–29 descriptors.
- **Invocation counters**: 0-b:43.1.e. "Frame counter" in older documents is the same
  thing.
- Script tables and schedules: pages 357–358.

## Still not covered

- Event codes and alarm bits. See the [IDIS notes](idis-package2-ip-profile.md) for one
  set.
- The class versions listed above as newer than this book.
