# Open items

Known gaps we accepted for now, each with the risk, the planned fix and when it lands. Close an item by linking the PR that fixes it and moving it to **Closed**.

Sources: the code reviews of 2026-12-14, 2026-12-15 and 2026-12-16 (medium effort), and the booking review of 2026-12-16. Their *important* findings were fixed the same day; see **Closed**.

## Open

| ID | Where | Finding | Risk if left | Planned fix | Lands with |
|---|---|---|---|---|---|
| OI-06 | RLS on `appointments` (ADR-0002) | A patient session's location scope is `all`, so at the database level it can read other patients' appointment rows. Slot search needs this, to see which slots are taken. | One missing `PatientId` filter on a patient-facing appointment query would show other patients' bookings. | Done with booking: every patient route filters by the token's `PatientId` (another patient's appointment answers 404), covered by unit and integration tests. Later, move slot availability behind a `SECURITY DEFINER` function or view, then add a patient-own policy on `appointments`. | Threat model (day 4); fix in backlog |
| OI-07 | `src/MedicalCenter.Api/Security/LoginRateLimit.cs` | The login limiter partitions by `RemoteIpAddress`, with no forwarded-headers handling. Behind Docker port publishing, NAT or a reverse proxy, every client shares one IP. | Through a proxy the per-IP limit becomes one global limit: 10 bad attempts a minute lock everyone out of sign-in. The load test must raise `LOGIN_RATE_LIMIT_PERMITS`. | When a proxy is introduced: `UseForwardedHeaders` with known proxies, plus a per-account limit (normalised e-mail) so spraying from many IPs is limited too. | Threat model (day 4); fix with deployment work |
| OI-09 | `SpecialistService.UpdateAsync` (BR-01) | A doctor's shift or working days can't change while slots exist after now (409 `doctor.schedule_has_future_slots`). | An administrator must wait until the generated weeks pass before changing a schedule. | A reschedule use case: mark future slots outside the new schedule unbookable and cancel their appointments as the clinic, as a day off does. | Backlog |
| OI-10 | Days off (BR-05) | A day off can't be removed. | A day off entered by mistake keeps that date's slots unbookable. | `DELETE` on the day off makes its slots bookable again; cancelled appointments stay cancelled. | Backlog |
| OI-11 | `POST /admin/schedule/generate` (ADR-0007) | Slots exist only for weeks an administrator generated (up to 12 weeks ahead); nothing generates weeks automatically. | If nobody generates next week, patients find no slots there. | A daily job, running as the system user, that keeps a rolling horizon generated for every location. The endpoint is idempotent, so the two can coexist. | Backlog |
| OI-14 | `Doctor` (EF mapping) | No concurrency token on doctors (only appointments map `xmin`). | Two administrators editing the same doctor at once: the last save silently wins. | Map `xmin` on `Doctor`; `DbUpdateConcurrencyException` already maps to 409. | Backlog |
| OI-15 | `GET /admin/doctors/{id}/days-off` | Returns the doctor's whole day-off history, unpaged. | Grows without limit over the years. | Default to upcoming dates, with an optional date range. | Backlog |
| OI-16 | Pending holds (ADR-0004) | Until the eligibility worker runs, a hold that lapsed stays `PendingEligibility`. Booking the slot, the patient's cancel and a day off expire it on the spot, and search treats it as free. | The admin listing and the doctor's week still show it as pending until something touches it. | `EligibilityReconciliationWorker` expires lapsed holds every 30 s. | Eligibility integration (day 3) |
| OI-17 | `ApiExceptionHandler` fallback | When the ProblemDetails service declines (`Accept: text/plain`), the body is written with the default HTTP JSON options, not the MVC ones. | Property naming could differ from other error bodies if the two option sets diverge (today they match). | Serialize with the configured MVC `JsonOptions`. | Backlog |

## Closed

| Finding | Fix |
|---|---|
| OI-03: `Hold` didn't check `holdDuration`. | `Hold` refuses a non-positive duration; `Booking:HoldDuration` (default 15 min, 1 min to 2 h) is validated at start-up with `ValidateOnStart`. |
| OI-04: `Reject` didn't count the eligibility attempt. | `Reject` increments `EligibilityAttempts`; unit test. |
| OI-08: no notification was stored when the clinic cancels (BR-05). | A `notifications` outbox row per clinic cancellation, written in the day-off transaction. `app_user` may only `INSERT` it (location RLS); delivery is out of scope. Integration test in the day-off race. |
| OI-12: `ApiExceptionHandler` used `TryWriteAsync` only, so `Accept: text/plain` turned mapped errors into 500. | When the ProblemDetails service declines, the handler writes `application/problem+json` itself. |
| OI-13: `GetWeekAsync` accepted any Monday, and `9999-12-27` overflowed. | Weeks are bounded to 52 weeks back and 12 ahead (422 `schedule.week_out_of_range`). |
| OI-05: nothing checked `Slot.LocalDate` against `StartsAtUtc`, and the test helper used the UTC date. | `Slot` now takes the location's `TimeZoneInfo` and derives `LocalDate` itself. The weekly generator plans in local time. Unit tests around midnight UTC (Mexico City, Tijuana) and both 2026 DST changes in Tijuana. |
| OI-01: no authentication was set up; every caller was anonymous. | ADR-0005 implemented: `POST /auth/login` via `app_login_lookup`, JWT bearer validation (issuer, audience, lifetime, HS256 only), an authenticated fallback policy and `PatientOnly`/`DoctorOnly`/`AdminOnly`, per-IP login rate limiting, and a signing key validated at start-up. |
| OI-02: `Enum.TryParse` accepted `"3"` and `"Patient, Doctor"` as roles. | `UserRoleNames.TryParse` accepts exact names only; exactly one `role` claim is required, and the role policies use the same reading. Unit tests in `RoleClaimTests`. |
| `Doctor.WorksAt` accepted 23:00 because `TimeOnly` wraps at midnight (BR-01). | It now compares start times only (`localStart <= end - 1h`). Tests for 23:00 and 00:00. |
| `users` wasn't location-scoped; an admin could create or move accounts of another location. | EF filter on `users`; the interceptor allows account writes only for the system; `app_user` has read-only access plus an RLS policy (own row / same-location admin). |
| Nothing tied `location_id` to the doctor's location on slots, days off, appointments and doctor accounts. | Composite foreign keys to `doctors(id, location_id)`, and `appointments` → `slots(id, location_id, doctor_id, starts_at_utc)`. |
| Past appointments, and holds that had already expired, could be cancelled. | `Cancel` refuses once the appointment started (`appointment.already_started`) and for expired holds (`appointment.hold_expired`, which resolve as Expired). |
| `users` and `patients` had no database backstop; a bulk query could return every password hash. | Hashes moved to `user_credentials` (no grant, deny-all RLS; read one at a time through `app_login_lookup`). RLS on `patients` (staff or own row) and `users`. |
