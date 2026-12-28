# DLMS UA Green Book, Edition 11: notes for the HES

Source: *DLMS/COSEM Architecture and Protocols*, DLMS UA 1000-2 Ed. 11 V1.0,
21 December 2021, 614 pages. © DLMS User Association.

The licensed original and a text extract are in `../sources/` (gitignored, never
committed):

- `Green-Book-Ed-11-V1-0.pdf`, the original.
- `Green-Book-Ed-11-V1-0.txt`, a full-text extract for Grep and Read. Each page
  ends with a footer that holds the printed page number, `NNN/614`. To find
  printed page 278, search the text for `278/614`.

These notes summarise the document in our own words and say where to look. They
do not replace the standard. Before you implement a rule, read the clause.

## What this book is, and what it is not

DLMS/COSEM has three steps: **modelling**, **messaging** and **transporting**.

- **Modelling** is in the **Blue Book** (DLMS UA 1000-1, *COSEM interface classes
  and the OBIS identification system*). It defines the interface classes
  (Register, Extended register, Demand register, Profile generic, Clock, Push
  setup, Security setup, Association LN...) and the OBIS codes. The library has
  only the **public excerpt of Blue Book Ed. 13**
  ([blue-book-ed13-excerpt.md](blue-book-ed13-excerpt.md)): it has the OBIS codes
  but not most of the class attribute tables. Net-metering registers (1.8.0
  import, 2.8.0 export...) and load-profile objects are defined there, not here.
- **Messaging and transporting** are in this book. It defines the application
  layer (associations, GET/SET/ACTION, push, security), the encodings, and the
  communication profiles that carry the messages over HDLC, TCP/UDP, CoAP, PLC,
  M-Bus, LPWAN and Wi-SUN.

For net metering, this book tells the HES how to read the import and export
registers and profiles securely and efficiently. The Blue Book tells it which
objects to read.

## Section map

Printed page numbers are taken from the table of contents.

| Clause | Topic | Page |
|---|---|---|
| 4 | Information exchange: client/server model, addressing, associations, messaging patterns, third parties, profiles | 45 |
| 4.3 | Naming and addressing, SAPs (Table 1), system title | 46–48 |
| 4.5 | Application associations | 49 |
| 4.6 | Messaging patterns (request/response, push) | 51 |
| 4.7 | Data exchange between third parties and servers | 52 |
| 5 | Physical layer for connection-oriented asynchronous exchange (modem/PSTN) | 59 |
| 6 | Direct local connection (optical port, IEC 62056-21 mode E to HDLC) | 74 |
| 7.2 | TCP and UDP transport layers (wrapper) | 78 |
| 7.3 | CoAP transport layer | 103 |
| 8 | HDLC data link layer, addressing (Tables 13–14), FCS | 151 |
| 9.1 | Application layer features: services, selective access, conformance, PDU size | 194 |
| 9.2 | Information security: authentication, suites, keys, certificates, ciphered APDUs | 204 |
| 9.3 | Application layer service specification (GET, SET, ACTION, ACCESS, DataNotification, EventNotification, SN services) | 262 |
| 9.4 | Application layer protocol: AA establishment, block transfer, GBT, exceptions | 304 |
| 9.5 / 9.6 | ASN.1 abstract syntax of the PDUs, and their XML schema | 370 / 384 |
| 10.2 | HDLC 3-layer profile | 408 |
| 10.3 | TCP-UDP/IP profile (COSEM_on_IP) | 415 |
| 10.4 | CoAP profile | 422 |
| 10.5 | S-FSK PLC profile | 429 |
| 10.6 | Wired and wireless M-Bus profile | 456 |
| 10.7 | SMS short wrapper | 480 |
| 10.8 | LPWAN profile (SCHC) | 481 |
| 10.9 | Wi-SUN profile | 485 |
| 10.10 | Gateway protocol | 493 |
| 11–12 | AARQ/AARE encoding examples, unciphered and ciphered | 497 / 511 |
| 14.1 | GET/SET encoding examples | 531 |
| 14.3 | Compact-array encoding, including a Profile generic buffer | 549 |
| 14.4 | Profile generic buffer encodings: normal, null-data, compact-array, delta | 555 |
| 15 | GET, DataNotification and ACCESS over LoRaWAN | 569 |
| Annex C | Key agreement schemes | 586 |
| Annex D | Protected APDUs between a third party and a server | 596 |

