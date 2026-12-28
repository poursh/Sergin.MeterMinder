# IDIS Package 2, IP Profile (Ed. 2.0): notes for the HES

Source: IDIS Association, *IDIS Package 2 IP Profile*, IDIS-S02-001 Ed. 2.0,
2014-09-03, 121 pages. © IDIS Association. Its terms do not allow copying or passing it
on without consent, so these notes are our own summary with clause and page references.

The original and its extracts are in `../sources/` (gitignored, never committed):
`IDIS-S02-001 E2.0 IDIS Pack2 IP profile 140903.pdf`, `.txt` and `.raw.txt`. Search for
`NNN/121` to find a printed page. Read tables in the `.raw.txt`.

## What it is, and what it is not

- A **companion specification**: it fixes the choices that DLMS/COSEM leaves open, for
  European meters that talk to the HES directly over IP. It names the objects, clients,
  profiles, event codes, alarm bits and security rules.
- It refers to Green Book Ed. 8 and Blue Book Ed. 12. See the
  [Blue Book Ed. 12.1 notes](blue-book-ed12-1.md).
- **It is not the object model.** Data types, defaults, access rights and the exact
  content of each push are in a second document, *IDIS Package 2 object model*
  (P2-OBJ Ed. 2.0), which we do not have.
- It is from 2014. Package 3 is newer.
- Out of scope: wireless M-Bus and compact arrays.

**Why it matters to us:** our FID2 standard uses the same system-title scheme, logical
device name, client addresses, push objects and default keys. See
[../idis-opportunities.md](../idis-opportunities.md).

## Section map

| Clause | Topic | Page |
|---|---|---|
| 5 | Architecture and scope | 13–17 |
| 6 | The 12 use cases (Table 2) | 19–45 |
| 6.1 | Registration, system title, device name | 19–22 |
| 6.2 | Tariff programming | 22 |
| 6.3, 6.4 | Reading on demand, reading for billing | 26, 29 |
| 6.5 | Disconnection and reconnection, with script tables | 30 |
| 6.6 | Clock setting (Table 4) | 34 |
| 6.7–6.12 | Quality of supply, load relays, firmware, supervision, consumer display, communication | 36–45 |
| 7.2 | **Object lists**: basic, extensions D, L and M, optional | 46–56 |
| 7.3 | Events, and the alarm registers and handshake | 56–61 |
| 7.5 | Load profiles, access to stored values, status byte (Table 19) | 62–66 |
| 7.6, 7.7 | Billing profile, range boundaries, daylight saving change | 73–76 |
| 7.8 | Push (object lists in Tables 7 and 8, pages 52–53) | 77 |
| 8.1–8.2 | Clients, services, errors | 80–86 |
| 8.3–8.5 | Connectivity, wake-up, IP, SMS | 91–93 |
| 9 | Security, keys, commissioning (9.4.5), key change (9.4.6) | 95–103 |
| Table 47 | Event codes | 105–115 |
| 11.1 | Push destination formats | 116 |

## Identity (6.1.1, pages 20–21)

**System title, 8 octets**: three ASCII letters for the manufacturer, one octet for the
device type, 4 bits for the function type, 28 bits for the serial number.

**Logical device name, 16 characters**: manufacturer (3), device type (3 digits),
function type (2 digits), serial number (8 digits). The two say the same thing, so one can
be derived from the other.

| Device type | Meaning |
|---|---|
| 099 | Data concentrator |
| 100, 101 | Package 1 PLC meter, single-phase and polyphase |
| 102, 103 | Package 2 IP meter, single-phase and polyphase |

Function type bits: 0 disconnector, 1 load management, 2 multi-utility.

## Clients (8.2.2)

| Client | Address | Use |
|---|---|---|
| Public | 16 | No security. Reads a few objects, among them the invocation counters. |
| Management | 1 | Full access with HLS-GMAC (mechanism 5) |
| Pre-established | 102 | Pushes, and unconfirmed or broadcast commands |
| Consumer information | 103 | Local display port |

The meter's server address is 1.

## Push (7.8, page 77)

| Push setup | OBIS | Sent when |
|---|---|---|
| On connectivity | 0-0:25.9.0 | Each new network connection |
| Interval 1–3 | 0-1, 0-2, 0-3:25.9.0 | By the schedulers 0-1..3:15.0.4 |
| On alarm | 0-4:25.9.0 | An alarm bit rises |
| On power down | 0-5:25.9.0 | Optional |
| Consumer information | 0-6:25.9.0 | Optional |
| On installation | 0-7:25.9.0 | Installation |

