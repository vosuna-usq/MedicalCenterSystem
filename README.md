# Medical Center scheduling

Appointment scheduling for a medical center with three locations. Patients search for a specialist's free slots at any location and book them. The insurer confirms eligibility before a booking is confirmed. Administrators manage their own location's doctors, schedules and days off. Doctors see their week.

| Part | Technology | Folder |
|---|---|---|
| API | ASP.NET Core 10, controllers, JWT bearer | `src/MedicalCenter.Api` |
| Business rules and use cases | Plain C# (Domain, Application) | `src/MedicalCenter.Domain`, `src/MedicalCenter.Application` |
| Data access, insurer client | EF Core 10 + Npgsql, Polly v8 resilience | `src/MedicalCenter.Infrastructure` |
| Migrations and seed data | One-shot console app | `src/MedicalCenter.Migrator` |
| Simulated insurer | Minimal API with fault injection | `src/Eligibility.Simulator` |
| Web app | Angular 22 + Angular Material, served by nginx | `UI/` |
| Database | PostgreSQL 18 with row-level security | `docker-compose.yml` |

## Run it

You need Docker with Compose.

```powershell
Copy-Item .env.example .env
```

Edit `.env` and replace every value. `JWT_SIGNING_KEY` must be base64 of at least 32 random bytes; the API refuses to start with the placeholder. One way to generate it in PowerShell:

```powershell
[Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(48))
```

Then start the stack:

```powershell
docker compose up --build
```

Start-up order: `postgres` (healthy) → `migrator` (applies migrations, creates the RLS-bound `app_user` role, seeds data, then exits) → `api` → `ui`.

| URL | What |
|---|---|
| http://localhost:8081 | The web app |
| http://localhost:5080 | The API (`/health`; `/openapi/v1.json` in Development) |
| http://localhost:5090 | The simulated insurer (`PUT /faults` to make it slow, flaky or down) |
| localhost:5432 | PostgreSQL (`POSTGRES_HOST_PORT` in `.env` to move it) |

To start again from an empty database: `docker compose down --volumes`.

### Seeded accounts

Every account uses `SEED_DEFAULT_PASSWORD` from `.env`.

| Role | E-mail | Notes |
|---|---|---|
| Administrator | `admin.cen@medicalcenter.local`, `admin.nte@…`, `admin.wst@…` | One per location: Central (Mexico City), North (Monterrey), West Coast (Tijuana) |
| Doctor | `doctor01.cen@medicalcenter.local` … `doctor20.cen@…`, `doctor01.nte@…` … `doctor12.nte@…`, `doctor01.wst@…` … `doctor12.wst@…` | 44 doctors across 6 specialties |
| Patient | `patient001@medicalcenter.local` … `patient060@…` | Every 10th patient (`patient010`, `patient020`, …) has a medical ID ending in `X`, which the insurer answers as **not eligible** |

Slots exist only for weeks an administrator has generated. After a fresh start, sign in as an administrator and generate the coming weeks (**Generate a week** on the Doctors page, or `POST /admin/schedule/generate`) before searching as a patient.

### Try the insurer's bad days

The simulator answers in 100 ms–3 s, fails about 20% of the time and sometimes returns 429. Make it worse at run time:

```powershell
Invoke-RestMethod -Method Put -Uri http://localhost:5090/faults -ContentType application/json -Body '{"down": true}'
```

A booking then answers `202 Accepted` and the slot is held as *Pending eligibility*. Put `{}` back (the default, flaky profile) and the background worker confirms it within about 30 s; if the insurer stays down past the 15-minute hold, the slot is released. `PUT /faults` replaces the whole profile, so fields you leave out go back to their defaults ([open item OI-21](docs/open-items.md)). See `src/Eligibility.Simulator/Eligibility.Simulator.http` for more examples.

## Develop

Prerequisites: .NET SDK 10.0.100 or later (`global.json`), Node 24, Docker (the integration tests start PostgreSQL with Testcontainers).

```powershell
dotnet tool restore
```

```powershell
dotnet build MedicalCenter.slnx
```

```powershell
dotnet test MedicalCenter.slnx
```

Run the API from your IDE against the compose database: start `postgres`, `migrator` and `eligibility-simulator` with compose, then run `MedicalCenter.Api` (port 5080) with these environment variables set:

| Variable | Value |
|---|---|
| `ConnectionStrings__MedicalCenter` | `Host=localhost;Database=medical_center;Username=app_user;Password=<POSTGRES_APP_PASSWORD>` |
| `Jwt__SigningKey` | The same key as in `.env` |

`appsettings.Development.json` already points the insurer at `http://localhost:5090` and allows the Angular dev server's origin.

The web app:

```powershell
cd UI; npm ci; npm start
```

It serves on http://localhost:4200 and calls the API at the `apiBaseUrl` in `UI/public/config.json`.

### Checks CI runs on every pull request

`.github/workflows/ci.yml`:

1. **Build and test:** `dotnet format --verify-no-changes`, a warnings-as-errors build with NuGet audit, a check that the EF model has no missing migration, then unit and integration tests with coverage.
2. **Frontend:** `npm audit --omit=dev`, lint, unit tests (Vitest) and a production build.
3. **Compose smoke test:** builds every image, starts the stack, signs in, calls an authenticated endpoint and checks the UI container's routes, runtime config, CSP and caching.

CodeQL runs separately (`.github/workflows/codeql.yml`).

A database change needs a migration:

```powershell
dotnet ef migrations add <Name> --project src/MedicalCenter.Infrastructure --startup-project src/MedicalCenter.Infrastructure
```

## How it fits together

```
Browser ──► ui (nginx, Angular SPA) ──config.json──► Browser calls the API directly
Browser ──► api ──► postgres (as app_user, row-level security on)
               └──► eligibility-simulator (resilience pipeline: timeouts, retries, circuit breaker)
migrator ──► postgres (as the owner; runs once, then exits)
```

- **One deployable API**, layered Domain ← Application ← Infrastructure / Api ([ADR-0001](docs/adr/0001-architecture-style.md)).
- **Location scoping twice:** an EF Core query filter and write interceptor, then Postgres row-level security as a safety net ([ADR-0002](docs/adr/0002-location-partitioning-and-scoping.md)).
- **One active appointment per slot**, guaranteed by a partial unique index ([ADR-0003](docs/adr/0003-booking-concurrency.md)).
- **The insurer can't block booking:** an unanswered check holds the slot as *Pending eligibility* for up to 15 minutes; a background worker resolves or releases it ([ADR-0004](docs/adr/0004-eligibility-integration-resilience.md)).
- **Self-issued 60-minute JWTs**, role policies on every endpoint, resource checks in the use cases ([ADR-0005](docs/adr/0005-authentication-and-authorization.md)).
- **UTC instants, schedules in each location's time zone** ([ADR-0007](docs/adr/0007-time-and-time-zones.md)).
- **An append-only audit trail** of every change to doctors, days off and appointments, with who made it, in the same transaction ([ADR-0008](docs/adr/0008-audit-trail.md)).

### Business rules

| Rule | What it says | Where |
|---|---|---|
| BR-01 | A doctor works one shift (morning 08:00–13:00 or afternoon 13:00–19:00) on chosen days, Monday–Saturday | `Domain/Doctors` |
| BR-02 | Hourly slots are generated per week in the location's time zone | `Domain/Scheduling` |
| BR-03 | A slot holds at most one active appointment; a simultaneous second booking gets 409 | ADR-0003 |
| BR-04 | A cancelled appointment frees its slot at once | ADR-0003 |
| BR-05 | A day off makes that date's slots unbookable and cancels its appointments (with a notification record) | `ScheduleService` |
| BR-06 | Appointment lifecycle and who may cancel or complete it | `Domain/Appointments` |
| BR-08 | Every role sees and changes only its own data; enforced by the API | ADR-0002, ADR-0005 |

## Documentation

| Document | What's in it |
|---|---|
| [docs/adr/](docs/adr/README.md) | Architecture decisions, each with the options weighed and what it costs |
| [docs/threat-model.md](docs/threat-model.md) | Assets, trust boundaries, threats and their mitigations, accepted risks |
| [docs/test-strategy.md](docs/test-strategy.md) | What each test layer proves, how to run it, and the known gaps |
| [docs/open-items.md](docs/open-items.md) | Known gaps we accepted for now, with the planned fix |

## Out of scope

An external identity provider, self-registration and password reset; real e-mail or SMS delivery (cancellations write a notification record only); payments; production deployment (TLS, reverse proxy, secrets store, backups).
