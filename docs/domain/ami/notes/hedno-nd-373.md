# HEDNO ND/373: Greek specification for smart three-phase LV meters

*Technical specification HEDNO ND/373, Rev. 03.02.2021: "Smart" electronic three
phase L.V. meters*. HEDNO (DEDDIE) is the Greek distribution system operator.
20 pages.

- Source: https://www.deddie.gr/wp-content/uploads/2025/04/nd-373-rev-03022021-technical-specification-of-smart-three-phase-low-voltage-meters.pdf,
  downloaded 2026-11-30.
- Files: `../sources/hedno-nd-373-smart-3ph-meter/` (`.pdf`, `.txt`, `.raw.txt`).
  Requirements are numbered (for example "55." or "111."); cite them by number.

## Why it is useful

It is a short, real **procurement specification from a European DSO whose
customers include prosumers**. It shows what a utility actually demands of a
bidirectional meter, at requirement level. It does not list OBIS codes; it refers
to the Blue Book and to DLMS/COSEM conformance certification.

## Requirements relevant to net metering

- **Measured quantities:** incoming and outgoing active energy, incoming and
  outgoing reactive energy, and the direction of energy flow.
- **Registers (55–56):** at least **six tariff zones, each with an incoming and an
  outgoing energy register**. Energy is recorded **by direction, per element**
  (per phase).
- **Historical registers:** at least the four most recent billing values (energy
  and power), shown on the display.
- **Tariffs (64–67):** zones set by parameterisation and switched by an internal
  calendar time switch.
- **Load profiles (111–113):**
  - Quantities: incoming and outgoing active energy, average incoming and outgoing
    active power, incoming and outgoing reactive energy, and average voltages and
    currents.
  - The integration period can be set to **5, 10, 15, 20, 30 or 60 minutes**.
  - At 15 minutes, the meter must keep **at least 60 days**.
  - Each profile entry carries the code of any critical event in that period.
- **Events (115–118):** tamper events are logged with time of appearance and
  disappearance. Tamper, power-quality and operational events are held in two
  OBIS objects, one for active and one for historical events.
- **Protocol (95–98):** DLMS/COSEM over EN/IEC 62056, **security suite 0**, and
  DLMS UA conformance certification.

## How to use it

Use it as a checklist when we write our own meter requirements, or when we review
a vendor's meter for prosumer sites. The "per element, per direction" register
rule and the 5–60 minute profile range are good defaults.
