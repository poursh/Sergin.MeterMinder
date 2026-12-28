# Standard OBIS codes: reference for the HES

These are the standard OBIS codes an electricity Head-End System reads or
configures, with net metering in mind. The source is the DLMS UA Blue Book Ed. 13
public excerpt (DLMS UA 1000-1), chapters 6 and 7. The page numbers refer to that
excerpt (see [notes/blue-book-ed13-excerpt.md](notes/blue-book-ed13-excerpt.md)).
The descriptions are ours.

This is a **curated list, not the complete table**. Gas, water, heat and most
communication-media objects are left out. For anything not listed here, check
`sources/Blue_Book_Edition_13.raw.txt`, which keeps each label on the same line as
its code.

**A standard code says what an object means, not that a meter has it.** Always
read the meter's own object list (the Association LN `object_list` attribute)
before relying on a code, and check the companion specification or the vendor
documentation for what each object captures.

## Notation

- A code is written `A-B:C.D.E.F`. For example, `1-0:1.8.0.255` is active energy
  import, total.
- **A:** 0 = abstract (not tied to a medium), 1 = electricity.
- **B:** the channel. Use 0 unless the meter has several channels; `b` in a row
  means any channel.
- **E:** for energy and demand, the tariff rate (0 = total, 1–63 = rates). For
  other objects, the instance number; `e` in a row means any instance.
- **F:** 255 = not used or current value. 0–99 = a historical billing period,
  counted with the billing period counter (`VZ` = the most recent, `VZ-1` the one
  before). In a row, F = 255 is often written as a wildcard. Many tools omit F
  when it is 255.
- **IC:** the COSEM interface class (class_id) the object normally uses:
  1 Data, 3 Register, 4 Extended register, 5 Demand register, 7 Profile generic,
  8 Clock, 9 Script table, 15 Association LN, 20 Activity calendar, 22 Single
  action schedule, 40 Push setup, 64 Security setup, 70 Disconnect control.
- **Manufacturer-specific codes:** B 128–199; C 128–199 and 240; D, E or F
  128–254; and 0-b:96.50–99 / 1-b:96.50–99. Any code in these ranges belongs to
  the vendor (page 168).

## 1. Electricity measurement values (A = 1)

These codes are built from value group C (the quantity, Table 50, page 180) and
value group D (the processing, Table 51, page 182). The C codes for phases are
L1 = C + 20, L2 = C + 40, L3 = C + 60.

### Energy registers (IC 3)

| OBIS | Meaning |
|---|---|
| 1-0:1.8.0.255 | Active energy **import** (A+), total, cumulative |
| 1-0:1.8.**e**.255 | Active energy import in tariff rate e (1–63) |
| 1-0:2.8.0.255 | Active energy **export** (A−), total, cumulative |
| 1-0:2.8.**e**.255 | Active energy export in tariff rate e |
| 1-0:15.8.0.255 | Active energy **absolute**, \|A+\| + \|A−\|. Do not bill a prosumer from it. |
| 1-0:16.8.0.255 | Active energy **net**, \|A+\| − \|A−\| |
| 1-0:21.8.0 / 41.8.0 / 61.8.0 | Active energy import, phase L1 / L2 / L3 |
| 1-0:22.8.0 / 42.8.0 / 62.8.0 | Active energy export, phase L1 / L2 / L3 |
| 1-0:3.8.0 / 4.8.0 | Reactive energy + (QI+QII) / − (QIII+QIV) |
| 1-0:5.8.0 … 8.8.0 | Reactive energy in quadrant QI, QII, QIII, QIV |
| 1-0:9.8.0 / 10.8.0 | Apparent energy + / − |
| 1-0:1.9.0 / 2.9.0 | Import / export since the start of the current billing period (D = 9) |
| 1-0:1.8.0.**VZ** | Import at the end of historical billing period VZ (same for any code above) |

### Interval energy for load profiles (IC 3)

