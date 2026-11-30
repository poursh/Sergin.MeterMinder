# DLMS UA 2025 excerpts: Blue Book Ed. 17 (Parts 1 and 2) and Green Book Ed. 12

Downloaded on 2026-11-30 from DLMS UA's own site. All three are free excerpts:

| Document | Date | Excerpt covers | Full length | Source |
|---|---|---|---|---|
| Blue Book Ed. 17 **Part 1**: OBIS codes (DLMS UA 1000-1 Part 1) | 2025-02-28 | Pages 1–18 | 117 pages | https://www.dlms.com/wp-content/uploads/2025/06/Excerpts-DLMS-Blue-Book-Ed-17-part-1-V1.0.pdf |
| Blue Book Ed. 17 **Part 2**: COSEM interface classes (DLMS UA 1000-1 Part 2) | 2025-02-28 | Pages 1–49 | 735 pages | https://www.dlms.com/wp-content/uploads/2025/06/Excerpts-DLMS-Blue-Book-Ed-17-part-2-V1.0.pdf |
| Green Book Ed. 12 (DLMS UA 1000-2) | 2025-05-28 | Pages 1–50 | 633 pages | https://www.dlms.com/wp-content/uploads/2025/06/Excerpts-DLMS-Green-Book-Ed-12-v1.0.pdf |

Files are in `../sources/dlms-blue-book-ed17-part1-excerpt/`,
`../sources/dlms-blue-book-ed17-part2-excerpt/` and
`../sources/dlms-green-book-ed12-excerpt/`, each with a `.txt` and a `.raw.txt`
extract. The PDFs carry permission restrictions, but text extraction still works.

## What they are good for

These excerpts hold only the front matter: contents, foreword, change lists,
scope, references and definitions. They add **no class attribute tables and no
OBIS tables** beyond what the Ed. 13 excerpt already gives. Use them for:

1. **The current editions.** In 2025 the Blue Book split into two parts: Part 1
   for OBIS codes and Part 2 for interface classes. In November 2026, the DLMS UA
   site lists **Blue Book Ed. 18** (Parts 1 and 2, dated 2026-02-27) and **Green
   Book Ed. 12** as current. These are the editions to buy.
2. **The tables of contents.** Use them to find a clause in the full edition. For
   example, in Part 2, Profile generic is 4.3.6 on page 80, the Push interface
   class 4.4.8 on page 138, and Security setup 4.4.7 on page 132.
3. **What changed since the Ed. 13 and Ed. 11 copies we hold** (below).
4. **Common data types and data formats** (Part 2, 4.1.5–4.1.6, pages 47–54),
   which fall inside the excerpt.

## Changes relevant to us

From each document's "List of main technical changes". Earlier editions' lists
are in the full books only.

**Blue Book Ed. 17 Part 1 (OBIS)**
- An extended range of D values for averages, minima and maxima over periods 1–3
  (7.1.3.3), and a new harmonics entry (7.1.5.5).
- A clarification of "any current" and "any voltage" (7.1.3.4).
- The table of contents shows **DC electricity, A = 2** (clause 7.2, pages 47–57).
  It is not in Ed. 13. This may matter if we ever meter the DC side of PV or
  batteries.

**Blue Book Ed. 17 Part 2 (interface classes)**
- Profile generic: the minimum of `profile_entries` is now 0 (4.3.6.2.1, 4.3.6.2.8).
- Compact data: Table 9 gains "last confirmed entry" (4.3.10.2.3).
- The **Push interface class** text was rewritten for clarity, with no version
  change (4.4.8).
- **Disconnect control** is now **version 2**, supporting a metrologically
  relevant remote display (4.5.8).
- A new **Attestation** class (4.20), with its OBIS code (6.2.36).
- Corrected D values (3, 4, 5) for the G3-PLC hybrid objects (6.2.28).

**Green Book Ed. 12**
- Clarification of the unsolicited DataNotification (9.1.4.4.3).
- Attestation certificates and infrastructure (9.2.8), and a new chapter on
  attestation and commissioning (16).

## What we still need

The full Blue Book Ed. 18 (both parts) and Green Book Ed. 12. DLMS UA sells them,
and members get them free. The site also offers free excerpts through a request
form; we did not fill it in, because it asks for personal details.
