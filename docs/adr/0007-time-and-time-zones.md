# ADR-0007: Store instants in UTC and generate schedules in each location's time zone

- **Status:** Accepted
- **Date:** 2026-12-14
- **Deciders:** Tech lead

## Context

- Shifts are defined in clinic-local time: morning 08:00–13:00, afternoon 13:00–19:00, Monday–Saturday (BR-01, BR-02).
- New locations may be in **different time zones**. Daylight-saving changes shift UTC offsets twice a year.
- BR-05 days off are **local dates**. "This week" in the doctor view is a local week.
- Tests must be deterministic, so they cannot depend on the machine clock.

## Options considered

### Option A: store local `timestamp without time zone` everywhere
- ➖ Ambiguous across locations and around DST changes. Comparing or sorting across locations gives wrong results. Rejected.

### Option B: store everything as UTC and convert in the UI only
- ➖ Generating "08:00 local" slots and computing local weeks still needs the location's zone on the server.

### Option C: UTC instants plus the location's IANA time zone (**chosen**)
- ➕ Unambiguous storage. Correct local generation and display. Cross-location search sorts correctly.

## Decision

- `locations.time_zone` holds an IANA ID (e.g. `America/Mexico_City`).
- `slots.starts_at_utc` / `ends_at_utc` are `timestamptz`. Slots also store `local_date` (a `date`) to make day-off and week queries simple and indexable.
- **Slot generation:**
  - Runs per location in that location's local time, using `TimeZoneInfo`, then converts to UTC.
  - It is **idempotent**: a unique index on `(doctor_id, starts_at_utc)` plus `INSERT … ON CONFLICT DO NOTHING`, so running it twice for the same week creates nothing new (spec: *idempotent weekly slot generation*).
  - A location's administrator triggers it for one week at a time (`POST /admin/schedule/generate`), from the current clinic-local week up to 12 weeks ahead. Hours that already started are skipped. Automatic generation is OI-11.
- `days_off.date` is a local `date`.
- **API contract:**
  - Instants are ISO-8601 with an offset.
  - Each slot DTO also carries `localStart` and the location's `timeZone`, so the UI shows the clinic's local time.
- **Time source:** all "now" logic goes through `TimeProvider`, which is injected and replaced by `FakeTimeProvider` in tests (hold expiry, "this week", slot generation).

## Consequences

- **Positive:** correct behaviour for any new location's time zone and across DST changes. Tests control time precisely.
- **Negative / accepted risk:**
  - A local time that DST skips (e.g. 02:00 on a spring-forward day) cannot occur inside clinic hours (08:00–19:00) in the zones we support. The generator already skips a local time that doesn't exist and takes the first occurrence of a repeated one; unit tests with a made-up zone that changes at 10:00 document both.
  - The Docker image must include time zone data (the official .NET images do).
- **Follow-ups:** none.

## In business terms

Each clinic's appointments are shown in that clinic's local time, even when locations are in different time zones or the clocks change.