Clause 10 has no G3-PLC or PRIME profile in this edition. If we must support
them, find the separate DLMS UA or IEC documents that define them.

## Facts the HES needs

### Addressing and associations (4.3, 8.4.2)
- Each client and each logical device is bound to a SAP. **Client SAPs:** 0x01 is
  the management process, 0x10 is the **public client**, and 0x02–0x0F and
  0x11 and up are free for assignment. **Server SAPs:** 0x01 is the **management
  logical device**, and 0x10 and up are free for other logical devices (Table 1,
  page 48).
- The **system title** is 8 octets and uniquely identifies a client, a server or a
  third party (4.3.4). It is part of the GCM initialisation vector, so the HES
  must store the system title of each meter.
- HDLC server addresses have an upper part (the logical device) and a lower part
  (the physical device). The upper part is 1 or 2 bytes, and the broadcast value is
  0x7F or 0x3FFF (Tables 13–14, page 169).
- Application context names (Table 82, page 311): 1 = LN referencing without
  ciphering, 2 = SN without ciphering, 3 = LN with ciphering, 4 = SN with
  ciphering. Modern meters use LN.

### Transport over IP (7.2, 10.3)
- The IANA port is **4059** for both TCP and UDP.
- Each APDU is prefixed by an **8-byte wrapper header**: four 16-bit fields, which
  are the version (0x0001), the source wPort, the destination wPort and the length.
- A UDP APDU and its wrapper must fit in one datagram. Over TCP, an APDU can span
  several TCP segments.

### Services (9.1.4, 9.3)
- Normal reads are **GET**, writes are **SET**, and method calls are **ACTION**
  (for example a register reset, a disconnect or a clock adjust). **ACCESS** puts
  several operations in one request.
- **Selective access** lets a GET read only part of an attribute. This is how the
  HES reads a time range or an entry range of a load profile instead of the whole
  buffer. The selectors themselves are defined per class in the Blue Book.
- **Attribute 0** reads or writes all attributes of an object in one request.
- **Multiple references** reads several attributes in one GET-WITH-LIST.
- **Push:** the **DataNotification** service sends data from the meter without a
  request. It is configured by Push setup objects (Blue Book). Edition 11 adds
  **confirmed (reliable) push**. **EventNotification** is the older form: it is
  unconfirmed and carries the value of one attribute. Outside an association, it
  goes from the management logical device to the client management process
  (9.3.10–9.3.11).

### Negotiation (9.4.6.1, Table 85, page 322)
- The client and the server agree on a **conformance block** (bit string) in
  AARQ/AARE. The bits for LN referencing include get, set, action,
  selective-access, multiple-references, block-transfer-with-get/set/action,
  attribute0-supported-with-get/set, general-block-transfer, general-protection,
  data-notification, access, and delta-value-encoding.
- The server also states its maximum receive PDU size (see Table 20, page 202). The
  HES must not send a larger APDU, and must use block transfer or GBT when a
  response does not fit.

### Large data: block transfer and GBT (9.4.6.3–9.4.6.5, 9.4.6.13)
- A long GET response (a load profile, for example) arrives in numbered blocks. The
  client acknowledges each block. The client can abort a long GET (Figure 122).
- **General Block Transfer (GBT)** is the newer mechanism. It supports **streaming**
  (several blocks per acknowledgement), recovery of lost blocks, and transfer in
  both directions. It is the efficient choice on high-latency networks such as
  PLC, cellular and LPWAN (pages 347–368).