| OBIS | Meaning |
|---|---|
| 1-0:1.29.0.255 | Import energy in the current recording interval (recording period 1) |
| 1-0:2.29.0.255 | Export energy in the current recording interval (recording period 1) |
| 1-0:1.30.0 / 2.30.0 | The same for recording period 2 |
| 1-0:1.17.0 / 2.17.0 | Cumulative import / export at the end of the last interval (period 1) |

### Demand (IC 5 for the running average, IC 4 for maxima with their time stamp)

| OBIS | Meaning |
|---|---|
| 1-0:1.4.0 / 2.4.0 | Current average active power import / export (measurement period 1) |
| 1-0:1.5.0 / 2.5.0 | Last average active power import / export |
| 1-0:1.6.0 / 2.6.0 | Maximum demand import / export in the billing period, total |
| 1-0:1.6.**e** / 2.6.**e** | Maximum demand per tariff rate |

### Instantaneous values (IC 3)

| OBIS | Meaning |
|---|---|
| 1-0:1.7.0 / 2.7.0 | Active power import / export |
| 1-0:16.7.0 | Net active power (positive = import, negative = export) |
| 1-0:21.7.0, 41.7.0, 61.7.0 | Active power import per phase |
| 1-0:22.7.0, 42.7.0, 62.7.0 | Active power export per phase |
| 1-0:3.7.0 / 4.7.0 | Reactive power + / − |
| 1-0:32.7.0, 52.7.0, 72.7.0 | Voltage L1, L2, L3 |
| 1-0:31.7.0, 51.7.0, 71.7.0 | Current L1, L2, L3 |
| 1-0:91.7.0 | Neutral current |
| 1-0:13.7.0 | Power factor, total |
| 1-0:33.7.0, 53.7.0, 73.7.0 | Power factor L1, L2, L3 |
| 1-0:14.7.0 | Supply frequency |
| 1-0:124.7.0, 125.7.0, 126.7.0 | Line voltage L1–L2, L2–L3, L3–L1 |

## 2. Electricity settings and service entries (1-b:0.x, 1-b:96.x; Table 57, page 191)

| OBIS | IC | Meaning |
|---|---|---|
| 1-b:0.0.0 | 1 | Complete combined electricity ID |
| 1-b:0.0.1 … 0.0.9 | 1 | Electricity IDs 1–10 (free for the utility) |
| 1-b:0.1.0 | 1/3 | Billing period counter, scheme 1 |
| 1-b:0.1.1 | 1/3 | Number of billing periods available, scheme 1 |
| 1-b:0.1.2 | 1 | Time stamp of the most recent billing period, scheme 1 (F = VZ… for older ones) |
| 1-b:0.1.3 / 0.1.4 / 0.1.5 | 1/3 | The same three for billing scheme 2 |
| 1-b:0.2.0 | 1 | Active firmware identifier |
| 1-b:0.2.4 | 1 | Meter connection diagram ID |
| 1-b:0.2.8 | 1 | Active firmware signature |
| 1-b:0.3.0 / 0.3.3 | 3 | Active energy constant: metrology LED / pulse output |
| 1-b:0.4.2 / 0.4.5 | 3 | CT ratio, numerator / denominator |
| 1-b:0.4.3 / 0.4.6 | 3 | VT ratio, numerator / denominator |
| 1-b:0.4.4 / 0.4.7 | 3 | Overall transformer ratio, numerator / denominator |
| 1-b:0.6.0 / 0.6.1 / 0.6.3 | 3 | Nominal voltage / basic current / maximum current |
| 1-b:0.7.0 / 0.7.10 | 3 | Pulse input constant for active energy import / export |
| 1-b:0.8.0 | 3 | Measurement period 1 (demand averaging) |
| 1-b:0.8.4 / 0.8.5 | 3 | **Recording interval 1 / 2** (the load profile capture period) |
| 1-b:0.8.6 / 0.8.7 | 3 | Billing period length, scheme 1 / 2 |
| 1-b:0.9.0 | 3 | Time since the last end of billing period |
| 1-b:0.9.6 / 0.9.7 | 1 | Time / date of the last reset (end of billing) |
| 1-b:0.11.1 … 0.11.7 | 1 | Measurement algorithm for active/reactive/apparent power and energy, and PF |
| 1-0:96.1.0 … 96.1.9 | 1 | Metering point IDs 1–10 |
| 1-b:96.5.0 … 96.5.4 | 1 | Internal operating status: global, status words 1–4 |
| 1-0:96.10.0 / 96.10.1 / 96.10.2 | 1 | Status: missing voltage / missing current / current without voltage |
| 1-b:97.97.e | 1 | Error register |