A push is an unconfirmed Data-Notification, ciphered with the global key, from client
address 102. The push script table is 0-0:10.0.108.

## Alarms (7.3.2, pages 56–61)

Two alarm registers (0-0:97.98.0 and .1), each with a filter (.10, .11) and a descriptor
(.20, .21).

**Handshake:**

1. An alarm bit rises. The meter sets the same bit in the descriptor and pushes it.
2. The HES confirms: it writes the descriptor with the handled bits set to 1. The meter
   clears those bits.
3. The HES reads the alarm register, then writes 0 to it. This arms the alarm again. A
   cause that is still present raises a new alarm.

Without steps 2 and 3 the same alarm does not push again.

| Register 1 bit | Alarm | Register 2 bit | Alarm |
|---|---|---|---|
| 0 | Clock invalid | 0, 1 | Power down, power up |
| 1 | Replace battery | 2–4 | Voltage missing L1–L3 |
| 8, 9, 10 | Program, RAM, NV memory error | 5–7 | Voltage normal L1–L3 |
| 11 | Measurement system error | 8, 9 | Neutral missing, phase asymmetry |
| 12 | Watchdog | **10** | **Current reversal** |
| 13 | Fraud attempt | 11 | Wrong phase sequence |
| 16–19 | M-Bus communication error, channel 1–4 | 12, 13 | Unexpected consumption, key changed |
| 20–23 | M-Bus fraud, channel 1–4 | 14–16 | Bad voltage quality L1–L3 |
| 24–27 | M-Bus permanent error | 17, 18 | External alert, local communication |
| 28–31 | M-Bus battery low | 19–22, 27–30 | New M-Bus device, M-Bus valve alarm |
| | | 31 | Disconnect or reconnect failure |

## Event codes (Table 47, pages 105–115)

| Log | OBIS | Event object |
|---|---|---|
| Standard | 0-0:99.98.0 | 0-0:96.11.0 |
| Fraud | 0-0:99.98.1 | 0-0:96.11.1 |
| Disconnector | 0-0:99.98.2 | 0-0:96.11.2 |
| M-Bus | 0-0:99.98.3 | 0-0:96.11.3 |
| Power quality | 0-0:99.98.4 | 0-0:96.11.4 |
| Communication | 0-0:99.98.5 | 0-0:96.11.5 |

Power failures have their own log, 1-0:99.97.0.

| Codes | Meaning |
|---|---|
| 1, 2 | Power down, power up |
| 3, 4, 5, 6 | Daylight saving change, clock adjusted (old time), clock adjusted (new time), clock invalid |
| 7, 8 | Replace battery, battery low |
| 9, 19 | Tariff calendar activated, passive calendar programmed |
| 10, 11 | Error register cleared, alarm register cleared |
| 12–16 | Program memory, RAM, NV memory, watchdog, measurement errors |
| 17, 18, 51 | Firmware ready, activated, verification failed |
| 20 | External alert |
| 40, 41 / 42, 43 / 44, 45 | Terminal cover opened, closed / strong DC field on, off / meter cover opened, closed |
| 46, 49, 50 | Authentication failures, decryption failure, replay attack |
| 47, 48 | Parameters changed, keys changed |
| 52 | Consumption while the disconnector is open |
| 59–64 | Ready for reconnection, manual off, manual on, remote off, remote on, local off (by the limiter or a monitor) |
| 65–67 | Limiter threshold exceeded, back to normal, changed |
| 68, 69 | Disconnect or reconnect failure, local reconnection |
| 70–75 | Supervision monitors 1–3, exceeded and normal |
| 76–78, 79–81, 82–84, 85–87 | Undervoltage, overvoltage, missing voltage, normal voltage (L1–L3 each) |
| 88, 89, 90 | Wrong phase sequence, neutral missing, phase asymmetry |
| **91** | **Current reversal**: export on a meter set up for import only |
| 92–94 | Bad voltage quality L1–L3 |
| 100–136 | M-Bus channels 1–4 (100, 110, 120, 130 plus: 0 communication error, 1 communication ok, 2 replace battery, 3 fraud, 4 clock adjusted, 5 new device, 6 permanent error) |
| 140–158 | Communication: timeout, modem, SIM, GSM, GPRS, PDP context, signal quality, 158 local communication |
| 160–196 | M-Bus valves, channels 1–4 (160, 170, 180, 190 plus: 0 manual off, 1 manual on, 2 remote off, 3 remote on, 4 valve alarm, 5 local off, 6 local on) |
| 200–253 | Manufacturer-specific |
| 254, 255 | Load profile cleared, event log cleared |