### Encoding of profiles (14.3–14.4)
- Data is encoded in **A-XDR**. A profile buffer can be encoded as a normal array,
  as a **compact-array** (the type description is sent once), with **null-data**
  (a value that repeats the previous row is omitted), or with **delta values** (a
  register stored as the difference from the previous row).
- In the book's example, null-data saves about a third of the size and
  compact-array about a half. Our decoder must support every encoding the
  meters negotiate.
- For net metering, a profile normally holds the clock, a status word, and the
  import and export energy (A+ and A−). Delta encoding suits interval energy.

### Security (9.2)
- **Authentication levels:** lowest (none), **LLS** (password), and **HLS** (a
  challenge-response). Mechanism ids (Table 83, page 312): 0 none, 1 LLS, 2 HLS
  manufacturer-specific, 3 MD5, 4 SHA-1, 5 **GMAC**, 6 SHA-256, 7 **ECDSA**. Do
  not use 3 and 4 in new work.
- **Security suites** (Table 27, page 227):
  - Suite 0: AES-GCM-128, with AES-128 key wrap.
  - Suite 1: ECDH-ECDSA-AES-GCM-128-SHA-256, curve P-256.
  - Suite 2: ECDH-ECDSA-AES-GCM-256-SHA-384, curve P-384.
  - Suites 1 and 2 add V.44 compression.
- **Keys** (Table 28): a **global unicast encryption key** (GUEK), a **global
  broadcast encryption key** (GBEK), a **global authentication key** (GAK), a
  **master key** (KEK) that wraps the other keys, and optional dedicated
  (per-association) keys. Suites 1 and 2 add certificates and
  ECDSA signatures, with a PKI described on page 234.
- **Security control byte** (Table 45, page 250):
  - Bits 3–0: the suite id.
  - Bit 4: authentication applied.
  - Bit 5: encryption applied.
  - Bit 6: unicast or broadcast key set.
  - Bit 7: compression.
- The security header is that byte followed by the **invocation counter**. The
  invocation counter must increase with every message. The HES must persist the
  counter per meter and per key, or meters will refuse its messages as replays.
- **Security policy** (Security setup version 1, Table 42, page 247): one bit each
  for an authenticated, encrypted or signed request or response. Per-attribute
  **access rights** in Association LN can require protection for single objects
  (Table 43).

### Errors (9.4.6.14, Table 97, page 369)
- A server that cannot process an APDU answers with an **exception response**,
  not a service response. The HES must handle both forms of failure.

## Relevance to net metering

| Need | Where in this book | Also needs |
|---|---|---|
| Read the import and export energy registers | GET (9.3.6), attribute 0, GET-WITH-LIST | Blue Book: Register class, OBIS 1.8.x / 2.8.x |
| Read interval import/export profiles by time range | GET with selective access, block transfer or GBT | Blue Book: Profile generic class, range descriptor |
| Decode compact or delta profiles | 14.3–14.4 | Each meter's capture-object list |
| Receive billing values or reverse-energy alarms without polling | DataNotification push, confirmed push (9.3.10) | Blue Book: Push setup; vendor event codes |
| Change the summation mode or the TOU calendar | SET, ACTION | Blue Book and vendor documentation |
| Protect prosumer data | 9.2 suites, policy, access rights | Key management in the HES |

## Gaps (documents still needed)
- The **full Blue Book** Ed. 15, to match this edition. The library has the full
  [Ed. 12.1](blue-book-ed12-1.md), which covers the class attribute tables and the
  selective-access descriptors, and the newer Ed. 13 excerpt.
- The national companion specification that our meters follow. For Iran, that is
  Tavanir's FAHAM FID2 specification. The library has a close relative, the
  [IDIS Package 2 IP profile](idis-package2-ip-profile.md).
- The G3-PLC and PRIME profile documents, if the meters use them.
- The object lists and event code tables of each meter vendor.
