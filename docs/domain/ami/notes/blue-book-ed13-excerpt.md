# DLMS UA Blue Book, Edition 13 (excerpt): notes for the HES

Source: *COSEM Interface Classes and OBIS Object Identification System*, DLMS UA
1000-1 Ed. 13, **Excerpt**, 2019-05-08, 256 pages. © DLMS User Association.

The licensed original and a text extract are in `../sources/` (gitignored, never
committed):

- `Blue_Book_Edition_13.pdf`, the original.
- `Blue_Book_Edition_13.txt`, a full-text extract for Grep and Read. Each page
  footer reads `Excerpt NNN/256`, so search for `NNN/256` to find printed page NNN.
- `Blue_Book_Edition_13.raw.txt`, a second extract made with `pdftotext -raw`. Use
  it for **OBIS tables**: it keeps each label on the same line as its code.

The curated code list built from this document is
[../obis-codes.md](../obis-codes.md).

These notes summarise the document in our own words and say where to look. They
do not replace the standard.

## What this document is, and what it is not

- It is the **public excerpt**: by its own foreword, about 45% of the full Blue
  Book, and not enough to implement from. Its figure and table numbers differ from
  the full book.
- **Most class descriptions are cut short**: a paragraph and "see the complete
  Blue Book". The attribute and method tables are missing for Register, Profile
  generic, Push setup, Clock and others, and so are the **selective-access
  descriptors** of Profile generic.
- The **OBIS chapters (6 and 7) appear complete**. For net metering, they are the
  most useful part.
- It is Edition 13 (2019). The Green Book Ed. 11 in this library refers to Blue
  Book Ed. 15 (2021). Newer class versions may exist.
- **Extract warning:** in the layout extract (`.txt`), some OBIS tables have their
  labels shifted one row away from their codes. Read OBIS rows from the
  `.raw.txt` extract instead.

## Section map

Printed page numbers are taken from the table of contents.

| Clause | Topic | Page |
|---|---|---|
| 4.1 | Basic principles: referencing, data types, server model, logical device | 32 |
| 4.2 | Overview of all interface classes (class_id list) | 44 |
| 4.3 | Data (1), Register (3), Extended register (4), Demand register (5), Register activation (6), Profile generic (7), Compact data (62) | 49–56 |
| 4.4 | Association SN/LN (12/15), SAP assignment (17), Image transfer (18), Security setup (64), Push (40), Data protection (30) | 61–72 |
| 4.5 | Clock (8), Script table (9), Schedule (10), Special days (11), Activity calendar (20), Register monitor (21), Single action schedule (22), Disconnect control (70), Limiter (71) | 72–79 |
| 4.5.13 | **Modelling examples: tariffication and billing** | 81 |
| 4.6 | Payment metering: Account, Credit, Charge, Token gateway | 83 |
| 4.7–4.15 | Communication setup classes: local port, HDLC, modem, GPRS, LTE, M-Bus, TCP/IP, S-FSK, **PRIME**, **G3-PLC**, HS-PLC, ZigBee | 88–109 |
| 6.2 | Abstract objects (A = 0): billing history, clock, schedules, push, association, security, events, alarms, logs | 112–138 |
| 6.3 | Electricity objects: measurement algorithm, status, lists, thresholds | 139–145 |
| 7.2–7.3 | **OBIS structure and value groups A–F** | 167–173 |
| 7.4 | Abstract OBIS codes | 174 |
| 7.5 | **Electricity OBIS codes**: C, D, E, F codes, then general, list and profile objects | 180–196 |
| 7.6–7.8 | Heat cost allocators, thermal energy, gas | 197– |

## OBIS in brief (7.2–7.3)

An OBIS code has six value groups, written `A-B:C.D.E.F`:

| Group | Meaning |
|---|---|
| A | Medium. 0 = abstract (not media related), 1 = electricity, 7 = gas, and so on. |
| B | Channel: a measurement input or a communication channel. 0 = no channel. |
| C | The physical quantity (for electricity: active power import, voltage, current...). Depends on A. |
| D | The processing: instantaneous, time integral (energy), average, maximum... |
| E | Further classification. For energy and demand, the **tariff rate**: 0 = total, 1–63 = rates. |
| F | The **billing period**: 255 = not used (current values), 0–99 = historical periods. |

Manufacturer-specific ranges (7.2.2): B 128–199; C 128–199 and 240; D, E and F
128–254. A code with any group in these ranges is manufacturer-specific as a whole,
and its other groups do not carry their standard meaning.

## Electricity: the codes net metering depends on