## Load and billing profiles (7.5–7.7, pages 62–76)

| Profile | OBIS | Content |
|---|---|---|
| Load profile 1 | 1-0:99.1.0 | Clock, status, A+, A−. 5 to 60 minutes. At least 10 days at 15 minutes. |
| Load profile 2 | 1-0:99.2.0 | Daily values |
| M-Bus profiles | 0-1..4:24.3.0 | One per submeter |
| Billing | 0-0:98.1.0 | Clock, A+ and A− per rate. At least 13 periods. |

**Reading rules:**

- **By-range access is mandatory. By-entry access is optional.**
- **The HES must accept compressed buffers.** A null clock means the time of the row before
  it plus the capture period. Any other null means the value of the row before it.
- Both range ends are included in the answer.
- A change of the capture period or the columns empties the profile (event 254).

**Status byte per row (Table 19, page 66):**

| Bit | Name | Meaning |
|---|---|---|
| 7 | PDN | A power down occurred. The value can still be valid. |
| 5 | CAD | The clock was adjusted |
| 3 | DST | Daylight saving time was active |
| 2 | DNV | **The value is not valid** |
| 1 | CIV | The clock was not valid. Sets DNV too. |
| 0 | ERR | Critical error. Sets DNV too. |

The meter stores no row for a period it missed completely, so gaps are normal. After the
clock is set back, a profile sorted by time overwrites rows, and an unsorted one holds two
rows with the same time.

## Clock (6.6, Table 4, page 34)

- **The mandatory way to set the clock is local time, deviation `0x8000`, status
  `0xFF`.** The form with a real deviation is **optional** for the meter.
- A shift larger than the limit in 1-0:0.9.11 counts as a clock adjustment, with events 4
  and 5.

## Tariff, supply control, firmware

- **Tariff**: activity calendar 0-0:13.0.0, special days 0-0:11.0.0, tariff scripts
  0-0:10.0.100, register activation 0-0:14.0.1 (energy) and 0-0:14.0.2 (maximum demand),
  active tariff 0-0:96.14.0. At least 4 seasons, 4 week profiles, 4 day profiles and 5
  switches a day.
- **Supply control**: disconnect control 0-0:96.3.10, its script table 0-0:10.0.106,
  limiter 0-0:17.0.0, gas and water valves 0-1..4:24.4.0.
- **Firmware**: image transfer 0-0:44.0.0, activation schedule 0-0:15.0.2, version
  1-0:0.2.0, signature 1-0:0.2.8. B = 0 is the metrological part, B = 1–9 the others.
- **Submeters**: up to four gas, water or heat meters on wired M-Bus. The HES reads them
  only through objects of the electricity meter.

## Security (clause 9, pages 95–103)

- Suite 0 (AES-GCM-128). Keys: unicast encryption, broadcast encryption, authentication and
  master. The master key cannot be changed.
- **Invocation counters** 0-0:43.1.0 (unicast) and 0-0:43.1.1 (broadcast) can be read by
  the public client. The HES uses them to synchronise again.
- The meter uses one transmit counter for all its channels.
- **Key change**: the answer to a key change is still ciphered with the old key. After a new
  encryption key the counter restarts at 0. If the answer is lost, the HES cannot know
  which key is which key is active and **must try both**. (Our advice: store the new key before you send it.)
- A lost unicast or authentication key means the meter must be replaced.
- The policy can be raised at any time, and lowered only with a ciphered request.
- Table 45 lists default test keys. They are published, so **a meter in the field must
  never keep them**.

## Net metering

- A+ and A− are both registered in total and per rate, and both are in the default load and
  billing profiles. Net (16.8.0) and absolute (15.8.0) energy also exist.
- **Event 91 and alarm register 2 bit 10 are normal for a prosumer.** Do not treat them as
  fraud before you check whether the customer has generation.

## Errors in the document

Check these points against P2-OBJ or a real meter.

- The example system title on page 21 shows octet `66` for device type 103. 103 is
  `67`.
- Page 22 names the installation push as 0-0:25.7.8.255. The table gives 0-7:25.9.0.255.
- Auto connect is 0-0:2.1.0 in the tables and 0-0:2.2.1 in clause 8.3.
- Local communication is event 53 in the alarm table, but 53 is reserved and 158 has that
  meaning in Table 47.
- IPv6 push destinations are written with decimal groups, not hexadecimal.

## Still missing

- **IDIS Package 2 object model (P2-OBJ Ed. 2.0)**: types, defaults, access rights, push
  content.
- **IDIS Package 3**.
