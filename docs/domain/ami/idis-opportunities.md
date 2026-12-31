# What MeterMinder can do with the Blue Book and the IDIS profile

Written 2026-12-28. It compares two new sources with the code on `main`
(`dea355b1`): the [full Blue Book Ed. 12.1](notes/blue-book-ed12-1.md) and the
[IDIS Package 2 IP profile](notes/idis-package2-ip-profile.md).

**How this was checked:** by reading the documents and the code. Nothing was run. No test,
simulator or real meter confirms a finding yet, except items 1 to 4, which are fixed
and tested without a real meter.

## Conclusion

1. **Our FID2 standard is built on IDIS.** The IDIS tables are therefore the best
   starting point we have for FID2 events, alarms and profiles, until the FID2 annexes are
   in the library.
2. **Four places in the Connector do not fit what IDIS or our own Generic standard
   allows.** They are small and should be checked first. All are fixed.
3. **The documents remove the main blocker for three features**: alarms, event decoding
   and load-profile collection.

## FID2 and IDIS side by side

| Point | IDIS Package 2 | Our FID2 code |
|---|---|---|
| System title | Manufacturer, device type, function type, 28-bit serial | The same |
| Logical device name | 16 characters, same four parts | The same |
| Push client | 102 | 102 |
| Push objects | 0-0:25.9.0 connectivity, 0-7:25.9.0 installation | The same |
| Sign-in | HLS-GMAC, suite 0 | The same |
| Supply control, standard event log | 0-0:96.3.10, 0-0:99.98.0 | The same |
| Development keys | Default test keys of Table 45 | The same |
| Disconnect control version | 0 (Blue Book Ed. 12) | **1**, in the seeded object list |

The last row shows that FID2 is not a plain copy. Check each IDIS value against FID2
Annex 12 (events) and Annex 13 (objects) before it goes into the FID2 standard.

The development keys are published. A meter in the field must never use them.

## Part 1: compatibility problems to check first

### 1. A Generic device was refused when it connected (fixed)

The push reader asked every device for a 16-character name and a title that follows the
FID2 scheme, although the Generic standard allows any name and an entered title. A test
confirmed it. Fixed on 2026-12-28 in PR 118: the name must be that of the profile which
the title found. No real Generic device has been tried yet.

### 2. "Set to HES time" used the form that is optional in IDIS (fixed)

We sent UTC with deviation 0 and status 0. IDIS makes local time with an unspecified deviation
and status mandatory, and our form optional (page 34). A meter that ignores the deviation would
run on UTC. For Tehran that is 3.5 hours wrong, which puts energy in the wrong tariff.

Fixed on 2026-12-28: a connection profile can name a time zone. Its meters then get the
mandatory form, for the clock and for the limits of "By date". Without a zone nothing changes.
What FID2 asks for is still not known, so an operator must set the zone. "Set to a value"
without a deviation now leaves the clock status unspecified too.

### 3. "Last rows" used access that a meter may not have (fixed)

"Last rows" reads by entry
([CosemPage.razor.cs](../../../src/Modules/DeviceCommunication/Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor/DeviceProfiles/Cosem/CosemPage.razor.cs#L612-L652)).
In IDIS only by-range access is mandatory (page 63).

Fixed on 2026-12-28: the Connector keeps the selectors that the object list reports, and the
page hides "Last rows" when the list leaves by-entry out. "By date" stays. A list that names
no selectors changes nothing, and neither does one that counts them from 0, as the Gurux
DLMS server does by default. A list stored before the fix needs a new Discover.

### 4. Compressed profile rows were not rebuilt (fixed)

A meter may send null-data for a time or value that follows from the row before. IDIS says
the HES must accept this. The Connector had no handling for it, so such rows showed without
their time or value. Fixed on 2026-12-28 in PR 120: the rows are rebuilt in one shared place,
which load-profile collection can use too.

## Part 2: small improvements (done)

All three were done on 2026-12-28. A version of a class that the table does not list, such as
Push setup 2, still shows numbered attributes. No real meter confirms them yet.

| # | Improvement | Why |
|---|---|---|
| 5 | After "Reconnect", read the control state and show it | In control modes 1, 3, 5 and 6 the command only arms the meter. A person must still push the button. Our confirm text says "Reconnect the supply at this meter?". |
| 6 | Add more classes to [CosemInterfaceClasses.cs](../../../src/Modules/DeviceCommunication/Sergin.MeterMinder.DeviceCommunication.Domain/DeviceStandards/Cosem/Classes/CosemInterfaceClasses.cs) | It knows 6 classes (1, 3, 7, 8, 15, 70). The seeded FID2 list also has 17, 40, 41, 42 and 64, which show without attribute names. Class 64 differs by version, so the table needs the version as part of its key. |
| 7 | Add 10 missing units to [CosemUnits.cs](../../../src/Modules/DeviceCommunication/Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor/DeviceProfiles/Cosem/CosemUnits.cs) | 57, 60–65 and 70–72, among them g/m³, dBm and dB, for gas and signal strength |

## Part 3: features the documents make possible

| # | Feature | What the documents give | What is still missing |
|---|---|---|---|
| A | **Event and alarm decoding** | Event codes 1–255 and the bits of both alarm registers | FID2 Annex 12, to confirm the codes |
| B | **Alarm push** | Which push carries alarms, and the three-step handshake. Today a push that arrives after sign-in is stored in a queue that nothing reads. | Exact push content (P2-OBJ, or FID2 Annex 13) |
| C | **Load-profile and billing collection** | Range access, compression, status byte, rules for gaps and clock changes | A decision on where the data lives. Nothing stores profiles today. |
| D | **Key change** | Order of steps, counter reset, and the need to try both keys when an answer is lost | A design for storing the old and new key together |
| E | **Firmware update** | The full transfer process, with continue after a break | Vendor images and their signatures |
| F | **IDIS as a third standard** | Identity, clients, objects and events. Most of it is reuse of FID2 code. | P2-OBJ, a real IDIS meter, and a European customer |
| G | **Tariff calendar, limiter, gas and water submeters** | Objects and limits for each | A product decision |
| H | **A more real simulator** (partly done) | Done on 2026-12-28 with `Simulator:DemandingShare`: null-data rows, meters without by-entry access, a reconnect that waits for the button, and meters that take local time only | Status bytes and alarms, which need the FID2 annexes |

**Net metering:** event 91 and bit 10 of alarm register 2 mean that energy flows out. For a
customer with solar panels this is normal. Feature A must not show it as fraud.

## Recommended order

1. Put the FID2 specification and its Annexes 12 and 13 in `sources/`. This confirms or
   corrects items A and B, and says which form of the clock FID2 meters need.
2. Items 1 to 4 are done. Extend the simulator (H) as needed.
3. Items 5 to 7 are done.
4. Build A, then B. Events and alarms are the largest gain for an operator, and A is mostly
   tables.
5. Design C. It is the base for billing and net metering, and needs the storage decision.
6. Take D before any field rollout, because the development keys are public.
7. Leave E, F and G until a customer needs them.

## Limits of this study

- FID2 itself was not checked. The specification is not in the repository.
- Both documents are old (2014 and 2015). Newer class versions exist.
- The payment, PLC, gas and water chapters were not studied.
