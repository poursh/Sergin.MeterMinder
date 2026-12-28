# AMI and net-metering domain library

This folder is the reference library for metering work in MeterMinder, and the
first place the `ami-net-metering-expert` agent
(`.claude/agents/ami-net-metering-expert.md`) looks.

## Layout

| Path | Committed | Holds |
|---|---|---|
| `README.md` | yes | This index and the product scope |
| [`obis-codes.md`](obis-codes.md) | yes | Curated list of standard OBIS codes for an electricity HES, with a minimum read set for net metering |
| `notes/` | yes | Our own summaries of each source, with clause and page references |
| `sources/` | **no** (gitignored) | Licensed originals and their text extracts |

**Never commit a licensed document.** `sources/` is in `.gitignore` for that
reason. A source that may be shared (our own specifications, a public regulation,
anonymised sample data) can go in a committed folder instead. Add one when it is
needed.

Each person keeps their own copy of the licensed files in `sources/`. A fresh
clone has the notes but not the originals.

### Text extracts
Our tools cannot render PDF pages here, so each PDF in `sources/` has a `.txt`
twin with the same name, made with `pdftotext -layout` and converted to UTF-8.
Read and Grep work on the `.txt`. Page footers hold the printed page number as
`NNN/<total>`, so search for that string to find a page. Tables come out roughly
aligned. Check the PDF when a table cell matters.

To add a PDF from Git Bash:

```bash
cp <file>.pdf docs/domain/ami/sources/
pdftotext -layout docs/domain/ami/sources/<file>.pdf - | iconv -f WINDOWS-1252 -t UTF-8 > docs/domain/ami/sources/<file>.txt
```

Then write `notes/<short-name>.md` and add a row to the index below.

`-layout` keeps the page layout, which suits prose. In tables it can shift a label
one row away from its value. For a document with many tables, also make a
`<file>.raw.txt` with `pdftotext -raw`, which keeps each label on the same line as
its value. Both Blue Books and the IDIS profile have both.

## Index of sources

| Source | Edition | Covers | Notes | In `sources/` |
|---|---|---|---|---|
| DLMS UA Green Book, *DLMS/COSEM Architecture and Protocols* (DLMS UA 1000-2) | Ed. 11 V1.0, 2021-12-21 | Application layer, security, encodings, communication profiles (HDLC, IP, CoAP, S-FSK PLC, M-Bus, LPWAN, Wi-SUN) | [green-book-ed11.md](notes/green-book-ed11.md) | `Green-Book-Ed-11-V1-0.pdf` / `.txt` |
| DLMS UA Blue Book, *COSEM Interface Classes and OBIS* (DLMS UA 1000-1), **public excerpt** (about 45%) | Ed. 13, 2019-05-08 | OBIS value groups and electricity codes (import/export, net, absolute, per phase, tariff rates, billing periods), abstract objects, profiles, tariff and billing model. Class attribute tables are mostly left out. | [blue-book-ed13-excerpt.md](notes/blue-book-ed13-excerpt.md) | `Blue_Book_Edition_13.pdf` / `.txt` / `.raw.txt` |
| DLMS UA Blue Book, *COSEM Interface Classes and OBIS* (DLMS UA 1000-1), **full book** | Ed. 12.1, 2015-12-21 | Attribute and method tables of every class, Profile generic selective access, Push setup, Image transfer, Security setup, unit table. Older than the Ed. 13 excerpt. | [blue-book-ed12-1.md](notes/blue-book-ed12-1.md) | `blue-book-ed12.1.pdf` / `.txt` / `.raw.txt` |
| IDIS Association, *IDIS Package 2 IP Profile* (IDIS-S02-001) | Ed. 2.0, 2014-09-03 | European companion specification for IP meters: system title, clients, push, alarm bits and handshake, event codes, load profile status, clock and key rules. Our FID2 standard follows the same scheme. | [idis-package2-ip-profile.md](notes/idis-package2-ip-profile.md) | `IDIS-S02-001 E2.0 IDIS Pack2 IP profile 140903.pdf` / `.txt` / `.raw.txt` |
| DLMS UA Blue Book Ed. 17 Parts 1 and 2, and Green Book Ed. 12: free **excerpts** (front matter only) | 2025 | Current edition structure, tables of contents, change lists since our copies, common data types | [dlms-2025-excerpts.md](notes/dlms-2025-excerpts.md) | `dlms-blue-book-ed17-part1-excerpt/`, `dlms-blue-book-ed17-part2-excerpt/`, `dlms-green-book-ed12-excerpt/` |
| IS 15959:2011, India's DLMS/COSEM companion specification | 2011 | A complete public companion specification: clients and access rights, import/export (category B) profiles, scaler profiles, numbered event codes (including CT reverse) | [is-15959-2011.md](notes/is-15959-2011.md) | `bis-is-15959-2011/` |
| HEDNO ND/373, Greek DSO specification for smart three-phase LV meters | Rev. 2021-02-03 | Real utility requirements for bidirectional meters: per-direction tariff registers, 5–60 minute import/export profiles, events, DLMS suite 0 | [hedno-nd-373.md](notes/hedno-nd-373.md) | `hedno-nd-373-smart-3ph-meter/` |
| IRENA, *Innovation landscape brief: Net billing schemes* | 2019 | Net metering compared with FiT and net billing, valuation methods, what each needs from AMI | [irena-net-billing-2019.md](notes/irena-net-billing-2019.md) | `irena-net-billing-2019/` |
| SATBA, *Renewable energy investment in Iran*, and a Barghnews item on the guaranteed-purchase directive | 2024 | Iran's guaranteed-purchase terms (20 years, up to 1 MW and twice the contracted demand), routes to market; what is still missing for Iran | [iran-renewables.md](notes/iran-renewables.md) | `irrea-renewable-investment-iran-2024/`, `barghnews-guaranteed-purchase-directive/` |

