# Open items

Known gaps we accepted for now, each with the risk, the planned fix and when it lands. Close an item by linking the PR that fixes it and moving it to **Closed**.

Sources: the code reviews of 2026-12-14 and 2026-12-15 (medium effort). Their *important* findings were fixed the same day; see **Closed**.

## Open

| ID | Where | Finding | Risk if left | Planned fix | Lands with |
|---|---|---|---|---|---|
| OI-03 | `src/MedicalCenter.Domain/Appointments/Appointment.cs` (`Hold`) | `holdDuration` isn't checked. | A zero or negative configured hold expires every booking on creation. `Confirm` then always fails and the worker expires everything. | Reject `holdDuration <= 0` in `Hold`, and validate the option at startup (`ValidateOnStart`). | Eligibility integration (day 3) |
| OI-04 | `src/MedicalCenter.Domain/Appointments/Appointment.cs` (`Reject`) | `Reject` sets `LastEligibilityAttemptAtUtc` but doesn't increase `EligibilityAttempts`. | Attempt counts and metrics under-report when the first insurer answer is "not eligible". | Count the attempt in `Reject`, as `RecordEligibilityAttempt` does. Unit test. | Eligibility integration (day 3) |
| OI-05 | `src/MedicalCenter.Domain/Scheduling/Slot.cs`, `tests/.../TestData.cs` | Nothing checks `Slot.LocalDate` against `StartsAtUtc` in the location's time zone, and the test helper uses the UTC date. | A slot at 01:00Z in Mexico City is local "yesterday". A wrong `LocalDate` makes a day off miss it (BR-05), so it stays bookable. | The weekly slot generator derives `LocalDate` from the location's `TimeZoneInfo` (ADR-0007). Make the constructor take the time zone (or a factory), and fix the helper. Tests around midnight and DST. | Slot generation (day 2) |
| OI-06 | RLS on `appointments` (ADR-0002) | A patient session's location scope is `all`, so at the database level it can read other patients' appointment rows. Slot search needs this, to see which slots are taken. | One missing `PatientId` filter on a patient-facing appointment query would show other patients' bookings. | The application filter plus authorization tests now. Later, move slot availability behind a `SECURITY DEFINER` function or view, then add a patient-own policy on `appointments`. | Threat model (day 4); fix in backlog |
| OI-07 | `src/MedicalCenter.Api/Security/LoginRateLimit.cs` | The login limiter partitions by `RemoteIpAddress`, with no forwarded-headers handling. Behind Docker port publishing, NAT or a reverse proxy, every client shares one IP. | Through a proxy the per-IP limit becomes one global limit: 10 bad attempts a minute lock everyone out of sign-in. The load test must raise `LOGIN_RATE_LIMIT_PERMITS`. | When a proxy is introduced: `UseForwardedHeaders` with known proxies, plus a per-account limit (normalised e-mail) so spraying from many IPs is limited too. | Threat model (day 4); fix with deployment work |

## Closed

| Finding | Fix |
|---|---|
| OI-01: no authentication was set up; every caller was anonymous. | ADR-0005 implemented: `POST /auth/login` via `app_login_lookup`, JWT bearer validation (issuer, audience, lifetime, HS256 only), an authenticated fallback policy and `PatientOnly`/`DoctorOnly`/`AdminOnly`, per-IP login rate limiting, and a signing key validated at start-up. |
| OI-02: `Enum.TryParse` accepted `"3"` and `"Patient, Doctor"` as roles. | `UserRoleNames.TryParse` accepts exact names only; exactly one `role` claim is required, and the role policies use the same reading. Unit tests in `RoleClaimTests`. |
| `Doctor.WorksAt` accepted 23:00 because `TimeOnly` wraps at midnight (BR-01). | It now compares start times only (`localStart <= end - 1h`). Tests for 23:00 and 00:00. |
| `users` wasn't location-scoped; an admin could create or move accounts of another location. | EF filter on `users`; the interceptor allows account writes only for the system; `app_user` has read-only access plus an RLS policy (own row / same-location admin). |
| Nothing tied `location_id` to the doctor's location on slots, days off, appointments and doctor accounts. | Composite foreign keys to `doctors(id, location_id)`, and `appointments` → `slots(id, location_id, doctor_id, starts_at_utc)`. |
| Past appointments, and holds that had already expired, could be cancelled. | `Cancel` refuses once the appointment started (`appointment.already_started`) and for expired holds (`appointment.hold_expired`, which resolve as Expired). |
| `users` and `patients` had no database backstop; a bulk query could return every password hash. | Hashes moved to `user_credentials` (no grant, deny-all RLS; read one at a time through `app_login_lookup`). RLS on `patients` (staff or own row) and `users`. |