### Value group C, direction and quadrant (Table 50, page 180)

The quadrants follow IEC 62053-23. Each quantity has a total code and three phase
codes: total C, then L1 = C+20, L2 = C+40, L3 = C+60.

| C (total / L1 / L2 / L3) | Quantity |
|---|---|
| 1 / 21 / 41 / 61 | Active power **import**, A+ (QI+QIV) |
| 2 / 22 / 42 / 62 | Active power **export**, A− (QII+QIII) |
| 3 / 23 / 43 / 63 | Reactive power + (QI+QII) |
| 4 / 24 / 44 / 64 | Reactive power − (QIII+QIV) |
| 5–8 / 25–28 / 45–48 / 65–68 | Reactive power per quadrant QI, QII, QIII, QIV |
| 9 / 29 / 49 / 69 | Apparent power + |
| 10 / 30 / 50 / 70 | Apparent power − |
| 13 / 33 / 53 / 73 | Power factor (import PF from C = 1 and 9, or export PF from C = 2 and 10) |
| **15** / 35 / 55 / 75 | Active power **absolute**: \|A+\| + \|A−\| |
| **16** / 36 / 56 / 76 | Active power **net**: \|A+\| − \|A−\| |
| 17–20 / 37–40 / 57–60 / 77–80 | Active power per quadrant QI–QIV |
| 84–87 | Export power factor (PF−), total and per phase |

For net metering:

- A prosumer meter must register **C = 1 and C = 2 separately**. C = 16 gives
  the net value. **C = 15 adds export to import**: a meter that bills from C = 15
  charges the customer for the energy they exported.
- The per-phase codes let the HES see whether a three-phase meter nets across
  phases or registers each phase. Which one the meter does is a vendor or
  companion-specification setting. The measurement-algorithm objects
  (1-b:0.11.x, page 141) cover harmonics and the DC part only, not phase netting.

### Value group D, processing (Table 51, page 182)

| D | Meaning | Use |
|---|---|---|
| 7 | Instantaneous value | Present import/export power (1.7.0 / 2.7.0) |
| **8** | Time integral 1: from the origin to now (current), or to the end of the period (historical) | **Cumulative energy registers**: 1.8.0 import, 2.8.0 export |
| 9 | Time integral 2: from the start of the current billing period | Energy in the billing period |
| 4, 5, 6 | Current average, last average, maximum (measurement period 1) | **Demand** and maximum demand (1.6.0 / 2.6.0) |
| **29** | Time integral 5: from the start of the current recording interval (recording period 1) | **Interval energy** in load profile 1 |
| 30 | Time integral 6: the same for recording period 2 | Interval energy in load profile 2 |
| 17, 18 | Time integrals 7 and 8: from the origin to the end of the last recording period | Register snapshot at the interval boundary |
| 31–46 | Under-limit, over-limit and missing thresholds, counters, durations | Power quality |

Read the D definitions in Table 51 and its notes (page 182). The notes match the
codes in this order: time integral 1 = D 8, 2 = 9, 3 = 10, 4 = 58, 5 = 29, 6 = 30,
7 = 17, 8 = 18, 9 = 19, 10 = 20.

### Value groups E and F (7.5.3–7.5.4, pages 185–190)

- **E = 0 is the total, E = 1–63 are tariff rates.** 1-0:1.8.1 is import in
  rate 1, and 1-0:2.8.0 is total export.
- **F = 255** means current, or not used. **F = 0–99** are historical billing
  periods, counted with the billing period counter VZ (6.2.2, page 113, Figure
  26). For a Profile generic that holds billing data, F above 100 selects the most
  recent periods (for example, F = 105 returns the five most recent), and F = 126
  returns everything available. Check Figure 26 in the PDF before you rely on
  these values.
- There are two billing-period schemes (for example monthly and daily). Each has
  its counter, the number of available periods and time stamps (1-b:0.1.0–0.1.5),
  and a length (1-b:0.8.6 for scheme 1, 1-b:0.8.7 for scheme 2). The load profile
  recording intervals are 1-b:0.8.4 and 1-b:0.8.5 (Table 57, page 191).

### Worked codes

| Code | Meaning |
|---|---|
| 1-0:1.8.0*255 | Active energy import, total, cumulative |
| 1-0:2.8.0*255 | Active energy export, total, cumulative |
| 1-0:1.8.1*255 … 1-0:1.8.n*255 | Import per tariff rate |
| 1-0:2.8.1*255 … | Export per tariff rate |
| 1-0:16.8.0*255 | Net active energy (import minus export) |
| 1-0:1.7.0*255 / 1-0:2.7.0*255 | Instantaneous import / export power |
| 1-0:1.29.0*255 / 1-0:2.29.0*255 | Import / export energy in the current recording interval |
| 1-0:21.8.0, 41.8.0, 61.8.0 | Import per phase L1, L2, L3 |
| 1-0:1.8.0*VZ | Import at the end of a historical billing period |

These codes follow from the value-group rules above. Before you hard-code one,
check it against the meter's object list (`Association LN`, attribute
`object_list`).

## Objects the HES reads or configures

All codes are from chapter 6. `b` is the channel and `e` the instance.

| Object | Class | OBIS | Use |
|---|---|---|---|
| Clock | 8 | 0-b:1.0.e.255 | Time sync. UNIX time is 0-b:1.1.e (page 115). |
| Association LN | 15 | 0-0:40.0.e.255 (e = 0 is the current association) | `object_list` lists every object the meter exposes, with access rights |
| Security setup | 64 | 0-0:43.0.e.255 | One per association. Invocation counters are Data objects nearby (6.2.34, page 128). |
| Push setup | 40 | 0-b:25.9.0.255 | What the meter pushes, where, and how (page 124) |
| Load profile, recording period 1 / 2 | 7 | 1-b:99.1.e / 1-b:99.2.e | Interval data: clock, status, A+ and A− (Table 60, page 195) |
| Billing profile, scheme 1 / 2 | 7 | 1-b:98.1.e / 1-b:98.2.e | Values captured at the end of each billing period |
| Power-quality profiles | 7 | 1-b:99.10.x (dips, swells, cuts), 99.11–99.14 | Voltage problems, which are common on PV-heavy feeders |
| Event log / power-failure log | 7 | a-b:99.98.e / 1-b:99.97.e | Events, including reverse energy and tampering (page 138) |
| Event code | 1, 3 or 4 | 0-b:96.11.e (e = 0–99) | The last event per category. **Event code values are not defined here**: they come from the companion specification or the vendor (page 134). |
| Disconnect control | 70 | 0-b:96.3.10.255 | Remote disconnect and reconnect |
| Activity calendar, Special days, Register activation, Script table | 20, 11, 6, 9 | 0-b:13.0.e, 0-b:11.0.e, 0-b:14.0.e, 0-b:10.0.100 | **TOU tariff** switching between rates (Figure 18, page 81) |
| Single action schedule and Script table for end of billing | 22, 9 | 0-b:15.0.0, 0-b:10.0.1 | **End of billing**: closes the period and captures the billing profile (Figure 19, page 82) |

## Modelling of tariffs and billing (4.5.13, page 81)

- **Tariffs:** the Activity calendar (with the Special days table) runs a Script
  table entry at each switch time. The script sets the `active_mask` of a Register
  activation object, which turns on the registers of one rate (for example the E =
  1 or E = 2 registers). The calendar has an active and a passive copy. The HES
  writes the passive one and sets an activation time, so a tariff change is
  scheduled, not immediate.
- **End of billing:** a Single action schedule fires the end-of-billing script. The
  script captures the billing profile (1-b:98.1.e), which copies the configured
  registers into a new buffer entry, and the billing period counter advances.
- For a prosumer, the billing profile must capture **both A+ and A− per rate**
  (1.8.x and 2.8.x). Otherwise the billing system cannot net per TOU period.

## Payment metering and export (4.6, page 85)

There is one Account object per supply. A site with micro-generation can have a
**second Account for exported energy**, reachable through the same association or
a different one. This is relevant if prepaid customers become prosumers.

## Not in this excerpt

The library now holds the full Ed. 12.1, which has the first four items below. See
[blue-book-ed12-1.md](blue-book-ed12-1.md). For event codes, see
[idis-package2-ip-profile.md](idis-package2-ip-profile.md).

- The attribute and method tables of each class. For a Register, the HES reads
  `value` with `scaler_unit` (value × 10^scaler, plus a unit enum). The Green Book,
  Figure 1, shows that shape.
- **Profile generic selective access**: the range descriptor (by clock value) and
  the entry descriptor (by row). The HES needs them to read load profiles
  incrementally. The excerpt only says that both exist.
- Push setup attributes (`push_object_list`, `send_destination_and_method`,
  `communication_window`, randomisation).
- The unit enumeration and the data-type details.
- **Event code values**, including reverse-energy and tamper codes. Those come from
  the companion specification (IDIS, or Tavanir's) or from the vendor.
