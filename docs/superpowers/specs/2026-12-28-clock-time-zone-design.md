# A time zone for the meter's clock, on the connection profile

Status: approved 2026-12-28. Size: a small change (one optional field, one migration, no SharedKernel change).
Source: item 2 of [idis-opportunities.md](../../domain/ami/idis-opportunities.md).

## Intent

"Set to HES time" sends UTC with deviation 0. IDIS Package 2 (page 34) makes that format optional for a meter. The
mandatory one is the meter's local time, deviation `0x8000` (not specified), clock status `0xFF`. A meter that ignores the
deviation would run on UTC: 3.5 hours wrong in Tehran, with energy in the wrong tariff.

What FID2 asks for is not known, because its specification is not in the library. So the format is a setting, not a rule
in code.

## Goals

- An operator says, per connection profile, that its meters take local time, and in which zone.
- A profile without a zone sends exactly the bytes it sends today.
- One zone covers all the times the Connector converts: the clock write, the "By date" range and the first clock read.

## Non-goals

- Setting the clock on a schedule, and the `shift_time` method.
- Writing the meter's own `time_zone` or its daylight saving settings.
- A zone per device or per standard.
- Meter-and-date reads of a Goldcard DCU. They already send its own local time as typed.

## Approaches

| | Approach | Trade-off |
|---|---|---|
| A (chosen) | An optional time zone on the connection profile. | No guess about FID2. Meters in two zones need two profiles. |
| B | The device standard fixes the format, with one zone in the Connector's settings. | Smallest, but forces a guess now. A correction needs a release. |
| C | Read the meter's own `time_zone` before each write. | Nothing to configure, but a meter with a wrong zone gets a wrong clock, and each write costs extra reads. |

## Design

**Field.** `ConnectionProfile.ClockTimeZone`, optional text, column `clock_time_zone` (nullable). Label "Clock time zone",
hint "Such as Asia/Tehran. Meters get their local time. Leave empty to send UTC." The validator accepts only an id that
`TimeZoneInfo` finds. It shows on the profile's detail page and its two forms. Empty or left out means no zone, in an update
too: a generated form sends an emptied text as null, so null cannot also mean "keep".

**What is sent**

| | No zone (as today) | With a zone |
|---|---|---|
| Set to HES time | UTC, deviation 0, status `0x00` | Local time, deviation `0x8000`, status `0xFF` |
| By date, both limits | UTC, deviation 0, status `0x00` | Local time, deviation `0x8000`, status `0xFF` |
| Set to a value | As entered | As entered |

**Where.** `DeviceEndpoint` carries the zone, and `CosemRequestSender` converts as the request leaves. The stored request
stays in UTC, so the history and its texts do not change. The Connector holds a direct meter's settings from the moment it
connected, so a request that carries a time looks the profile up again: a zone set a minute ago counts at once. A meter behind a gateway uses the zone of its own profile, not
of the gateway's.

**Set to a value.** With "deviation not specified" it now sends status `0xFF` in place of `0x00`, for every profile.
IDIS makes only that pair mandatory. With a deviation, the status stays `0x00`.

**First read.** A clock without a deviation is recorded today as if it were UTC, with a warning. With a zone it is
converted from that zone, without the warning. Without one, nothing changes.

**A zone the Connector cannot find** refuses the request before anything is sent. It never falls back to UTC.

**Confirm text.** "Set the meter's clock to the HES time (UTC, deviation 0)?" loses its brackets, which are no longer
always true.

**Simulator.** The demanding meters (`Simulator:DemandingShare`) ignore the deviation: they are at UTC+03:30 and take any
date and time as local. The development seed creates the connection profile "FID2 local time" with `Asia/Tehran` and gives
it to those ten meters, once: only when it creates that profile.

## Known limit

In a zone with daylight saving, the repeated autumn hour is ambiguous in this format. The meter then decides by its own
daylight saving state (IDIS page 76). A range with a limit in that hour may return an hour more or less. Tehran has no
daylight saving now.

## Tests

Each is written first and seen to fail.

- End to end, a demanding meter: without a zone its clock ends 3.5 hours off, and with one it is right. "By date" returns
  the rows asked for.
- The request bytes, with and without a zone, for a direct meter, one behind a gateway and one that signs in by password.
- An unknown zone sends nothing. A zone set while the meter is connected is used by the next request.
- The field: create, update, clear, refuse an unknown id, form and detail page.
- "Set to a value": status `0xFF` without a deviation, `0x00` with one.
- First read: the recorded time with and without a zone.
- A live check in Docker Compose on `SRG0010710000011`.

## Delivery

One PR: code, migration, Persian texts in the dev seed, the Connector's CLAUDE.md and item 2 of the IDIS document. No real
meter has confirmed either format.
