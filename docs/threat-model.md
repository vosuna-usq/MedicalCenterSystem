# Threat model

- **Scope:** the system as it runs from `docker-compose.yml`: the SPA, the API with its eligibility worker, PostgreSQL, the migrator and the simulated insurer. Production deployment (TLS, reverse proxy, secrets store, backups, monitoring) is out of scope and listed under [Before production](#before-production).
- **Method:** STRIDE per trust boundary, checked against the code on 2026-12-16.
- **Review it** when a trust boundary changes: a new external service, a reverse proxy, a new role, or a new place that stores personal data.

## What we protect

| Asset | Why it matters | Where it lives |
|---|---|---|
| Patient personal and health data: name, medical ID, which specialists they see and when | A leak is a privacy incident. A specialty (say, gynecology or cardiology) reveals health information on its own. | `patients`, `appointments`, `notifications` |
| Password hashes | Offline cracking; the seeded accounts share one password | `user_credentials`, read only through `app_login_lookup` |
| JWT signing key | Whoever holds it can mint a token for any role and location | `JWT_SIGNING_KEY` in `.env`, then the API's environment |
| Database passwords | `app_owner` bypasses row-level security; `app_user` is bound by it | `.env`, then the migrator's and the API's environment |
| Booking availability | Patients can't book; the clinic loses consultations | The API, PostgreSQL, the insurer |
| Integrity of schedules and appointments | A wrong cancellation or a double booking harms patient care | `doctors`, `slots`, `days_off`, `appointments` |

## Actors

| Actor | Can | Must not |
|---|---|---|
| Patient | Search slots at any location, book, see and cancel their own appointments | See or change another patient's data or any staff data |
| Doctor | See their own week at their location | See other doctors' data or another location; change anything |
| Administrator | Manage doctors, schedules, days off and appointments at **one** location | Read or change another location's data; create or change accounts |
| Background worker (system identity) | Resolve and expire pending holds at every location | Be reachable from an HTTP request |
| Anonymous Internet user | Reach `/auth/login`, `/health`, the SPA's static files | Anything else |
| Someone on the host's network | Reach every port compose publishes | — (see T-17, T-18) |

## Trust boundaries

```
              (1) HTTP                      (2) HTTP + Bearer JWT
  Browser ───────────────► ui (nginx)      Browser ───────────────► api ───(3) SQL as app_user, RLS on──► postgres
                                                                     │                                    ▲
                                                                     └──(4) HTTP──► insurer (simulator)   │
                                                          migrator ───(5) SQL as app_owner, runs once─────┘
  (6) CI and dependencies: GitHub Actions, NuGet, npm, base images
```

1. **Browser → nginx:** serves static files and `config.json`; holds no data.
2. **Browser → API:** the main boundary. Everything the browser sends is untrusted, the token's claims included until the signature checks out.
3. **API → PostgreSQL:** the API connects as `app_user`: not the owner, no DDL, subject to row-level security (ADR-0002).
4. **API → insurer:** an external, unreliable service. Its answers decide whether a booking is confirmed.
5. **Migrator → PostgreSQL:** the only process with owner rights. It runs once at start-up and exits.
6. **Supply chain:** code and packages that run in CI and end up in the images.

## Threats and mitigations

Status: **Mitigated** (in place and tested), **Partial** (in place, with a known gap), **Accepted** (a known risk, recorded with its planned fix).

### (2) Browser → API

| ID | STRIDE | Threat | Mitigation | Status |
|---|---|---|---|---|
| T-01 | Spoofing | Forged or tampered token: `alg: none`, an RS/HS confusion, an expired token, another issuer | `JwtBearer` validates issuer, audience, lifetime (30 s skew) and signature; `ValidAlgorithms` is HS256 only; `RequireSignedTokens`, `RequireExpirationTime` (`Program.cs`). The signing key must be ≥ 32 random bytes or the API won't start (`JwtOptions`). | Mitigated |
| T-02 | Spoofing | Password guessing and credential stuffing on `/auth/login` | Fixed-window limit per client IP (`LoginRateLimit`, default 10/min); one generic error for an unknown e-mail and a wrong password; PBKDF2 hashing through `PasswordHasher<User>`. | Partial: OI-07. Behind NAT or a proxy every client shares one IP, and there's no per-account limit, so spraying from many IPs isn't slowed. |
| T-03 | Spoofing | Role confusion: a token with `role: "3"`, `"Patient, Doctor"` or two `role` claims | `UserRoleNames.TryParse` accepts exact names only; exactly one `role` claim is required (`RoleClaimTests`). | Mitigated |
| T-04 | Elevation | A patient or doctor calls an administrator route | Authenticated fallback policy on every endpoint; `AdminOnly` / `DoctorOnly` / `PatientOnly` on each controller (`AuthorizationTests.Patients_and_doctors_cannot_use_administrator_routes`). | Mitigated |
| T-05 | Info. disclosure | A patient reads or cancels another patient's appointment (IDOR) | Every patient route filters by the token's `PatientId`; another patient's appointment answers 404, not 403 (`AuthorizationTests…OI06`). | Partial: OI-06. At the database level a patient's scope is `all`, because slot search must see taken slots, so this rests on the application filter alone. |
| T-06 | Info. disclosure, Tampering | An administrator reads or changes another location's data | EF global query filter and `SaveChanges` interceptor; RLS on every location-owned table; composite foreign keys tie `location_id` to the doctor and slot (ADR-0002). Tested through the API and with raw SQL (`AuthorizationTests.Row_level_security_alone…`). | Mitigated |
| T-07 | Tampering | Mass assignment: a request body sets `locationId`, `status` or `patientId` | Request DTOs carry only the fields a use case accepts; location and patient come from the token. Enums bind by name only (`allowIntegerValues: false`). | Mitigated |
| T-08 | Tampering | Two patients book the same slot at once | Partial unique index: one active appointment per slot (ADR-0003, `BookingConcurrencyTests`). `xmin` concurrency tokens on appointments. | Mitigated |
| T-09 | Tampering | Two administrators edit the same doctor at once; the last save silently wins | None yet. | Accepted: OI-14 |
| T-10 | Info. disclosure | A stolen token is replayed | 60-minute lifetime; the SPA keeps the token in memory, never in `localStorage` or a cookie (`auth.service.ts`), so a reload signs out and an injected script can't read it from storage. | Accepted: no refresh tokens and no revocation before expiry (ADR-0005). |
| T-11 | Info. disclosure | Error responses or logs leak internals or personal data | Mapped exceptions become ProblemDetails with a stable `code`; anything else is a bare 500. Logs carry IDs (appointment, patient, user), never e-mails, medical IDs or passwords. | Mitigated |
| T-12 | Tampering | SQL injection | EF Core LINQ, and `FromSql`/`ExecuteSqlAsync` with interpolated (parameterized) values only; no string-built SQL. CodeQL scans every PR. | Mitigated |
| T-13 | Repudiation | "Who cancelled my appointment?" can't be answered | An append-only `audit_log` records every change to doctors, days off and appointments, with the actor, time and trace ID, in the same transaction as the change ([ADR-0008](adr/0008-audit-trail.md)). The database pins each row to the session's actor and location, `app_user` can only insert, and a trigger refuses updates and deletes for every role. State changes are also logged with the same trace ID. | Partial: raw-SQL writes (slot generation, blocking a day's slots) aren't audited; logs go to stdout only (OI-28); no screen reads the trail (OI-29). |
| T-14 | Denial of service | Request floods; large or slow requests | Kestrel's default request limits; paged list endpoints; weeks bounded to 52 back and 12 ahead (OI-13). | Partial: no rate limit on authenticated routes; OI-15 (day-off history unpaged). |
| T-15 | Elevation | Another site calls the API from a user's browser (CORS / CSRF) | CORS allows only the configured origins (`SpaCors`, validated at start-up). The token travels in the `Authorization` header, not a cookie, so the browser never attaches it on its own. | Mitigated |

### (1) Browser → nginx

| ID | STRIDE | Threat | Mitigation | Status |
|---|---|---|---|---|
| T-16 | Tampering, Info. disclosure | XSS steals the token or acts as the user | Angular escapes bindings by default; CSP `script-src 'self'`, `connect-src` limited to the API, `frame-ancestors 'none'`, `object-src 'none'`; `X-Content-Type-Options`, `Referrer-Policy: no-referrer`. Checked in the compose smoke test. | Partial: OI-24. `style-src 'unsafe-inline'` allows injected styles (UI redress), not scripts. |

### (3) API → PostgreSQL and the host

| ID | STRIDE | Threat | Mitigation | Status |
|---|---|---|---|---|
| T-17 | Info. disclosure, Tampering | Someone on the host's network reaches PostgreSQL directly | Passwords from `.env` (git-ignored); `app_user` is bound by RLS, has no DDL and can't read `user_credentials`. | Accepted: compose publishes `5432` on every interface for local development. Production must not publish it. |
| T-18 | Denial of service | Someone on the host's network switches the simulated insurer to down | Availability only: bookings stay pending and holds expire; no eligibility answer can be forged through `/faults`. | Accepted: OI-18. Local and test only. |
| T-19 | Elevation | Code that runs arbitrary SQL as `app_user` changes its own scope with `set_config('app.location_scope', 'all')` | RLS guards against application bugs, not against arbitrary SQL. Arbitrary SQL is prevented by T-12. Settings are reset when a connection returns to the pool and set again on every open. | Accepted (ADR-0002) |
| T-20 | Info. disclosure | A bulk query or a forgotten filter returns every password hash | Hashes live in `user_credentials`: no grant for `app_user`, deny-all RLS; login reads one hash for one e-mail through the `SECURITY DEFINER` function `app_login_lookup` with a fixed `search_path`. | Mitigated |
| T-21 | Info. disclosure | A missing or malformed session setting opens every row | RLS helper functions fail closed: a missing, empty or malformed setting resolves to NULL, so no rows match. | Mitigated |
| T-22 | Elevation | An HTTP request runs as the system identity, which sees every location | `SystemIdentity.CreateSystemScope()` marks only the worker's own DI scopes; request scopes always resolve the JWT caller. Writes to accounts are refused for anyone but the system. | Mitigated |
| T-23 | Info. disclosure | Data at rest or in transit to the database is read | — | Accepted for local use: no TLS to PostgreSQL, no disk encryption. See [Before production](#before-production). |

### (4) API → insurer

| ID | STRIDE | Threat | Mitigation | Status |
|---|---|---|---|---|
| T-24 | Denial of service | A slow or failing insurer ties up the API or blocks slots forever | Total timeout 4 s, attempt timeout 2 s, retries with jitter honouring `Retry-After`, a circuit breaker; the call runs outside any database transaction; an unanswered hold expires after 15 minutes (ADR-0004, `EligibilityTests`). | Partial: OI-19 (a misconfigured worker interval can claim a hold whose own call is still running). |
| T-25 | Spoofing, Tampering | A fake or tampered insurer response confirms an uninsured patient | — | Accepted for the simulator: plain HTTP on the compose network, no authentication. A real insurer needs TLS, an API credential, and a schema check on its answer. |
| T-26 | Info. disclosure | Medical IDs are exposed on the way to the insurer | Only the medical ID is sent, never the name or the appointment. | Accepted for the simulator (plain HTTP); TLS required for a real insurer. |

### (5) Migrator and (6) supply chain

| ID | STRIDE | Threat | Mitigation | Status |
|---|---|---|---|---|
| T-27 | Elevation | The owner credential leaks through the long-running API | Owner rights live only in the migrator's environment; it runs once and exits. The API gets only `app_user`. All containers run as an unprivileged user. | Mitigated |
| T-28 | Info. disclosure | Secrets committed to the repository | `.env` is git-ignored; `.env.example` holds placeholders, and the JWT placeholder is deliberately invalid so the API won't start with it. CI generates throwaway secrets per run and masks them. | Mitigated |
| T-29 | Tampering | A vulnerable or malicious dependency | NuGet audit with warnings as errors; `npm audit --omit=dev --audit-level=high`; `npm ci --ignore-scripts`; central package versions; lock file; CodeQL. Workflow `permissions: contents: read`. | Partial: GitHub Actions are pinned to a major version, not a commit SHA; base images are pinned to a tag, not a digest. |
| T-30 | Info. disclosure | Seeded accounts share one password | Seeding is for local and test environments only. | Accepted: production accounts need their own provisioning and password policy. |

## Accepted risks, in one place

| Risk | Threat | Tracked as | Revisit |
|---|---|---|---|
| A patient session can read other patients' appointment rows at the database level | T-05 | OI-06 | Move slot availability behind a `SECURITY DEFINER` view, then add a patient-own policy |
| The login limit becomes global behind a proxy; no per-account limit | T-02 | OI-07 | With deployment work |
| No revocation for a stolen token within its 60 minutes | T-10 | ADR-0005 | With an OIDC provider |
| Last write wins on doctors | T-09 | OI-14 | Backlog |
| Inline styles allowed by the CSP | T-16 | OI-24 | Backlog |
| The simulator's `/faults` and PostgreSQL are published on every interface | T-17, T-18 | OI-18, OI-27 | Before any shared environment |
| Logs aren't retained; the audit trail has no reader but SQL | T-13 | OI-28, OI-29 | With observability; backlog |
| The worker's lease isn't checked against its timeouts | T-24 | OI-19 | Load test |

## Before production

None of these is needed to run the system locally; all of them are needed before real patient data.

- TLS at the edge, HSTS, and `UseForwardedHeaders` with known proxies (closes OI-07's IP problem).
- TLS from the API to PostgreSQL and to the insurer; an API credential for the insurer.
- Secrets from a secrets store instead of `.env`; rotate the JWT key and the database passwords.
- Don't publish PostgreSQL or the simulator; run the API with `ASPNETCORE_ENVIRONMENT=Production`, which also hides `/openapi`.
- Centralised, retained logs and traces (OpenTelemetry, as ADR-0004 plans), plus an alert on login failures and on the count of pending holds.
- Encrypted backups and a tested restore.
- Pin GitHub Actions to commit SHAs and base images to digests.
- Real account provisioning and a password policy; an OIDC provider (ADR-0005's follow-up).
