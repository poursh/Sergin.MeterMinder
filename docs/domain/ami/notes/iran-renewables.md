# Iran: renewable purchase rules and smart metering (sources found so far)

The official sources are thin. This note records what was found on 2026-11-30,
how reliable each item is, and what is still missing.

## Sources in the library

| Source | What it is | Files |
|---|---|---|
| SATBA, *Renewable energy investment in Iran* (published on irec.irrea.ir, December 2024), 22 pages | SATBA's own English presentation of investment models and guaranteed-purchase terms | `../sources/irrea-renewable-investment-iran-2024/` |
| Barghnews, news item 61911 (Persian) | The power industry's news site, reporting the Minister of Energy's letter to SATBA that announces new guaranteed-purchase rules and rates for renewables up to 10 MW | `../sources/barghnews-guaranteed-purchase-directive/` (`.html`, `.txt`) |

**satba.gov.ir refused connections from here**, so the official tariff page could
not be fetched. Someone inside Iran should save it.

## What the SATBA document says (reliable, official, but a summary)

- **Guaranteed purchase:** a plant may be **up to 1 MW, and at most twice the
  customer's contracted maximum demand**. The contract runs **20 years**. The base
  tariff is adjusted each year from the start of operation, by the euro exchange
  rate and domestic inflation.
- **Rooftop solar** is one of the technologies eligible for guaranteed purchase.
- The document has a table of base purchase prices in rials by technology and
  size (solar: 20 kW or less, and 20 kW to 1 MW). **The text extract scrambles the
  table**, so read the prices on the PDF page itself before using them. They are
  also only a snapshot of the date of the document.
- **Other routes to market:** auctions (20–25-year contracts with a price cap in
  US cents), the **green board of the Iran Energy Exchange** (physical power or
  renewable certificates), buy-back for industries, supply to cryptocurrency
  mining, and exports.

## What the Barghnews item says (official announcement, no figures)

- The Minister of Energy has sent SATBA new rules and guaranteed-purchase rates
  for solar, wind, biomass, turbo-expander and waste-heat plants **up to 10 MW**.
  The legal basis cited is Article 61 of the Law on Reforming the Energy
  Consumption Pattern and its regulation.
- A holder of a guaranteed-purchase contract may amend it **once**, to sell on the
  green board of the Energy Exchange for the rest of the contract term.
- The item does not include the rates themselves.

## What the industry blogs say (unverified, conflicting; not saved)

Searches found household-solar guides stating that:

- A **bidirectional meter** records the energy the plant exports.
- The distribution company reads it **monthly** and sends the reading to SATBA,
  which pays the owner.
- Plants up to 200 kW are permitted by the distribution companies, and larger ones
  by SATBA.

The sources disagree on the household size limit (100 kW or 200 kW) and on the
rates. Treat these points as leads, not facts.

## What this means for the HES (provisional)

- The Iranian model looks like **gross or export metering under a guaranteed
  purchase (FiT-like) contract**, not retail net metering: SATBA pays for exported
  energy at its own tariff, and consumption is billed separately by the
  distribution company.
- So for Iranian prosumers, the **export register (2.8.0) and its monthly reading
  are billing data for a second party (SATBA)**, alongside import (1.8.x) for the
  distribution company.
- This must be confirmed against the official SATBA instruction (دستورالعمل) and
  the distribution company's procedure.

## FAHAM (Iran's national smart metering programme)

- Background only: Wikipedia, *National smart metering program (Iran)*. FAHAM
  phases 1 and 2 are run under the Ministry of Energy, with meters tested by the
  EPIL smart meter laboratory against the FAHAM requirements.
- Vendors describe FAHAM meters as using **DLMS** over PLC to a data concentrator,
  and **GPRS** from the concentrator to the head end.
- **The FAHAM technical specifications themselves were not found publicly.** They
  are the most important missing document for an Iranian deployment.
- The team has the FID2 Package 1 set (see
  [the simulator design](../../../superpowers/specs/2026-12-02-device-simulator-and-connector-design.md)),
  but no copy is in this library. FID2 follows the scheme of
  [IDIS Package 2](idis-package2-ip-profile.md), which is.

## Still to obtain (someone in Iran, or through Tavanir or SATBA contacts)

1. The FAHAM meter and DCU technical specifications (the DLMS companion
   specification: object list, profiles, events).
2. SATBA's current guaranteed-purchase instruction and its tariff table.
3. The distribution companies' procedure for connecting and billing small
   generators: meter type, reading cycle and data sent to SATBA.