## 3. Electricity profiles and lists (IC 7; Tables 59–60, page 195)

| OBIS | Meaning |
|---|---|
| 1-b:99.1.e | **Load profile, recording period 1** (usually the main interval profile) |
| 1-b:99.2.e | Load profile, recording period 2 (often daily) |
| 1-b:98.1.e | **Billing values**, scheme 1: captured at each end of billing |
| 1-b:98.2.e | Billing values, scheme 2 |
| 1-b:99.10.1 / 10.2 / 10.3 | Voltage dips / swells / cuts profile |
| 1-b:99.11.n / 99.12.n | Voltage / current harmonic profile |
| 1-b:99.13.0 | Voltage unbalance profile |
| 1-b:99.14.0 | Power quality profile |
| 1-b:99.97.e | Power failure event log |
| 1-b:99.98.e | Event log (electricity) |
| 1-b:99.99.e | Certification data log |

## 4. Abstract identification, time and status (A = 0; Table 45, pages 174–177)

| OBIS | IC | Meaning |
|---|---|---|
| 0-b:96.1.0 … 96.1.9 | 1 | Device ID 1 (manufacturing number) to device ID 10 |
| 0-0:96.1.10 | 1 | Metering point ID |
| 0-0:42.0.0 | 1 | COSEM logical device name |
| 0-b:0.2.0 / 0.2.1 / 0.2.8 | 1 | Active firmware identifier / version / signature |
| 0-b:0.1.0 / 0.1.2 | 1/3 | Billing period counter / time stamp (abstract form) |
| 0-b:0.9.1 / 0.9.2 | 1 | Local time / local date |
| 0-b:96.2.0 / 96.2.1 | 1/3 | Number / date of configuration changes |
| 0-b:96.2.5 | 1 | Date of last calibration |
| 0-b:96.2.7 | 1 | Activation date of the passive calendar |
| 0-b:96.2.12 | 1 | Date of the last clock setting |
| 0-b:96.2.13 | 1 | Date of the last firmware activation |
| 0-b:96.3.0 … 96.3.4 | 1 | Input/output control signal states |
| 0-b:96.3.10 | 70 | **Disconnect control** |
| 0-b:96.5.0 … 96.5.4 | 1 | Internal operating status |
| 0-b:96.6.0 / 96.6.3 | 3 | Battery use time / battery voltage |
| 0-0:96.7.0 … 96.7.3 | 3 | Number of power failures: all phases, L1, L2, L3 |
| 0-0:96.7.21 | 3 | Number of power failures in any phase |
| 0-0:96.7.5 … 96.7.9 | 3 | Number of long power failures (all, L1, L2, L3, any) |
| 0-0:96.7.10 … 96.7.14 | 3 | Time of the last power failure (all, L1, L2, L3, any) |
| 0-0:96.7.15 … 96.7.19 | 3 | Duration of the last long power failure (all, L1, L2, L3, any) |
| 0-0:96.7.20 | 3 | Threshold for a long power failure |
| 0-b:96.8.0 / 96.8.e | 3 | Operating time, total / per tariff rate |
| 0-b:96.9.0 | 3 | Ambient temperature |
| 0-b:96.10.1 … 96.10.10 | 1 | Status registers 1–10 |
| 0-b:96.11.0 … 96.11.99 | 1/3/4 | **Event code objects** (last event per category; values come from the companion spec or the vendor; [IDIS codes](notes/idis-package2-ip-profile.md#event-codes-table-47-pages-105115)) |
| 0-b:96.12.1 / 96.12.5 | 1 | Number of connections / GSM field strength |
| 0-b:96.12.6 | 1 | Telephone number or communication address |
| 0-b:96.13.0 / 96.13.1 | 1 | Consumer message (local port / display) |
| 0-b:96.14.0 … 96.14.15 | 1 | Currently active tariff |
| 0-b:96.15.0 … 96.15.99 | 3 | Event counters |
| 0-b:96.20.**e** | 1/3 | Tamper events, in groups of five E values: counter, time stamp, duration, cumulative duration, reserved. E = 0 meter cover, 5 terminal cover, 10 tilt, 15 strong DC magnetic field, 20 supply switch or valve, 25 metrology, 30 communication. |
| 0-b:97.97.0 … 97.97.9 | 1 | Error registers 1–10 |
| 0-b:97.98.0 … 97.98.9 | 1 | Alarm registers 1–10 ([IDIS bits](notes/idis-package2-ip-profile.md#alarms-732-pages-5661)) |
| 0-b:97.98.10 … 97.98.19 | 1 | Alarm filters 1–10 |
| 0-b:97.98.20 … 97.98.29 | 1 | Alarm descriptors 1–10 |

## 5. Abstract control objects (chapter 6.2, pages 115–119)

| OBIS | IC | Meaning |
|---|---|---|
| 0-b:1.0.e | 8 | **Clock** |
| 0-b:1.1.e | 1 | UNIX time (seconds since 1970-01-01) |
| 0-b:1.2.e | 1 | High-resolution time (microseconds) |
| 0-b:10.0.1 | 9 | Script table: maximum-demand reset / **end of billing period** |
| 0-b:10.0.100 | 9 | Script table: **tariffication** (rate switching) |
| 0-b:10.0.106 | 9 | Script table: disconnect control |
| 0-b:10.0.107 | 9 | Script table: firmware image activation |
| 0-b:10.0.108 | 9 | Script table: push |
| 0-b:10.0.109 | 9 | Script table: load profile control |
| 0-b:11.0.e | 11 | Special days table (holidays) |
| 0-b:12.0.e | 10 | Schedule |
| 0-b:13.0.e | 20 | **Activity calendar** (TOU seasons, weeks, days) |
| 0-b:14.0.e | 6 | Register activation (which tariff registers are active) |
| 0-b:15.0.0 | 22 | Single action schedule: end of billing |
| 0-b:15.0.1 | 22 | Single action schedule: disconnect control |
| 0-b:15.0.2 | 22 | Single action schedule: firmware image activation |
| 0-b:15.0.4 | 22 | Single action schedule: push |
| 0-b:16.0.e | 21 | Register monitor (thresholds on a register) |
| 0-b:16.1.0 … 16.1.9 | 21 | Alarm monitor |
| 0-b:16.2.e | 65 | Parameter monitor |
| 0-b:17.0.e | 71 | Limiter (load limitation) |
| 0-b:19.0–9.0 | 111 | Account (payment metering) |

The single action schedule for end of billing is `0-b:15.0.0`. The end-of-billing
script table is `0-b:10.0.1`. Together they close the billing period and capture
the billing profile `1-b:98.1.e` (Figure 19, page 82).

## 6. Abstract communication, security and firmware (chapter 6.2, pages 120–129)

| OBIS | IC | Meaning |
|---|---|---|
| 0-0:40.0.0 | 15 (12 for SN) | Current association |
| 0-0:40.0.e | 15 | Association instance e (public client, management client, and so on) |
| 0-0:41.0.0 | 17 | SAP assignment of the physical device |
| 0-0:43.0.e | 64 | **Security setup**, one per association |
| 0-b:43.1.e | 1 | **Invocation counter** for channel b |
| 0-0:43.2.e | 30 | Data protection |
| 0-0:44.0.e | 18 | **Image transfer** (firmware upgrade) |
| 0-0:44.1.e | 122 | Function control |
| 0-b:44.2.e | 124 | Communication port protection |
| 0-b:25.9.0 | 40 | **Push setup** |
| 0-b:25.0.0 | 41 | TCP-UDP setup |
| 0-b:25.1.0 | 42 | IPv4 setup |
| 0-b:25.7.0 | 48 | IPv6 setup |
| 0-b:25.2.0 | 43 | MAC address setup |
| 0-b:25.3.0 | 44 | PPP setup |
| 0-b:25.4.0 | 45 | GPRS modem setup |
| 0-b:25.6.0 | 47 | GSM diagnostic |
| 0-b:25.10.0 | 100 | NTP setup |
| 0-b:25.11.0 | 151 | LTE monitoring |
| 0-b:20.0.0 / 20.0.1 | 19 | IEC local port setup: optical / electrical |
| 0-b:22.0.0 | 23 | IEC HDLC setup |
| 0-b:26.0.0 … 26.6.0 | 50–56 | S-FSK PLC setup objects |
| 0-b:29.0.0 / 29.1.0 | 90 / 91 | G3-PLC MAC counters / MAC setup |
| 0-b:24.1.0 | 72 | M-Bus client (gas or water meter attached to the electricity meter) |

## 7. Abstract profiles (IC 7; Table 49, page 179)

| OBIS | Meaning |
|---|---|
| 0-b:99.1.e / 99.2.e | Load profile, recording period 1 / 2 (when it holds non-electricity data too) |
| 0-b:99.98.e | Event log (standard event log, fraud log, power-quality log... the companion spec assigns each e) |
| 0-b:98.1.e | Data of billing period, abstract form |
| 0-b:99.12.e | Connection profile |
| 0-b:99.13.e | GSM diagnostic profile |
| 0-b:99.16.e | Parameter monitor log |
| 0-b:99.18.e | LTE monitoring profile |

## 8. Minimum set for a net-metering prosumer

A starting point for the HES read plan of a bidirectional meter. Confirm each item
against the meter's object list and the companion specification.

| Purpose | Objects |
|---|---|
| Identity and configuration | 0-0:96.1.0 (serial), 0-0:0.2.0 / 1-0:0.2.0 (firmware), 0-0:40.0.0 (`object_list`), 1-0:0.4.x (CT/VT ratios) |
| Billing registers | 1-0:1.8.0, 1-0:2.8.0, and per rate 1-0:1.8.e, 1-0:2.8.e. Check that 1-0:15.8.0 is not the billed register. |
| Billing history | 1-0:98.1.0 (billing profile), 1-0:0.1.0 (billing period counter), 1-0:0.8.6 (billing period length) |
| Interval data | 1-0:99.1.0 (load profile) with 1-0:1.29.0 and 1-0:2.29.0 as capture objects, and 1-0:0.8.4 (recording interval) |
| Demand | 1-0:1.6.0 and 1-0:2.6.0, per rate if billed |
| Tariff | 0-0:13.0.0 (activity calendar), 0-0:96.14.0 (active tariff), 0-0:11.0.0 (special days) |
| Events and alarms | 0-0:99.98.e (event logs), 0-0:96.11.e (event codes), 0-0:97.98.0 (alarm register), 0-0:96.20.e (tamper) |
| Power quality on PV feeders | 1-0:32.7.0 / 52.7.0 / 72.7.0 (voltage), 1-0:99.10.2 (swells), 0-0:96.7.x (power failures) |
| Time and security | 0-0:1.0.0 (clock), 0-0:43.0.e (security setup), 0-b:43.1.e (invocation counter) |
| Push | 0-0:25.9.0 (push setup), 0-0:15.0.4 (push schedule) |
| Supply control | 0-0:96.3.10 (disconnect control) |