What MeterMinder can do with the last two full documents (Blue Book Ed. 12.1 and IDIS
Package 2), checked against the code: [idis-opportunities.md](idis-opportunities.md).

### Fetching the public sources on a fresh clone

The licensed Green Book Ed. 11, Blue Book Ed. 13 and Ed. 12.1, and IDIS Package 2
copies came from the team. Every other source is public and can be downloaded again from the URL in its note.
Save each one in its own folder under `sources/`, then make its `.txt` and
`.raw.txt` as described above.

## Still needed

Most important first:

1. **FAHAM FID2 specifications**: the Package 1 interoperability specification
   (MI2-SI2 Rev 2.0), Annex 13 (object list) and Annex 12 (event list). They are not
   published online, but the team has them: the
   [device simulator design](../../superpowers/specs/2026-12-02-device-simulator-and-connector-design.md)
   was written from them. Put a copy in `sources/`. See
   [iran-renewables.md](notes/iran-renewables.md).
2. **IDIS Package 2 object model (P2-OBJ Ed. 2.0)**: data types, defaults, access
   rights and the content of each push. The IP profile that we have refers to it on
   most pages. IDIS asks for registration. Package 3 is the newer generation.
3. **Iran's current rules for small generators**: SATBA's guaranteed-purchase
   instruction and tariff table (satba.gov.ir cannot be reached from outside
   Iran), and the distribution companies' connection and billing procedure.
4. **Full DLMS UA Blue Book Ed. 18 (Parts 1 and 2) and Green Book Ed. 12**: sold by
   DLMS UA, and free to members. Ed. 12.1 covers what the HES needs to read profiles
   and receive pushes. The newer book is needed for newer class versions, such as
   Disconnect control version 1 (which our FID2 object list reports) and NTP setup.
5. **Meter vendor documentation**: object lists, summation-mode settings, event
   codes and firmware notes for each model in use.
6. **Sample data**: anonymised register reads, load profiles and event logs from
   prosumer meters, including faulty cases.
7. Optional: **IS 15959 Part 2 (2016, smart meters)**. It exists only on
   unofficial copy sites today.

## Product scope (to be filled in)

The agent needs these decisions. Fill them in when they are made.

- Target markets and regulators:
- Meter types (single-phase, three-phase, CT-rated) and vendors:
- Protocols and communication profiles (DLMS/COSEM over HDLC, TCP, PLC...):
- Net-metering schemes to support (net metering, net billing, feed-in) and the
  netting interval:
- Data the HES must collect for prosumers (registers, profile channels, capture
  period, events):
- Responsibility split between the HES and the MDMS/billing system:
