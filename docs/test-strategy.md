# Test strategy

What each kind of test proves, where it lives, how to run it, and what nothing tests yet.

## Principles

- **Put each rule's test as low as it can go.** Domain rules get fast unit tests. Anything that depends on PostgreSQL (the unique index, row-level security, `FOR UPDATE SKIP LOCKED`, `xmin`) is tested against a real PostgreSQL, never an in-memory fake: a fake would pass the very tests these features exist for.
- **The database is part of the design, so test it as one.** The integration tests prepare the database exactly as the migrator does (owner role, migrations, grants, RLS, seed) and connect as `app_user`, so row-level security is on.
- **Name tests after the behaviour, with the rule they prove**, for example `Exactly_one_of_simultaneous_bookings_of_a_slot_succeeds_BR03`. A failing test name should say what broke for the clinic.
- **A fixed review finding gets a test that fails without the fix.** The *Closed* table in [open-items.md](open-items.md) names the test where there is one.
- **Time is injected.** Code reads `TimeProvider` (API; tests use a fake one) or the clinic-time helpers (SPA), so tests around midnight UTC and the 2026 DST changes are deterministic.

## The layers

| Layer | Project | Tools | Speed | Runs in CI |
|---|---|---|---|---|
| Domain and application unit tests | `tests/MedicalCenter.UnitTests` | xUnit, hand-written fakes | Seconds | Build and test job |
| API integration tests | `tests/MedicalCenter.IntegrationTests` | xUnit, `WebApplicationFactory`, Testcontainers (`postgres:18-alpine`) | About a minute | Build and test job |
| SPA unit tests | `UI/src/**/*.spec.ts` | Vitest through `ng test` | Seconds | Frontend job |
| Compose smoke test | `.github/workflows/ci.yml`, job `compose-smoke` | Docker Compose, `curl`, `jq` | A few minutes | After both jobs above pass |
| Static checks | — | `dotnet format`, warnings as errors, EF pending-migration check, `ng lint`, NuGet and npm audit, CodeQL | — | Every PR |
| End-to-end (browser) | — | **Not built** (OI-25) | — | — |
| Load test | `tests/load/` | **Not built** | — | — |

### Unit tests: `tests/MedicalCenter.UnitTests`

| Folder | What it proves |
|---|---|
| `Domain/` | The appointment state machine and who may cancel or complete (BR-04, BR-06); a doctor's shift and working days (BR-01); weekly slot planning in local time, around midnight UTC and both 2026 DST changes in Tijuana (BR-02, ADR-0007); slots derive their local date from the location's time zone. |
| `Application/` | The use cases against fakes: booking outcomes for each insurer answer (201 / 422 / 202), cancellation, completion, specialist management, schedule generation and days off (BR-05), the reconciliation pass (a hold whose call throws doesn't fail the batch), login (one error for an unknown user and a wrong password), and location scope resolution per role. |
| `Infrastructure/` | The insurer client: request shape, mapping of each response, the trailing slash on `BaseUrl`. |
| `Api/` | Strict role-claim parsing (`"3"` and `"Patient, Doctor"` refused), CORS origin normalisation. |

### Integration tests: `tests/MedicalCenter.IntegrationTests`

`ApiFactory` hosts the real API against a PostgreSQL container prepared by the migrator's own initializer. The insurer is `FakeInsurer`, a handler behind the **real** typed client and resilience pipeline; it is *down* unless a test says otherwise. The worker's timer is off; tests run a pass explicitly, so nothing depends on timing.

| File | What it proves |
|---|---|
| `AuthorizationTests` | A patient can't read or cancel another patient's appointment (404); an administrator of another location can't read or complete it; patients and doctors get 403 on administrator routes; **raw SQL as `app_user` with another location's scope returns no rows**, which proves RLS on its own (ADR-0002). |
| `BookingConcurrencyTests` | Of simultaneous bookings of one slot exactly one wins, the rest get 409 (BR-03); cancelling frees the slot in the same commit (BR-04); a lapsed hold doesn't block the slot; a day off racing bookings leaves no appointment holding a slot that day (BR-05). |
| `EligibilityTests` | Eligible → 201 Confirmed; not eligible → 422 and the slot is free; insurer down or timing out → 202, the slot is held and released once the hold lapses; the insurer recovers → the worker confirms; the worker doesn't re-check a hold whose lease is still running (ADR-0004). |
| `AuditTrailTests` | Booking, the insurer's answer and cancelling each leave an audit row with the patient as actor; the worker's expiry is recorded as the system, and its lease stamps aren't; a day off and each appointment it cancels are recorded with the administrator; as `app_user` the trail can't be read, changed, deleted or written under another actor, and the owner can't change it either; a save that fails leaves no audit entry for the next save (ADR-0008). |
| `SpaAccessTests` | A CORS preflight from the SPA origin is answered without a token; another origin gets no CORS headers; error responses carry CORS headers and expose `Location`. |

### SPA unit tests: `UI/src/**/*.spec.ts`

Services, guards, the auth interceptor, ProblemDetails mapping, clinic time zones (`todayIn` around midnight UTC), runtime config, and the pending-booking page (polling survives a failed check, then shows Confirmed).

### Compose smoke test

Builds every image, starts the whole stack with throwaway secrets, and checks: the API becomes healthy; the migrator exited 0; a seeded administrator signs in and `GET /auth/me` answers their role; an anonymous call gets 401; the UI serves the app, its client-side routes and `config.json`; the CSP names the API; hashed bundles are cached for a year and `favicon.ico` isn't.

## Requirements → tests

| Requirement | Proved by |
|---|---|
| BR-01 shifts and working days | `DoctorTests`, `SpecialistServiceTests` |
| BR-02 weekly slots in local time | `WeeklySlotPlannerTests`, `SlotTests`, `ScheduleServiceTests` |
| BR-03 one booking per slot | `BookingConcurrencyTests.Exactly_one_of_simultaneous_bookings…` |
| BR-04 cancelling frees the slot at once | `AppointmentTests`, `BookingConcurrencyTests.Cancelling_releases…` |
| BR-05 days off | `ScheduleServiceTests`, `BookingConcurrencyTests.A_day_off_racing_bookings…` |
| BR-06 lifecycle and completion | `AppointmentTests`, `AppointmentServiceTests`, `AuthorizationTests.An_administrator_of_another_location…` |
| BR-08 authorization by the API | `AuthorizationTests`, `RoleClaimTests`, `LocationScopeTests` |
| Location scoping in data access (NFR) | `AuthorizationTests.Row_level_security_alone…` |
| Insurer down or timing out never blocks a slot (NFR) | `EligibilityTests.With_the_insurer_unavailable…` |
| Pending bookings resolve once the insurer recovers (NFR) | `EligibilityTests.Once_the_insurer_recovers…` |
| Who changed what is recorded and can't be rewritten (OI-28) | `AuditTrailTests` |
| Slot search < 300 ms at p95 with 50 concurrent users (NFR) | **Nothing yet**: the load test below |

## Running the tests

Docker must be running: the integration tests start their own PostgreSQL.

```powershell
dotnet test MedicalCenter.slnx
```

```powershell
dotnet test tests/MedicalCenter.UnitTests
```

```powershell
cd UI; npx ng test --watch=false
```

CI publishes a coverage summary on each run (job summary of *Build and test*). Coverage is a signal, not a target: migrations are excluded, and no threshold fails the build.

## Gaps and plans

| Gap | Risk | Plan | Tracked as |
|---|---|---|---|
| **No load test** | The p95 search target is unproven; the RLS cost (ADR-0002) and the resilience settings (ADR-0004) are unchecked under load. | A script in `tests/load/` against the compose stack: 50 virtual users searching slots across the three locations, plus a booking mix, with the simulator on its default flaky profile, then down. Pass: search p95 < 300 ms, no 5xx, every pending hold resolved or expired afterwards. Raise `LOGIN_RATE_LIMIT_PERMITS` for the run (OI-07). Results recorded in this file. | Day 4 |
| **No end-to-end test** | A broken wiring between screens and API (a renamed field, CORS) is caught only by hand. | One Playwright happy path in the compose smoke job: sign in as a patient, search, book, see it under My appointments. | OI-25 |
| **No architecture test** | Nothing fails the build if Domain or Application starts referencing Infrastructure. | A test with NetArchTest (or reflection over assembly references) asserting Domain ← Application ← Infrastructure / Api. | ADR-0001 follow-up |
| **Simulator untested** | A change to its fault profile could break the load test silently. | Unit tests for `FaultSettings` validation and the profile merge when OI-21 is fixed. | OI-21 |
| **Worker timing configuration** | A misconfigured `Interval` against `TotalTimeout` isn't caught. | A start-up validation test when OI-19 is fixed. | OI-19 |
| **SPA screens** | Only services, guards and one page have tests; other pages are checked by hand. | Covered mostly by the end-to-end happy path; add component tests where a screen holds logic. | OI-25 |
